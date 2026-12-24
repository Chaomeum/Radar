using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>How the searches of a screening ended.</summary>
/// <param name="Searches">Searches of the screening.</param>
/// <param name="Completed">Searches the source answered (including those taken from the cache).</param>
/// <param name="Failed">Searches the source could not answer (not counting the cancelled ones).</param>
/// <param name="Cancelled">Searches stopped by the user before the source answered.</param>
/// <param name="Skipped">Searches not run because the subject lacked a datum the source needs.</param>
/// <param name="Expired">Searches without an answer in time.</param>
/// <param name="WithMatches">Completed searches with matches.</param>
/// <param name="RiskLevel">The highest severity of the findings.</param>
/// <param name="NotApplicable">Sources the tenant chose that were not queried because they do not apply to the subject (type or country); not counted in <paramref name="Searches"/>. Absent when not recorded.</param>
public sealed record ScreeningSummary(int Searches, int Completed, int Failed, int Cancelled, int Skipped, int Expired, int WithMatches, RiskLevel RiskLevel, int? NotApplicable = null);
