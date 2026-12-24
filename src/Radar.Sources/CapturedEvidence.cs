using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources;

/// <summary>An evidence still in memory; the executor uploads it to Blob Storage.</summary>
/// <param name="Kind">One of <see cref="EvidenceKinds"/>.</param>
/// <param name="Content">The file content.</param>
/// <param name="SourceUrl">Address of the page the evidence is a copy of; null for the evidences Radar generates.</param>
public sealed record CapturedEvidence(string Kind, byte[] Content, string? SourceUrl = null);
