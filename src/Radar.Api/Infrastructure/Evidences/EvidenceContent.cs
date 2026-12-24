using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.Evidences;

/// <summary>An evidence file read from storage.</summary>
public sealed record EvidenceContent(Stream Content, string? ContentType);
