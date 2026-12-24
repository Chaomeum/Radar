namespace Radar.Api.Email;

/// <summary>An event of a portal user that is reported to that user by email.</summary>
public interface IUserEmailEvent
{
    /// <summary>The user the email is about.</summary>
    Guid UserId { get; }

    /// <summary>Address the email goes to.</summary>
    string Recipient { get; }

    /// <summary>Names the fact reported; it is queued at most once per key.</summary>
    string DedupKey { get; }
}
