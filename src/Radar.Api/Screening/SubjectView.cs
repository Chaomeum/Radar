using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The subject as Radar stored it.</summary>
public sealed record SubjectView(Guid Id, SubjectType Type, string Name, string? Country, string? TaxId, string? DocumentType = null);
