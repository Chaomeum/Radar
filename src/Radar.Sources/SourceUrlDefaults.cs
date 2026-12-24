using Radar.Sources.AdverseMedia;
using Radar.Sources.Colombia;
using Radar.Sources.Offshore;
using Radar.Sources.Peru;
using Radar.Sources.Sanctions;

namespace Radar.Sources;

/// <summary>
/// Every address a scraper fetches by default, built from the constants the scrapers use.
/// The migration that seeds <c>radar.sources.settings</c> must carry exactly these values (checked by an architecture test).
/// </summary>
public static class SourceUrlDefaults
{
    private static readonly string[] CslCodes = ["ACN", "ITAR", "EL", "UVL", "MEU", "SSI", "CMIC", "PLC", "NSMBS"];

    /// <summary>The default address of every source that fetches one, per settings key.</summary>
    public static IReadOnlyList<SourceUrlDefault> All { get; } = Build();

    private static List<SourceUrlDefault> Build()
    {
        var all = new List<SourceUrlDefault>
        {
            new(AdverseMediaScraper.Code, "baseUrl", AdverseMediaScraper.DefaultBaseUrl),
            new(AdverseMediaScraper.Code, "googleBaseUrl", AdverseMediaScraper.DefaultGoogleBaseUrl),
            new(SecopScraper.Code, "endpoint", SecopScraper.DefaultEndpoint),
            new(SecopScraper.Code, "detailsUrl", SecopScraper.DefaultDetailsUrl),
            new(OffshoreLeaksScraper.Code, "endpoint", OffshoreLeaksScraper.DefaultEndpoint),
            new(OffshoreLeaksScraper.Code, "nodeUrl", OffshoreLeaksScraper.DefaultNodeUrl),
            new(GobPeScraper.Code, "baseUrl", GobPeScraper.DefaultBaseUrl),
            new(IndecopiScraper.ComplaintsCode, "tokenUrl", IndecopiScraper.DefaultTokenUrl),
            new(IndecopiScraper.ComplaintsCode, "apiUrl", IndecopiScraper.DefaultApiUrl),
            new(IndecopiScraper.FinesCode, "tokenUrl", IndecopiScraper.DefaultTokenUrl),
            new(IndecopiScraper.FinesCode, "apiUrl", IndecopiScraper.DefaultApiUrl),
            new(OsceScraper.ProfileCode, "baseUrl", OsceScraper.DefaultBaseUrl),
            new(OsceScraper.ContractsCode, "baseUrl", OsceScraper.DefaultBaseUrl),
            new(SeaceScraper.RegistrationsCode, "queryUrl", SeaceScraper.DefaultQueryUrl),
            new(SeaceScraper.ProcessesCode, "queryUrl", SeaceScraper.DefaultQueryUrl),
            new(SunatScraper.Code, "baseUrl", SunatScraper.DefaultBaseUrl),
            new(ArgentinaAnticorruptionScraper.GiftsCode, "baseUrl", ArgentinaAnticorruptionScraper.DefaultBaseUrl),
            new(ArgentinaAnticorruptionScraper.TripsCode, "baseUrl", ArgentinaAnticorruptionScraper.DefaultBaseUrl),
            new(BisScraper.Code, "pageUrl", BisScraper.DefaultPageUrl),
            new(CaScraper.Code, "listUrl", CaScraper.DefaultListUrl),
            new(CaScraper.Code, "detailsUrl", CaScraper.DefaultDetailsUrl),
            new(ContraloriaScraper.Law29622Code, "pageUrl", ContraloriaScraper.DefaultPageUrl),
            new(ContraloriaScraper.Law31288Code, "pageUrl", ContraloriaScraper.DefaultPageUrl),
            new(DeaScraper.Code, "baseUrl", DeaScraper.DefaultBaseUrl),
            new(EuScraper.Code, "listUrl", EuScraper.DefaultListUrl),
            new(EuScraper.Code, "detailsUrl", EuScraper.DefaultDetailsUrl),
            new(EuTerroristScraper.Code, "listUrl", EuScraper.DefaultListUrl),
            new(EuTerroristScraper.Code, "detailsUrl", EuScraper.DefaultDetailsUrl),
            new(FbiScraper.Code, "endpoint", FbiScraper.DefaultEndpoint),
            new(FinraScraper.Code, "endpoint", FinraScraper.DefaultEndpoint),
            new(FrScraper.Code, "listUrl", FrScraper.DefaultListUrl),
            new(FrScraper.Code, "detailsUrl", FrScraper.DefaultDetailsUrl),
            new(GacetaBoliviaScraper.Code, "baseUrl", GacetaBoliviaScraper.DefaultBaseUrl),
            new(GacetaPanamaScraper.Code, "baseUrl", GacetaPanamaScraper.DefaultBaseUrl),
            new(IdbScraper.Code, "datastoreUrl", IdbScraper.DefaultUrl),
            new(IdbScraper.Code, "detailsUrl", IdbScraper.DefaultDetailsUrl),
            new(OefaScraper.Code, "listUrl", OefaScraper.DefaultUrl),
            new(OefaScraper.Code, "detailsUrl", OefaScraper.DefaultDetailsUrl),
            new(OfacScraper.Code, "sdnUrl", OfacScraper.DefaultSdnUrl),
            new(OfacScraper.Code, "altUrl", OfacScraper.DefaultAltUrl),
            new("DIE", "sdnUrl", OfacScraper.DefaultSdnUrl),
            new("DIE", "altUrl", OfacScraper.DefaultAltUrl),
            new("PANAMULTA", "listUrl", PanamaCompraScraper.DefaultFinedUrl),
            new("PANAINHAB", "listUrl", PanamaCompraScraper.DefaultDisabledUrl),
            new(PcaobScraper.Code, "pageUrl", PcaobScraper.DefaultPageUrl),
            new(PcaobScraper.Code, "searchUrl", PcaobScraper.DefaultSearchUrl),
            new(SmvScraper.Code, "pageUrl", SmvScraper.DefaultUrl),
            new(SunatDebtScraper.Code, "listUrl", SunatDebtScraper.DefaultUrl),
            new(SunatDebtScraper.Code, "detailsUrl", SunatDebtScraper.DefaultDetailsUrl),
            new(TelScraper.Code, "listUrl", TelScraper.DefaultListUrl),
            new("FTO", "listUrl", ServiceCollectionExtensions.FtoListUrl),
            new("FTODELIST", "listUrl", ServiceCollectionExtensions.FtoListUrl),
            new(UkScraper.Code, "listUrl", UkScraper.DefaultListUrl),
            new(UkScraper.Code, "detailsUrl", UkScraper.DefaultDetailsUrl),
            new(UnCommitteesScraper.Code, "listUrl", UnScraper.DefaultListUrl),
            new(UnCommitteesScraper.Code, "detailsUrl", UnScraper.DefaultDetailsUrl),
            new(UnScraper.Code, "listUrl", UnScraper.DefaultListUrl),
            new(UnScraper.Code, "detailsUrl", UnScraper.DefaultDetailsUrl),
            new(VendataScraper.Code, "pageUrl", VendataScraper.DefaultPageUrl),
            new(WorldBankDebarredScraper.Code, "listUrl", WorldBankDebarredScraper.DefaultListUrl),
            new(WorldBankDebarredScraper.Code, "detailsUrl", WorldBankDebarredScraper.DefaultDetailsUrl),
        };

        all.AddRange(CslCodes.Select(code => new SourceUrlDefault(code, "listUrl", CslFeed.DefaultUrl)));
        foreach (var dataset in SocrataDatasets.All)
        {
            all.Add(new SourceUrlDefault(dataset.Code, "endpoint", dataset.DefaultEndpoint));
            all.Add(new SourceUrlDefault(dataset.Code, "detailsUrl", dataset.DefaultDetailsUrl));
        }

        return all;
    }
}
