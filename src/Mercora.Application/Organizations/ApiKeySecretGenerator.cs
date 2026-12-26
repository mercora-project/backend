using System.Security.Cryptography;
using System.Text;

namespace Mercora.Application.Organizations;

public static class ApiKeySecretGenerator
{
    public const string DefaultPrefix = "mrc_live_";

    public static (string KeyPrefix, string PlaintextKey, string HashedSecret) Generate()
    {
        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var plaintext = $"{DefaultPrefix}{secret}";
        var hash = HashSecret(secret);
        return (DefaultPrefix, plaintext, hash);
    }

    public static string HashSecret(string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }
}
