using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Links of a screening.</summary>
public sealed record ScreeningLinks(string Self, string Results);
