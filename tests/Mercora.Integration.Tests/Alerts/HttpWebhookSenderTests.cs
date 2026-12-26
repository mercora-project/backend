using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mercora.Infrastructure.Alerts;
using Shouldly;

namespace Mercora.Integration.Tests.Alerts;

public class HttpWebhookSenderTests
{
    [Fact]
    public async Task SendAsync_sets_hmac_signature_and_headers_on_success()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler(async request =>
        {
            captured = request;
            capturedBody = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var sender = new HttpWebhookSender(handler);
        var deliveryId = Guid.NewGuid();
        var payload = "{\"event_type\":\"PriceDropPercent\",\"price\":999}";
        var secret = "super-secret-hmac";

        var result = await sender.SendAsync(
            "https://example.com/webhook",
            payload,
            "PriceDropPercent",
            deliveryId,
            secret,
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.StatusCode.ShouldBe(200);
        result.Error.ShouldBeNull();

        captured.ShouldNotBeNull();
        capturedBody.ShouldBe(payload);
        captured.Headers.GetValues("X-Mercora-Event").Single().ShouldBe("PriceDropPercent");
        captured.Headers.GetValues("X-Mercora-Delivery-Id").Single().ShouldBe(deliveryId.ToString());

        var expectedHash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
        var expectedSignature = $"sha256={Convert.ToHexStringLower(expectedHash)}";
        captured.Headers.GetValues("X-Mercora-Signature").Single().ShouldBe(expectedSignature);
    }

    [Fact]
    public async Task SendAsync_returns_failure_without_throwing_on_non_2xx()
    {
        var handler = new StubHttpMessageHandler(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var sender = new HttpWebhookSender(handler);
        var result = await sender.SendAsync(
            "https://example.com/webhook",
            "{}",
            "OutOfStock",
            Guid.NewGuid(),
            secret: null,
            CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.StatusCode.ShouldBe(500);
        result.Error.ShouldBe("HTTP 500");
    }

    [Theory]
    [InlineData("http://127.0.0.1/hook")]
    [InlineData("http://localhost:9200/hook")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://10.0.0.1/hook")]
    [InlineData("http://[::1]/hook")]
    public async Task SendAsync_blocks_private_and_loopback_targets(string url)
    {
        var called = false;
        var handler = new StubHttpMessageHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var sender = new HttpWebhookSender(handler, allowPrivateNetworks: false);
        var result = await sender.SendAsync(url, "{}", "TestPing", Guid.NewGuid(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeFalse();
        result.StatusCode.ShouldBeNull();
        result.Error.ShouldBe("Blocked private or loopback webhook target.");
        called.ShouldBeFalse();
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("93.184.216.34", false)]
    public void IsBlockedIpAddress_classifies_addresses_accurately(string ipText, bool expectedBlocked)
    {
        var ip = IPAddress.Parse(ipText);
        HttpWebhookSender.IsBlockedIpAddress(ip).ShouldBe(expectedBlocked);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => responder(request);
    }
}
