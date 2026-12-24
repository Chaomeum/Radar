using Radar.Sources.Sanctions;

namespace Radar.UnitTests.Sanctions;

public sealed class ListParsersTests
{
    [Fact]
    public void eu_list_reads_persons_and_enterprises()
    {
        const string xml = """
            <export xmlns="http://eu.europa.ec/fpi/fsd/export" generationDate="2026-11-27T12:03:46.168+01:00">
              <sanctionEntity euReferenceNumber="EU.1.1" logicalId="13">
                <regulation programme="IRQ" entryIntoForceDate="2003-07-07"/>
                <subjectType code="person"/>
                <nameAlias wholeName="Saddam Hussein" strong="true"/>
                <nameAlias wholeName="Abu Ali" strong="false"/>
              </sanctionEntity>
              <sanctionEntity logicalId="14">
                <subjectType code="enterprise"/>
                <nameAlias wholeName="Acme Trading Ltd" strong="true"/>
              </sanctionEntity>
            </export>
            """;

        var result = EuListParser.Parse(xml, "https://example.test");

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("Saddam Hussein", result.Entries[0].PrimaryName);
        Assert.Equal(SanctionsEntryKind.Individual, result.Entries[0].Kind);
        Assert.Contains("Abu Ali", result.Entries[0].Aliases);
        Assert.Equal(SanctionsEntryKind.Entity, result.Entries[1].Kind);
    }

    [Fact]
    public void eu_terrorist_list_keeps_only_the_terrorism_programme()
    {
        const string xml = """
            <export xmlns="http://eu.europa.ec/fpi/fsd/export" generationDate="2026-11-27T12:03:46.168+01:00">
              <sanctionEntity logicalId="1"><regulation programme="TERR"/><subjectType code="enterprise"/><nameAlias wholeName="Terror Group" strong="true"/></sanctionEntity>
              <sanctionEntity logicalId="2"><regulation programme="IRQ"/><subjectType code="person"/><nameAlias wholeName="Other Person" strong="true"/></sanctionEntity>
            </export>
            """;

        var entries = EuTerroristScraper.FilterByProgramme(EuListParser.Parse(xml, "https://example.test").Entries, EuTerroristScraper.DefaultProgramme);

        Assert.Equal("Terror Group", Assert.Single(entries).PrimaryName);
    }

    [Fact]
    public void uk_list_joins_the_name_parts_and_marks_ships()
    {
        const string xml = """
            <Designations>
              <Designation>
                <UniqueID>AFG0006</UniqueID>
                <Names>
                  <Name><Name1>MOHAMMAD</Name1><Name2>HASSAN</Name2><Name6>AKHUND</Name6><NameType>Primary Name</NameType></Name>
                  <Name><Name6>Hassan Akhund</Name6><NameType>Alias</NameType></Name>
                </Names>
                <IndividualEntityShip>Individual</IndividualEntityShip>
              </Designation>
              <Designation>
                <UniqueID>SHP1</UniqueID>
                <Names><Name><Name6>Sea Star</Name6><NameType>Primary Name</NameType></Name></Names>
                <IndividualEntityShip>Ship</IndividualEntityShip>
              </Designation>
            </Designations>
            """;

        var result = UkListParser.Parse(xml, "https://example.test");

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("MOHAMMAD HASSAN AKHUND", result.Entries[0].PrimaryName);
        Assert.Contains("Hassan Akhund", result.Entries[0].Aliases);
        Assert.Equal(SanctionsEntryKind.Vessel, result.Entries[1].Kind);
    }

