using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Sanctions;

namespace Radar.UnitTests.Sanctions;

public sealed class ChromiumSourcesTests
{
    private static SubjectDescriptor Subject(string name, string? taxId = null, SubjectType type = SubjectType.Company) =>
        new() { Id = Guid.NewGuid(), Type = type, Name = name, TaxId = taxId };

    [Fact]
    public void the_tel_designees_keep_their_aliases_and_acronyms()
    {
        const string html = """
            <h2>Terrorist Exclusion List Designees (alphabetical listing)</h2>
            <ul>
            <li>Afghan Support Committee (a.k.a. Ahya ul Turas; a.k.a. Lajnat el Masa Eidatul Afghania)</li>
            <li>Alex Boncayao Brigade (ABB)</li>
            <li>Al-Manar</li>
            </ul>
            """;

        var entries = TelScraper.ParseList(html, "https://state.example").ToList();

        Assert.Equal(3, entries.Count);
        Assert.Equal("Afghan Support Committee", entries[0].PrimaryName);
        Assert.Equal(["Ahya ul Turas", "Lajnat el Masa Eidatul Afghania"], entries[0].Aliases);
        Assert.Equal(["ABB"], entries[1].Aliases);
    }

    [Fact]
    public void a_tel_page_without_the_designees_heading_is_a_parse_error()
    {
        var error = Assert.Throws<SourceException>(() => TelScraper.ParseList("<h2>Other</h2>", "https://state.example"));
        Assert.Equal(SearchErrorCodes.ParseError, error.ErrorCode);
    }

    [Fact]
    public void the_dea_cards_give_name_charges_and_absolute_link()
    {
        const string html = """
            <div class="teaser__body"><h3 class="teaser__heading"><a href="/fugitives/john-doe"><font>John  Doe</font></a></h3>
            <div class="teaser__text">Wanted for conspiracy to distribute heroin.</div></div>
            """;

        var fugitive = Assert.Single(DeaScraper.Parse(html, "https://www.dea.gov"));

        Assert.Equal("John Doe", fugitive.Name);
        Assert.Equal("Wanted for conspiracy to distribute heroin.", fugitive.Charges);
        Assert.Equal("https://www.dea.gov/fugitives/john-doe", fugitive.Url);
    }

    [Fact]
    public void the_gaceta_of_panama_results_give_entity_number_date_and_title()
    {
        const string html = """
            <div id="resultados-busqueda"><table><tbody><tr><td>
              <p>GACETA <span>28201 A <small>del Viernes, 20 de enero de 2017</small></span></p>
              <h6>MINISTERIO PÚBLICO</h6><p class="mb-0 fw-bolder">Resolución N° 01</p></td></tr>
              <tr><td><a href="https://www.gacetaoficial.gob.pa/documento/42986">SE RELACIONA A LA EMPRESA ODEBRECHT</a></td></tr></tbody></table></div>
            """;

        var norm = Assert.Single(GacetaPanamaScraper.Parse(html));

        Assert.Contains("28201 A", norm.Title, StringComparison.Ordinal);
        Assert.Equal("SE RELACIONA A LA EMPRESA ODEBRECHT", norm.Summary);
        Assert.Equal(new DateOnly(2017, 1, 20), norm.PublishedOn);
        Assert.EndsWith("/documento/42986", norm.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void the_lava_jato_list_names_odebrecht_with_the_minjus_note()
    {
        var entries = LavaJatoScraper.BuildEntries();

        Assert.All(entries, entry => Assert.StartsWith("https://www.gob.pe/institucion/minjus/noticias/", entry.DetailsUrl, StringComparison.Ordinal));
        Assert.Contains(entries, entry => entry.PrimaryName == "Odebrecht");
    }

    [Fact]
    public void the_gifts_register_matches_the_giver_by_tax_id_even_with_another_name()
    {
        const string csv = "expediente,funcionario_nombre_completo,funcionario_apellido_completo,funcionario_cuil,obsequio_descripcion,obsequiador_nombre_completo,obsequiador_apellido_completo,obsequiador_cuit,obsequiador_razon_social\r\n" +
            "EX-1,Ana,Perez,20111111112,\"Libro, tapa dura\",,,99999999991,ACME Argentina S.A.\r\n" +
            "EX-2,Luis,Gomez,20222222223,Reloj,Maria,Lopez,27333333334,\r\n";
        var table = ArgentinaAnticorruptionScraper.ParseCsv(csv);

        var byTaxId = ArgentinaAnticorruptionScraper.Find(table, ArgentinaAnticorruptionScraper.Gifts, Subject("Acme SA", "99-99999999-1"), 0.95m);
        var byName = ArgentinaAnticorruptionScraper.Find(table, ArgentinaAnticorruptionScraper.Gifts, Subject("Maria Lopez", type: SubjectType.Person), 0.95m);
        var none = ArgentinaAnticorruptionScraper.Find(table, ArgentinaAnticorruptionScraper.Gifts, Subject("Otra Empresa S.A."), 0.95m);

        var match = Assert.Single(byTaxId);
        Assert.True(match.ByTaxId);
        Assert.Equal("Obsequiador", match.Role);
        Assert.Contains("Libro, tapa dura", match.Detail, StringComparison.Ordinal);
        Assert.Equal("EX-2", Assert.Single(byName).Record);
        Assert.Empty(none);
    }
}
