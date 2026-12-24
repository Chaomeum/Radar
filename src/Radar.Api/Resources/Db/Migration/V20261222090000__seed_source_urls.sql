-- Every source address lives in radar.sources.settings, so an administrator can change it without a release.
-- The defaults are the ones the scrapers already use (Radar.Sources/SourceUrlDefaults.cs; an architecture test
-- keeps both in step). A key that already has a value is never overwritten. Rows of sources that do not exist are ignored.

DECLARE @urls TABLE (code NVARCHAR(50) NOT NULL, setting_key NVARCHAR(50) NOT NULL, setting_value NVARCHAR(1000) NOT NULL);

INSERT INTO @urls (code, setting_key, setting_value) VALUES
    (N'ACN', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'AM', N'baseUrl', N'https://www.bing.com'),
    (N'AM', N'googleBaseUrl', N'https://news.google.com'),
    (N'BIS', N'pageUrl', N'https://www.bis.gov/licensing/end-user-guidance/denied-persons-list-dpl'),
    (N'CA', N'detailsUrl', N'https://www.international.gc.ca/world-monde/international_relations-relations_internationales/sanctions/consolidated-consolide.aspx?lang=eng'),
    (N'CA', N'listUrl', N'https://www.international.gc.ca/world-monde/assets/office_docs/international_relations-relations_internationales/sanctions/sema-lmes.xml'),
    (N'CGRANTIGUA', N'pageUrl', N'https://www.gob.pe/institucion/contraloria/informes-publicaciones/2706979-registro-de-sanciones-inscritas-y-vigentes'),
    (N'CGRVIGENTE', N'pageUrl', N'https://www.gob.pe/institucion/contraloria/informes-publicaciones/2706979-registro-de-sanciones-inscritas-y-vigentes'),
    (N'CMIC', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'CONTADORES', N'detailsUrl', N'https://www.datos.gov.co/d/fs36-azrv'),
    (N'CONTADORES', N'endpoint', N'https://www.datos.gov.co/resource/fs36-azrv.json'),
    (N'DEA', N'baseUrl', N'https://www.dea.gov'),
    (N'DIE', N'altUrl', N'https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/ALT.CSV'),
    (N'DIE', N'sdnUrl', N'https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/SDN.CSV'),
    (N'EL', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'FBI', N'endpoint', N'https://api.fbi.gov/wanted/v1/list'),
    (N'FINRA', N'endpoint', N'https://api.brokercheck.finra.org/search'),
    (N'FR', N'detailsUrl', N'https://gels-avoirs.dgtresor.gouv.fr/'),
    (N'FR', N'listUrl', N'https://gels-avoirs.dgtresor.gouv.fr/ApiPublic/api/v1/publication/derniere-publication-flux-json'),
    (N'FTO', N'listUrl', N'https://www.state.gov/foreign-terrorist-organizations/'),
    (N'FTODELIST', N'listUrl', N'https://www.state.gov/foreign-terrorist-organizations/'),
    (N'GACETABO', N'baseUrl', N'https://www.gacetaoficialdebolivia.gob.bo'),
    (N'GACETAPA', N'baseUrl', N'https://www.gacetaoficial.gob.pa'),
    (N'GOBPE', N'baseUrl', N'https://www.gob.pe'),
    (N'IAREGALOS', N'baseUrl', N'https://datos.jus.gob.ar'),
    (N'IAVIAJES', N'baseUrl', N'https://datos.jus.gob.ar'),
    (N'ICIJ', N'endpoint', N'https://offshoreleaks.icij.org/api/v1/reconcile'),
    (N'ICIJ', N'nodeUrl', N'https://offshoreleaks.icij.org/nodes/'),
    (N'IDB', N'datastoreUrl', N'https://data.iadb.org/api/3/action/datastore_search?resource_id=cd0bd9ac-18c6-44bc-8592-9be468c2efd9&limit=5000'),
    (N'IDB', N'detailsUrl', N'https://www.iadb.org/en/who-we-are/transparency/sanctions-system'),
    (N'INDECOPI', N'apiUrl', N'https://servicios.indecopi.gob.pe/appDPCMAQLCApi/api'),
    (N'INDECOPI', N'tokenUrl', N'https://servicios.indecopi.gob.pe/appTodosServicioAutorizacion/oauth/token'),
    (N'INDECOPIMULTA', N'apiUrl', N'https://servicios.indecopi.gob.pe/appDPCMAQLCApi/api'),
    (N'INDECOPIMULTA', N'tokenUrl', N'https://servicios.indecopi.gob.pe/appTodosServicioAutorizacion/oauth/token'),
    (N'INVIMA', N'detailsUrl', N'https://www.datos.gov.co/d/rq4n-pzga'),
    (N'INVIMA', N'endpoint', N'https://www.datos.gov.co/resource/rq4n-pzga.json'),
    (N'ITAR', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'MEU', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'NSMBS', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'OEFA', N'detailsUrl', N'https://datosabiertos.oefa.gob.pe/dataviews/262241/registros-actos-administrativos/'),
    (N'OEFA', N'listUrl', N'https://datosabiertos.oefa.gob.pe/rest/datastreams/294458/data.csv'),
    (N'OFAC', N'altUrl', N'https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/ALT.CSV'),
    (N'OFAC', N'sdnUrl', N'https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/SDN.CSV'),
    (N'ONU', N'detailsUrl', N'https://main.un.org/securitycouncil/en/content/un-sc-consolidated-list'),
    (N'ONU', N'listUrl', N'https://scsanctions.un.org/resources/xml/en/consolidated.xml'),
    (N'ONUNC', N'detailsUrl', N'https://main.un.org/securitycouncil/en/content/un-sc-consolidated-list'),
    (N'ONUNC', N'listUrl', N'https://scsanctions.un.org/resources/xml/en/consolidated.xml'),
    (N'OSCECONTR', N'baseUrl', N'https://eap.osce.gob.pe/perfilprov-bus/1.0/ficha'),
    (N'OSCEPROV', N'baseUrl', N'https://eap.osce.gob.pe/perfilprov-bus/1.0/ficha'),
    (N'PACO', N'detailsUrl', N'https://www.datos.gov.co/d/4n4q-k399'),
    (N'PACO', N'endpoint', N'https://www.datos.gov.co/resource/4n4q-k399.json'),
    (N'PANAINHAB', N'listUrl', N'https://www.panamacompra.gob.pa/Security/AmbientePublico.asmx/proveedoresInhabilitados'),
    (N'PANAMULTA', N'listUrl', N'https://www.panamacompra.gob.pa/Security/AmbientePublico.asmx/ProveedoresMultados'),
    (N'PCAOB', N'pageUrl', N'https://pcaobus.org/oversight/enforcement/settled-disciplinary-orders'),
    (N'PCAOB', N'searchUrl', N'https://pcaob.searchapi-na.hawksearch.com/api/v2/search/'),
    (N'PLC', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'SEACEPROC', N'queryUrl', N'https://bi.seace.gob.pe/pentaho/plugin/cda/api/doQuery?'),
    (N'SEACEVIG', N'queryUrl', N'https://bi.seace.gob.pe/pentaho/plugin/cda/api/doQuery?'),
    (N'SECOP', N'detailsUrl', N'https://www.datos.gov.co/d/4n4q-k399'),
    (N'SECOP', N'endpoint', N'https://www.datos.gov.co/resource/4n4q-k399.json'),
    (N'SECOPII', N'detailsUrl', N'https://www.datos.gov.co/d/it5q-hg94'),
    (N'SECOPII', N'endpoint', N'https://www.datos.gov.co/resource/it5q-hg94.json'),
    (N'SIC', N'detailsUrl', N'https://www.datos.gov.co/d/73dx-n59j'),
    (N'SIC', N'endpoint', N'https://www.datos.gov.co/resource/73dx-n59j.json'),
    (N'SIGEP', N'detailsUrl', N'https://www.datos.gov.co/d/3qxn-uc22'),
    (N'SIGEP', N'endpoint', N'https://www.datos.gov.co/resource/3qxn-uc22.json'),
    (N'SIMEVRL', N'detailsUrl', N'https://www.datos.gov.co/d/sr9n-792w'),
    (N'SIMEVRL', N'endpoint', N'https://www.datos.gov.co/resource/sr9n-792w.json'),
    (N'SIRI', N'detailsUrl', N'https://www.datos.gov.co/d/iaeu-rcn6'),
    (N'SIRI', N'endpoint', N'https://www.datos.gov.co/resource/iaeu-rcn6.json'),
    (N'SMV', N'pageUrl', N'https://www.smv.gob.pe/ServicioSancionesImpuestas/frm_SancionesEmpresas?data=6D9FF7643381613ADE8EEBB66B8E0CF2C6CC64BCC4'),
    (N'SSI', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'SUNAT', N'baseUrl', N'https://e-consultaruc.sunat.gob.pe'),
    (N'SUNATCOACT', N'detailsUrl', N'https://www.gob.pe/institucion/sunat/informes-publicaciones/5642889-listado-de-principales-contribuyentes-con-mayor-deuda-exigible-en-cobranza-coactiva-incluye-informacion-de-sus-representantes-legales'),
    (N'SUNATCOACT', N'listUrl', N'https://www.sunat.gob.pe/padronesnotificaciones/deudaExigibleControlDeuda/pgdt-Deuda.xlsm'),
    (N'SUPERSOC', N'detailsUrl', N'https://www.datos.gov.co/d/dd55-74ss'),
    (N'SUPERSOC', N'endpoint', N'https://www.datos.gov.co/resource/dd55-74ss.json'),
    (N'TEL', N'listUrl', N'https://www.state.gov/terrorist-exclusion-list/'),
    (N'UE', N'detailsUrl', N'https://www.sanctionsmap.eu/#/main'),
    (N'UE', N'listUrl', N'https://webgate.ec.europa.eu/fsd/fsf/public/files/xmlFullSanctionsList_1_1/content?token=dG9rZW4tMjAxNw'),
    (N'UETERR', N'detailsUrl', N'https://www.sanctionsmap.eu/#/main'),
    (N'UETERR', N'listUrl', N'https://webgate.ec.europa.eu/fsd/fsf/public/files/xmlFullSanctionsList_1_1/content?token=dG9rZW4tMjAxNw'),
    (N'UK', N'detailsUrl', N'https://www.gov.uk/government/publications/the-uk-sanctions-list'),
    (N'UK', N'listUrl', N'https://sanctionslist.fcdo.gov.uk/docs/UK-Sanctions-List.xml'),
    (N'UVL', N'listUrl', N'https://data.trade.gov/downloadable_consolidated_screening_list/v1/consolidated.json'),
    (N'VENDATA', N'pageUrl', N'https://vendata.org/site/sanciones-y-sancionados-2008-2018/'),
    (N'WBDEBARRED', N'detailsUrl', N'https://www.worldbank.org/en/projects-operations/procurement/debarred-firms'),
    (N'WBDEBARRED', N'listUrl', N'https://apigwext.worldbank.org/dvsvc/v1.0/json/APPLICATION/ADOBE_EXPRNCE_MGR/FIRM/SANCTIONED_FIRM');

-- JSON_MODIFY changes one key per row and statement, so each source gets its keys in successive passes.
DECLARE @numbered TABLE (code NVARCHAR(50) NOT NULL, setting_key NVARCHAR(50) NOT NULL, setting_value NVARCHAR(1000) NOT NULL, position INT NOT NULL);

INSERT INTO @numbered (code, setting_key, setting_value, position)
SELECT code, setting_key, setting_value, ROW_NUMBER() OVER (PARTITION BY code ORDER BY setting_key)
FROM @urls;

DECLARE @pass INT = 1;
DECLARE @passes INT = (SELECT MAX(position) FROM @numbered);

WHILE @pass <= @passes
BEGIN
    UPDATE s
    SET settings = JSON_MODIFY(s.settings, N'$.' + n.setting_key, n.setting_value),
        updated_at = SYSDATETIMEOFFSET()
    FROM radar.sources AS s
    INNER JOIN @numbered AS n ON n.code = s.code AND n.position = @pass
    WHERE JSON_VALUE(s.settings, N'$.' + n.setting_key) IS NULL;

    SET @pass += 1;
END;
