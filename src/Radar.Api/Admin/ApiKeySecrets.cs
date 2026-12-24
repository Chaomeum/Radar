using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Radar.Api.Admin;

/// <summary>Generation and hashing of API keys: <c>rdr_{keyId}_{secret}</c>, stored only as the SHA-256 of the whole key.</summary>
public static class ApiKeySecrets
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
    private const int KeyIdLength = 8;
    private const int SecretBytes = 32;

    /// <summary>Generates a new key with a cryptographically random id and secret.</summary>
    /// <returns>The public id and the complete key.</returns>
    public static (string KeyId, string Key) Generate()
    {
        var keyId = RandomNumberGenerator.GetString(Alphabet, KeyIdLength);
        var secret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(SecretBytes));
        return (keyId, $"rdr_{keyId}_{secret}");
    }

    /// <summary>The lowercase hexadecimal SHA-256 of a complete key.</summary>
    /// <param name="key">The complete key.</param>
    /// <returns>The hash to store and compare.</returns>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
