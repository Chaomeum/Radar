using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>OFAC – Specially Designated Nationals (SDN) list of the US Treasury.</summary>
/// <remarks>Settings: <c>sdnUrl</c>, <c>altUrl</c> and <c>detailsUrlTemplate</c>, besides those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class OfacScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<OfacScraper> logger)
    : SanctionsListScraper(Code, "OFAC – SDN list", httpClientFactory, timeProvider, logger)
{
    public const string Code = "OFAC";
    public const string DefaultSdnUrl = "https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/SDN.CSV";
    public const string DefaultAltUrl = "https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/ALT.CSV";

    // This is a prompt to verify the input type, never a match or a sanction against the subject.
    internal static bool HasOtherTypeName(SanctionsList list, SubjectDescriptor subject)
    {
        var other = subject.Type == SubjectType.Person ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual;
        var name = Matching.NormalizedName.For(subject.Name, other == SanctionsEntryKind.Individual ? SubjectType.Person : SubjectType.Company);
        return name.KeyTokens.Count >= 2 && list.Candidates(name, null)
            .Select(position => list.Entries[position])
            .Any(entry => entry.Entry.Kind == other && entry.Names.Any(candidate =>
                candidate.Normalized.SortedValue == name.SortedValue));
    }

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var sdnUrl = new Uri(settings.GetString("sdnUrl", DefaultSdnUrl));
        var altUrl = new Uri(settings.GetString("altUrl", DefaultAltUrl));
        var sdnTask = SourceHttp.GetTextAsync(client, sdnUrl, ListName, cancellationToken);
        var altTask = SourceHttp.GetTextAsync(client, altUrl, ListName, cancellationToken);
        await Task.WhenAll(sdnTask, altTask);

        var sdn = await sdnTask;
        var alt = await altTask;
        var entries = OfacSdnParser.Parse(sdn.Content, alt.Content, settings.GetString("detailsUrlTemplate", OfacSdnParser.DefaultDetailsUrlTemplate));
        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The OFAC SDN list arrived empty or in an unknown format.", retryable: true);
        }

        return SanctionsList.Build(SourceCode, ListName, sdnUrl.ToString(), sdn.LastModified, TimeProvider.GetUtcNow(), entries);
    }
}