    [Fact]
    public void bis_list_takes_the_name_before_the_address_and_guesses_companies()
    {
        const string csv = "Name_and_Address,Effective_Date,Expiration_Date,Appropriate Federal Register Citations,Type of Denial\r\n"
            + "\"ANDREE AGNESE, 22 RUE DU 11 NOVEMBER 1918, PANTIN, , FR, \",7/11/1985,,50 F.R. 29244 7/18/85,Standard\r\n"
            + "\"ADT ANALOG TRADING LTD, 8019 NIEDERSEEON, , , DE, \",9/10/1981,,46 F.R. 46154,Standard\r\n";

        var entries = BisListParser.Parse(csv, "https://example.test");

        Assert.Equal(2, entries.Count);
        Assert.Equal("ANDREE AGNESE", entries[0].PrimaryName);
        Assert.Equal(SanctionsEntryKind.Individual, entries[0].Kind);
        Assert.Equal(SanctionsEntryKind.Entity, entries[1].Kind);
    }

    [Fact]
    public void french_list_reads_names_and_kinds()
    {
        const string json = """
            {"Publications":{"DatePublication":"2026-12-01T15:54:02+01:00","PublicationDetail":[
              {"IdRegistre":4240,"Nature":"Personne physique","Nom":"SHILKIN","RegistreDetail":[
                {"TypeChamp":"PRENOM","Valeur":[{"Prenom":"Grigory"}]}]},
              {"IdRegistre":9,"Nature":"Personne morale","Nom":"ACME SARL","RegistreDetail":[]}]}}
            """;

        var result = FrListParser.Parse(json, "https://example.test");

        Assert.Equal(2, result.Entries.Count);
        Assert.Contains("SHILKIN", result.Entries[0].PrimaryName);
        Assert.Equal(SanctionsEntryKind.Individual, result.Entries[0].Kind);
        Assert.Equal(SanctionsEntryKind.Entity, result.Entries[1].Kind);
    }

    [Fact]
    public void canada_list_joins_names_and_reads_entities()
    {
        const string xml = """
            <data-set>
              <record>
                <Country-Pays>Belarus / Bélarus</Country-Pays>
                <LastName-NomDeFamille>Atabekov</LastName-NomDeFamille>
                <GivenName-Prenom>Khazalbek</GivenName-Prenom>
                <Aliases-Alias>Hazal Ata</Aliases-Alias>
                <Schedule-Annexe>1, Part 1</Schedule-Annexe>
                <Item-NumeroDarticle>1</Item-NumeroDarticle>
                <DateOfListing-DateDinscription>2020-09-28</DateOfListing-DateDinscription>
              </record>
              <record>
                <Country-Pays>Russia / Russie</Country-Pays>
                <EntityOrShip-EntiteOuNavire>Acme Bank</EntityOrShip-EntiteOuNavire>
                <Item-NumeroDarticle>2</Item-NumeroDarticle>
              </record>
            </data-set>
            """;

        var entries = CaListParser.Parse(xml, "https://example.test");

        Assert.Equal(2, entries.Count);
        Assert.Equal("Khazalbek Atabekov", entries[0].PrimaryName);
        Assert.Equal(SanctionsEntryKind.Individual, entries[0].Kind);
        Assert.Contains("Hazal Ata", entries[0].Aliases);
        Assert.Equal(SanctionsEntryKind.Entity, entries[1].Kind);
    }

    [Fact]
    public void consolidated_screening_list_groups_by_source_and_skips_lists_with_their_own_scraper()
    {
        const string json = """
            {"results":[
              {"source":"Entity List (EL) - Bureau of Industry and Security","name":"Acme Co","type":"Entity","ids":[{"type":"Tax ID","number":"12-345-678"}]},
              {"source":"Specially Designated Nationals (SDN) - Treasury Department","name":"Skipped Person","type":"Individual"}
            ]}
            """;

        var data = CslFeed.Parse(json);

        var pair = Assert.Single(data.EntriesBySource);
        Assert.StartsWith("Entity List", pair.Key, StringComparison.Ordinal);
        Assert.Equal("Acme Co", pair.Value[0].PrimaryName);
        Assert.Contains("12345678", pair.Value[0].Documents);
    }
}
