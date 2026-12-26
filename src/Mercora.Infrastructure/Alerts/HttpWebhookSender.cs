using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Mercora.Application.Abstractions;
using Mercora.Application.Alerts;
using Microsoft.Extensions.Options;

namespace Mercora.Infrastructure.Alerts;

public sealed class HttpWebhookSender : IWebhookSender
{
    private readonly HttpClient _httpClient;
    private readonly bool _allowPrivateNetworks;

    public HttpWebhookSender(IOptions<WebhookOptions> options)
    {
        var cfg = options.Value;
        _allowPrivateNetworks = cfg.AllowPrivateNetworks;
        var timeoutSeconds = cfg.TimeoutSeconds < 1 ? 10 : cfg.TimeoutSeconds;

        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AllowAutoRedirect = false,
            ConnectCallback = async (context, cancellationToken) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
                if (addresses.Length == 0)
                {
                    throw new HttpRequestException($"Could not resolve webhook host '{context.DnsEndPoint.Host}'.");
                }

                if (!_allowPrivateNetworks && addresses.Any(IsBlockedIpAddress))
                {
                    throw new HttpRequestException("Webhook target resolved to a blocked private or loopback network address.");
                }

                Exception? lastError = null;
                foreach (var address in addresses)
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true
                    };

                    try
                    {
                        await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex)
                    {
                        socket.Dispose();
                        lastError = ex;
                    }
                }

                throw new HttpRequestException(
                    $"Failed to connect to webhook host '{context.DnsEndPoint.Host}'.",
                    lastError);
            }
        };

        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(timeoutSeconds)
        };
    }

    public HttpWebhookSender(HttpMessageHandler handler, bool allowPrivateNetworks = false)
    {
        _allowPrivateNetworks = allowPrivateNetworks;
        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    public async Task<WebhookSendResult> SendAsync(
        string webhookUrl,
        string payloadJson,
        string eventType,
        Guid deliveryId,
        string? secret,
        CancellationToken cancellationToken)
    {
        if (!_allowPrivateNetworks && IsBlockedTargetUrl(webhookUrl))
        {
            return new WebhookSendResult(false, null, "Blocked private or loopback webhook target.");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, webhookUrl)
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
            };

            request.Headers.Add("X-Mercora-Event", eventType);
            request.Headers.Add("X-Mercora-Delivery-Id", deliveryId.ToString());

            if (!string.IsNullOrWhiteSpace(secret))
            {
                var keyBytes = Encoding.UTF8.GetBytes(secret);
                var payloadBytes = Encoding.UTF8.GetBytes(payloadJson);
                var hashBytes = HMACSHA256.HashData(keyBytes, payloadBytes);
                request.Headers.Add("X-Mercora-Signature", $"sha256={Convert.ToHexStringLower(hashBytes)}");
            }

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var statusCode = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                return new WebhookSendResult(true, statusCode, null);
            }

            return new WebhookSendResult(false, statusCode, $"HTTP {statusCode}");
        }
        catch (HttpRequestException ex)
        {
            return new WebhookSendResult(false, null, ex.Message);
        }
        catch (TaskCanceledException ex)
        {
            return new WebhookSendResult(false, null, ex.Message);
        }
    }

    public static bool IsBlockedIpAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return IsBlockedIpAddress(address.MapToIPv4());
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            var b0 = bytes[0];
            var b1 = bytes[1];

            if (b0 == 0 || b0 == 10 || b0 == 127)
            {
                return true;
            }

            if (b0 == 169 && b1 == 254)
            {
                return true;
            }

            if (b0 == 172 && b1 >= 16 && b1 <= 31)
            {
                return true;
            }

            if (b0 == 192 && b1 == 168)
            {
                return true;
            }

            if (b0 == 100 && b1 >= 64 && b1 <= 127)
            {
                return true;
            }

            if (b0 >= 224)
            {
                return true;
            }

            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            if (IPAddress.IsLoopback(address) ||
                address.Equals(IPAddress.IPv6Any) ||
                address.IsIPv6LinkLocal ||
                address.IsIPv6Multicast)
            {
                return true;
            }

            if ((bytes[0] & 0xFE) == 0xFC)
            {
                return true;
            }

            return false;
        }

        return true;
    }

    private static bool IsBlockedTargetUrl(string webhookUrl)
    {
        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri))
        {
            return true;
        }

        var host = uri.DnsSafeHost.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(host) ||
            host == "localhost" ||
            host.EndsWith(".localhost", StringComparison.Ordinal) ||
            host.EndsWith(".local", StringComparison.Ordinal))
        {
            return true;
        }

        if (IPAddress.TryParse(host, out var ip))
        {
            return IsBlockedIpAddress(ip);
        }

        return false;
    }
}
