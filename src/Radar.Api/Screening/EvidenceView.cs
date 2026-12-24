using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>An evidence file; <see cref="Href"/> downloads it.</summary>
public sealed record EvidenceView(Guid Id, string Kind, string? SourceUrl, string ContentHash, DateTimeOffset CreatedAt, string Href);
