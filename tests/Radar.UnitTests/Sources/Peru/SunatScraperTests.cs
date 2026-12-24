using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Browser;
using Radar.Sources.Peru;

namespace Radar.UnitTests.Sources.Peru;

public sealed class SunatScraperTests
{
    [Fact]
    public async Task opens_a_headed_browser_because_cloudflare_challenges_headless_chromium_from_the_worker_host()
    {
        var provider = new RecordingBrowserProvider();
        var scraper = new SunatScraper(provider, TimeProvider.System, NullLogger<SunatScraper>.Instance);

        await Assert.ThrowsAsync<SourceException>(() => scraper.SearchAsync(Query("20131312955"), CancellationToken.None));

        Assert.Equal(["headed"], provider.Calls);
    }

    [Theory]
    [InlineData("Un momento…", "e-consultaruc.sunat.gob.pe Verificación de seguridad en curso Este sitio web utiliza un servicio de seguridad")]
    [InlineData("Just a moment...", "e-consultaruc.sunat.gob.pe Performing security verification")]
    public void recognises_the_cloudflare_security_check(string title, string text)
    {
        Assert.True(SunatScraper.IsSecurityCheck(title, text));
    }

    [Fact]
    public void does_not_mistake_the_result_page_for_the_security_check()
    {
        Assert.False(SunatScraper.IsSecurityCheck("SUNAT - Consulta RUC", "Consulta RUC Volver Resultado de la Búsqueda Número de RUC: 20131312955"));
    }

    private static SourceQuery Query(string ruc)
    {
        using var settings = JsonDocument.Parse("{}");
        return new SourceQuery
        {
            SearchId = Guid.NewGuid(),
            ResultId = Guid.NewGuid(),
            TenantCode = "t",
            RequestedAt = DateTimeOffset.UtcNow,
            Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "Demo S.A.", Country = "PE", TaxId = ruc },
            Source = new SourceDescriptor { Code = SunatScraper.Code, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = settings.RootElement.Clone() },
            Settings = SourceSettings.From(settings.RootElement.Clone()),
        };
    }

    private sealed class RecordingBrowserProvider : IBrowserProvider
    {
        public List<string> Calls { get; } = [];

        public Task<IBrowserContext> NewContextAsync(CancellationToken cancellationToken)
        {
            Calls.Add("headless");
            throw new SourceException(SearchErrorCodes.WorkerError, "No browser in unit tests.", retryable: false);
        }

        public Task<IBrowserContext> NewHeadedContextAsync(CancellationToken cancellationToken)
        {
            Calls.Add("headed");
            throw new SourceException(SearchErrorCodes.WorkerError, "No browser in unit tests.", retryable: false);
        }
    }
}
