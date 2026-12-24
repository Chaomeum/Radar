using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>
/// Companies that recognized illicit payments in Peru (Lava Jato) and owe a civil reparation to the State under a collaboration agreement.
/// The Ministry of Justice publishes them only in press notes (no list or open dataset), so the list is a versioned set kept in code,
/// each entry with the note that proves it; it grows only with companies named by a Minjus note.
/// </summary>
/// <remarks>Settings: those of <see cref="SanctionsListScraper"/>.</remarks>
public sealed class LavaJatoScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<LavaJatoScraper> logger)
    : SanctionsListScraper(Code, "Minjus - Empresas Lava Jato con reparacion civil", httpClientFactory, timeProvider, logger)
{
    public const string Code = "MINJUSLJ";

    /// <summary>Version of the static list (date of the last review against the Minjus notes).</summary>
    public const string ListVersion = "2026-12-16";

    private const string SearchUrl = "https://www.gob.pe/institucion/minjus/noticias";

    private static readonly (string Name, string[] Aliases, string Remarks, string SourceUrl)[] Companies =
    [
        (
            "Odebrecht",
            ["Constructora Norberto Odebrecht S.A.", "Odebrecht Peru Ingenieria y Construccion S.A.C."],
            "Acuerdo de Colaboracion Eficaz; reparacion civil de S/ 760 millones por cuatro proyectos (Interoceanica Sur 2 y 3, Linea 1 del Metro de Lima, Via de Evitamiento del Cusco, Costa Verde).",
            "https://www.gob.pe/institucion/minjus/noticias/1322689-estado-recupera-s-22-millones-por-septima-cuota-de-reparacion-civil-de-la-empresa-odebrecht"),
        (
            "Ingenieros Civiles y Contratistas Generales S.A.",
            ["ICCGSA"],
            "Acuerdo de Colaboracion Eficaz; reparacion civil de S/ 181 millones por pagos ilicitos en 53 proyectos.",
            "https://www.gob.pe/institucion/minjus/noticias/1190349-estado-cobra-s-4-millones-por-reparacion-civil-de-la-empresa-ingenieros-civiles-y-contratistas-generales-s-a-iccgsa"),
    ];

    /// <summary>Entries of the static list.</summary>
    public static IReadOnlyCollection<SanctionsEntry> BuildEntries() =>
        [.. Companies.Select((company, index) => new SanctionsEntry
        {
            ListCode = Code,
            EntryId = $"{Code}-{index + 1}",
            PrimaryName = company.Name,
            Kind = SanctionsEntryKind.Entity,
            Aliases = [.. company.Aliases],
            Programs = ["Lava Jato - reparacion civil"],
            Remarks = company.Remarks,
            DetailsUrl = company.SourceUrl,
        })];

    protected override Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(BuildList(SearchUrl, null, BuildEntries()));
}
