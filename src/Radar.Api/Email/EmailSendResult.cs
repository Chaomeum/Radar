namespace Radar.Api.Email;

/// <summary>What the provider did with an email.</summary>
/// <param name="Succeeded">The provider accepted it.</param>
/// <param name="Permanent">It failed and trying again will not help (for example, the sender is not verified).</param>
/// <param name="Error">Fixed description of the failure; never a provider message.</param>
/// <param name="RetryAfter">How long the provider asked to wait, when it did.</param>
public sealed record EmailSendResult(bool Succeeded, bool Permanent, string? Error, TimeSpan? RetryAfter = null)
{
    /// <summary>The provider accepted the email.</summary>
    public static EmailSendResult Sent() => new(true, false, null);

    /// <summary>It failed but another attempt may work.</summary>
    public static EmailSendResult Retry(string error, TimeSpan? retryAfter = null) => new(false, false, error, retryAfter);

    /// <summary>It failed for good.</summary>
    public static EmailSendResult Abandon(string error) => new(false, true, error);
}
