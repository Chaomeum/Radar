using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Radar.Api.Notifications;

/// <summary>
/// How a webhook is signed: <c>X-Radar-Signature: sha256={hex}</c>, the HMAC-SHA256 with the secret of the application of
/// <c>{X-Radar-Timestamp}.{body}</c>. The receiver recomputes it over the raw body, compares in constant time and rejects
/// timestamps older than a few minutes. While a secret is being rotated the header carries two signatures separated by a
/// comma (the new secret first, then the previous one) and <c>X-Radar-Key-Id</c> names the keys in the same order; the
/// receiver accepts the delivery if any of them matches the secret it has.
/// </summary>
public static class WebhookSigner
{
    public const string SignatureHeader = "X-Radar-Signature";
    public const string TimestampHeader = "X-Radar-Timestamp";
    public const string KeyIdHeader = "X-Radar-Key-Id";
    public const string EventHeader = "X-Radar-Event";
    public const string DeliveryHeader = "X-Radar-Delivery";

    private const string Prefix = "sha256=";
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromHours(1);

    /// <summary>The value of <see cref="SignatureHeader"/>.</summary>
    /// <param name="secret">The secret of the application.</param>
    /// <param name="timestamp">Unix time in seconds, the value of <see cref="TimestampHeader"/>.</param>
    /// <param name="body">The body exactly as sent.</param>
    /// <returns>The signature, <c>sha256=</c> plus the lowercase hex of the HMAC.</returns>
    public static string Sign(string secret, long timestamp, string body)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        ArgumentNullException.ThrowIfNull(body);
        var data = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{timestamp}.{body}"));
        return Prefix + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data));
    }

    /// <summary>The value of <see cref="SignatureHeader"/> for one or two secrets: one signature each, comma separated.</summary>
    /// <param name="secrets">The current secret first and, during a rotation, the previous one.</param>
    /// <param name="timestamp">Unix time in seconds, the value of <see cref="TimestampHeader"/>.</param>
    /// <param name="body">The body exactly as sent.</param>
    /// <returns>The header value.</returns>
    public static string SignAll(IReadOnlyList<string> secrets, long timestamp, string body)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        return string.Join(",", secrets.Select(secret => Sign(secret, timestamp, body)));
    }

    /// <summary>The value of <see cref="KeyIdHeader"/>: a short public fingerprint per secret, so the receiver knows which one signed.</summary>
    /// <param name="secrets">The same list given to <see cref="SignAll"/>.</param>
    /// <returns>The key ids, comma separated.</returns>
    public static string KeyIds(IReadOnlyList<string> secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        return string.Join(",", secrets.Select(KeyId));
    }

    /// <summary>The public fingerprint of a secret: 8 hex characters of a hash that does not reveal it.</summary>
    /// <param name="secret">The secret.</param>
    /// <returns>The key id.</returns>
    public static string KeyId(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("radar-webhook-key:" + secret)))[..8];
    }

    /// <summary>Whether a signature matches, compared in constant time; what a receiver does. A comma separated list matches if any of them does.</summary>
    /// <param name="secret">The secret of the application.</param>
    /// <param name="timestamp">Unix time in seconds that came in <see cref="TimestampHeader"/>.</param>
    /// <param name="body">The raw body that came.</param>
    /// <param name="signature">The value that came in <see cref="SignatureHeader"/>.</param>
    /// <returns><see langword="true"/> if the signature is the expected one.</returns>
    public static bool Verify(string secret, long timestamp, string body, string? signature)
    {
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(secret, timestamp, body));
        var matched = false;
        foreach (var candidate in signature.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            matched |= CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(candidate));
        }

        return matched;
    }

    /// <summary>The pause before the next attempt: 5 seconds doubled after each failure, at most an hour.</summary>
    /// <param name="attempts">Attempts made so far (1 after the first failure).</param>
    /// <returns>The pause.</returns>
    public static TimeSpan BackoffAfter(int attempts)
    {
        var exponent = Math.Clamp(attempts - 1, 0, 20);
        var seconds = FirstRetry.TotalSeconds * Math.Pow(2, exponent);
        return seconds >= MaxRetry.TotalSeconds ? MaxRetry : TimeSpan.FromSeconds(seconds);
    }
}
