namespace Radar.Api.Admin;

/// <summary>What an administrator sends to issue an API key.</summary>
public sealed class IssueApiKeyRequest
{
    /// <summary>Roles the key grants: <c>Screenings.Create</c>, <c>Screenings.Read</c> or <c>Sources.Select</c>.</summary>
    public IReadOnlyList<string>? Roles { get; init; }

    /// <summary>Days until it expires, from 1 to 365; 180 when omitted.</summary>
    public int? ExpiresInDays { get; init; }
}
