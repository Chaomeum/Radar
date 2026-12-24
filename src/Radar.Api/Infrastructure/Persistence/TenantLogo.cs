namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// The logo of a client (tenant): one per tenant whatever the application, keyed by the tenant code. Small images live in
/// SQL Server rather than Blob so they are read in one query and share the backups of the catalog.
/// </summary>
public sealed class TenantLogo
{
    public required string TenantCode { get; set; }

    public required byte[] Content { get; set; }

    /// <summary>The media type detected from the content: <c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</summary>
    public required string ContentType { get; set; }

    /// <summary>Lowercase hex SHA-256 of <see cref="Content"/>: the version the portal sees and the <c>ETag</c> of the image.</summary>
    public required string ContentHash { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Email of the person, or code of the application, that uploaded it.</summary>
    public string? UpdatedBy { get; set; }
}
