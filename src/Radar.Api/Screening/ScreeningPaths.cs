namespace Radar.Api.Screening;

/// <summary>The relative links of a screening, the same in the responses and in the webhooks.</summary>
public static class ScreeningPaths
{
    public static string Screening(Guid screeningId, string? version = null) => $"{ApiRoutes.Prefix(version)}/screenings/{screeningId}";

    public static string Results(Guid screeningId, string? version = null) => $"{ApiRoutes.Prefix(version)}/screenings/{screeningId}/results";

    public static string EvidenceContent(Guid evidenceId, string? version = null) => $"{ApiRoutes.Prefix(version)}/evidences/{evidenceId}/content";

    public static ScreeningLinks Links(Guid screeningId) => new(Screening(screeningId), Results(screeningId));

    /// <summary>The links of a screening on <paramref name="publicBaseUrl"/>; relative when it is not set.</summary>
    public static ScreeningLinks Links(Guid screeningId, string? publicBaseUrl)
    {
        var links = Links(screeningId);
        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            return links;
        }

        var baseUrl = publicBaseUrl.TrimEnd('/');
        return new ScreeningLinks(baseUrl + links.Self, baseUrl + links.Results);
    }
}
