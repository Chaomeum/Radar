namespace Radar.Contracts;

/// <summary>An evidence the worker already stored in Blob Storage.</summary>
public sealed record EvidenceMessage
{
    /// <summary>One of <see cref="EvidenceKinds"/>.</summary>
    public required string Kind { get; init; }

    public required string BlobPath { get; init; }

    /// <summary>SHA-256 of the content, in lowercase hex.</summary>
    public required string ContentHash { get; init; }

    /// <summary>Address of the page the evidence is a copy of (adverse media); null for the other evidences.</summary>
    public string? SourceUrl { get; init; }
}
