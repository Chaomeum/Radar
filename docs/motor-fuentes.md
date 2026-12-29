# Radar · Matriz de cobertura por requisito

[Volver al backlog del motor](backlog-motor.md) · MOT-06 y MOT-07 · [Parámetros del catálogo](parametros-fuentes.xlsx)

Inventario inicial basado en `fa05800`. Revalidar contra la integración, la configuración efectiva del cliente y las fuentes autorizadas. Los números mantienen el orden del pedido original. La agrupación SBS proviene del pedido. Una fila puede corresponder a varios programas y un código puede repetirse.

| Lectura inicial | Significado |
|---|---|
| Candidato   ·   26 | Hay una ruta técnica plausible. Falta demostrar resultados en QA. |
| Parcial   ·   21 | Solo parte del universo, una aproximación o un límite pendiente de aceptación. |
| Inactiva   ·   10 | El catálogo base la deshabilita. Validar acceso y mantenimiento antes de ofrecerla. |
| Por definir   ·   6 | Se necesita la definición del cliente para decidir equivalencia. |
| Brecha   ·   7 | La función solicitada no queda acreditada por el conector relacionado. |

La simulación para Perú supone datos válidos y fuente habilitada. «Pasa filtros» solo contempla país y tipo. Los 21 códigos candidatos o parciales con filtro territorial requieren decisión individual. Para OFAC 5 y 6 validar por separado SDN y cada programa Non-SDN, incluidos SSI, CMIC, PLC y NSMBS.

## Controles por fuente

| Prueba | Caso de control | Aceptación propuesta |
|---|---|---|
| Plan | Persona y empresa PE, país ausente, país extranjero y tipo incompatible. | Cada fila contratada tiene estado y motivo. Comparar con una lista esperada independiente del planificador. |
| Identidad | Positivo oficial vigente, alias, negativo y homónimo con identificador incompatible. | Recuperar el positivo. No atribuir la sanción al homónimo. Si el tipo difiere, advertir sin alterar riesgo. |
| Disponibilidad | Caída, bloqueo, respuesta vacía inesperada, formato nuevo, datos vencidos y documento faltante. | Mostrar fallo, dato faltante o inconcluso según corresponda. Ninguno puede producir un resultado limpio. |
| Cobertura | Más resultados que el límite, varias páginas y respuesta en caché. | Informar periodo, fecha de la fuente, truncamiento, cantidad evaluada y pendiente. Validar reanudación o revisión. |
| Repeticiones | Siete recuperaciones de cinco publicaciones sobre un hecho, dos con título idéntico. | Conservar siete registros y cinco publicaciones accesibles. Agrupar de forma reversible sin elevar riesgo por repetición. |
| Contexto | Mención, víctima, acusado, condenado, absuelto y noticia rectificada. | Exigir fragmento, rol, fecha y etapa procesal. Ante contradicción mostrar ambas versiones y solicitar revisión. |
| Calidad | Dos revisores, desacuerdos resueltos, casos reservados por hecho y por sujeto. | Medir precisión, sensibilidad y abstención por fuente, tipo y rol. Informar tamaño e incertidumbre. Pactar umbrales antes de probar. |
| Salida a piloto | Repetir con respuestas guardadas y contrastar con fuente vigente en QA. | Todos los controles críticos aprobados. Cero omisiones silenciosas en pruebas. Evidencia reproducible, responsable, alerta de caducidad y plan ante caída. |

Registrar en cada fila fecha, versión, referencia de evidencia autorizada, resultado y responsable de pendientes. Acordar primero qué requisitos son obligatorios y distinguir el alcance de las filas 69 y 70.

## Listas recomendadas según el pedido

| N.º | Requisito | Estado inicial | Código | Ámbito | Tipo | Consulta | Natural PE | Empresa PE | Validación pendiente | QA | Evidencia |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | ONU · Consolidada | Candidato | ONU | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Cotejar una persona y una entidad con alias y referencia ONU vigente. | Pendiente | — |
| 2 | ONU · No consolidada | Parcial | ONUNC | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Se deriva del mismo XML por comité. Acordar regímenes y contrastar altas fuera de la consolidada. | Pendiente | — |
| 3 | GAFI · Países y territorios | Candidato | GAFI | Internacional | Ambos | País del sujeto | Pasa filtros | Pasa filtros | Verificar versión de las listas configuradas y cambios de categoría. Es riesgo país, no sanción individual. | Pendiente | — |
| 4 | UE · Terroristas | Parcial | UETERR | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Contrastar el filtro TERR con la lista y vigencia exigidas para CP 931. | Pendiente | — |
| 5 | OFAC · Individual SDN y Non-SDN | Parcial | OFAC | Internacional | Ambos | Nombre o razón social | Pasa filtros | Otro tipo | Probar alias y homónimo. Inventariar programas Non-SDN y probar uno exclusivo de cada programa. | Pendiente | — |
| 6 | OFAC · Entity SDN y Non-SDN | Parcial | OFAC | Internacional | Ambos | Nombre o razón social | Otro tipo | Pasa filtros | Probar razón social y persona homónima. Validar programas Non-SDN por separado. | Pendiente | — |
| 7 | OFAC · Vessel SDN y Non-SDN | Brecha | OFAC | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Definir búsqueda directa por IMO o vínculo con propietario. El motor solo admite personas y empresas. | Pendiente | — |
| 8 | OFAC · Aircraft SDN y Non-SDN | Brecha | OFAC | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Definir matrícula y número de serie o vínculo con operador. Falta tipo de activo. | Pendiente | — |

## Nacionales

| N.º | Requisito | Estado inicial | Código | Ámbito | Tipo | Consulta | Natural PE | Empresa PE | Validación pendiente | QA | Evidencia |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 9 | SUNAT · Deudas coactivas | Parcial | SUNATCOACT | Perú | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar el universo de mayores deudores frente a deuda individual por RUC y fecha. | Pendiente | — |
| 10 | INDECOPI · Mira a quién le compras | Candidato | INDECOPI | Perú | Ambos | DNI o RUC | Pasa filtros | Pasa filtros | Reproducir la caída observada en QA y exigir estado inconcluso. Repetir con expediente vigente al recuperarse. | Pendiente | — |
| 11 | Registro Nacional de Proveedores | Parcial | OSCEPROV | Perú | Jurídica | RUC válido de 11 dígitos | Otro tipo | Pasa filtros | Comparar ficha y campos por RUC con el RNP oficial, incluidos proveedores individuales. | Pendiente | — |
| 12 | Otorongo · Candidatos | Inactiva | OTORONGO | Perú | Natural | Por confirmar | Inactiva | Inactiva | Acordar elecciones y años, confirmar acceso, validar cargo, región y candidato homónimo. | Pendiente | — |
| 13 | OEFA | Candidato | OEFA | Perú | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar resolución, sujeto y estado. Separar investigación de sanción firme. | Pendiente | — |
| 14 | CGR · Ley 29622 | Candidato | CGRANTIGUA | Perú | Natural | Nombre | Pasa filtros | Otro tipo | Probar sanción de este régimen y excluir una de la Ley 31288. | Pendiente | — |
| 15 | CGR · Ley 31288 | Candidato | CGRVIGENTE | Perú | Natural | Nombre | Pasa filtros | Otro tipo | Verificar norma, vigencia y resolución sin mezclar el régimen anterior. | Pendiente | — |
| 16 | MINJUS · Lava Jato | Parcial | MINJUSLJ | Perú | Jurídica | Razón social | Otro tipo | Pasa filtros | Catálogo manual. Exigir respaldo por empresa, fecha y responsable de actualización. | Pendiente | — |
| 17 | Vigencia RNP | Candidato | SEACEVIG | Perú | Jurídica | RUC válido de 11 dígitos | Otro tipo | Pasa filtros | Comparar RUC vigente y vencido con fecha de corte y categoría. | Pendiente | — |
| 18 | Procesos recibidos RNP | Parcial | SEACEPROC | Perú | Jurídica | RUC válido de 11 dígitos | Otro tipo | Pasa filtros | Confirmar qué significa recibido y contrastar identificador, rol del proveedor y periodo. | Pendiente | — |
| 19 | Proveedores Perú | Por definir | OSCEPROV | Perú | Jurídica | RUC válido de 11 dígitos | Sin validar | Sin validar | Solicitar URL y ficha patrón. No contar dos veces el registro del punto 11. | Pendiente | — |
| 20 | INDECOPI · Sanciones | Parcial | INDECOPI | Perú | Ambos | DNI o RUC | Pasa filtros | Pasa filtros | Distinguir sanción de multa pendiente. Comparar con INDECOPIMULTA por expediente. | Pendiente | — |
| 21 | SMV · Sancionados individuales | Brecha | SMV | Perú | Jurídica | Razón social | Sin validar | Sin validar | El catálogo solo admite empresas. Probar una persona sancionada y su homónimo. | Pendiente | — |
| 22 | SUNAT · Información general | Candidato | SUNAT | Perú | Jurídica | RUC válido de 11 dígitos | Otro tipo | Pasa filtros | Validar estado, condición y razón social por RUC. Acordar alcance para personas con negocio. | Pendiente | — |

## Internacionales

| N.º | Requisito | Estado inicial | Código | Ámbito | Tipo | Consulta | Natural PE | Empresa PE | Validación pendiente | QA | Evidencia |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 23 | EU Financial Sanctions | Candidato | UE | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Comparar alias, referencia y fecha de baja con la versión oficial. | Pendiente | — |
| 24 | Offshore Leaks · Entities | Candidato | ICIJ | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Probar nodo entity con ID y procedencia. Verificar límites y paginación. | Pendiente | — |
| 25 | Offshore Leaks · Officers | Candidato | ICIJ | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar nodo officer y relación. No atribuir sanción por aparecer. | Pendiente | — |
| 26 | Offshore Leaks · Intermediaries | Candidato | ICIJ | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Contrastar nodo intermediary e identificar la entidad vinculada. | Pendiente | — |
| 27 | Offshore Leaks · Others | Brecha | ICIJ | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | El recorrido actual contempla tres tipos. Acordar nodo other y probar un ejemplo exclusivo. | Pendiente | — |
| 28 | Interpol · Most wanted | Inactiva | INTERPOL | Internacional | Natural | Nombre | Inactiva | Inactiva | Delimitar avisos públicos disponibles y verificar vigencia y retiro. | Pendiente | — |
| 29 | BIS · Denied Persons List | Candidato | BIS | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar identificador DPL y excluir un registro de otra lista comercial. | Pendiente | — |
| 30 | EE. UU. · Chemical and Biological Weapons Sanctions | Parcial | ACN | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | Confirmar programa específico dentro de no proliferación. Probar caso dentro y fuera. | Pendiente | — |
| 31 | Designated Foreign Terrorist Organizations | Candidato | FTO | EE. UU. | Jurídica | Razón social | Filtro país | Filtro país | Validar organización y fecha de designación, excluyendo retiradas. | Pendiente | — |
| 32 | Delisted Foreign Terrorist Organizations | Candidato | FTODELIST | EE. UU. | Jurídica | Razón social | Filtro país | Filtro país | El retiro por sí solo genera severidad alta en prueba sintética. Validar vigencia y nueva designación. | Pendiente | [T09](qa/mot-01-cobertura.md) |
| 33 | EU Sanctions · Restrictive Measures | Por definir | UE | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Precisar si incluye regímenes territoriales o sectoriales adicionales al punto 23. | Pendiente | — |
| 34 | FINRA | Parcial | FINRA | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | BrokerCheck muestra divulgaciones. Acordar qué acciones disciplinarias deben incluirse. | Pendiente | — |
| 35 | Designated Individuals and Entities by State Department | Parcial | DIE | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | Validar si el filtro SDGT/FTO de OFAC cubre todas las designaciones requeridas. | Pendiente | — |
| 36 | Terrorist Exclusion List | Candidato | TEL | EE. UU. | Jurídica | Razón social | Filtro país | Filtro país | Probar alias y carga en navegador. Distinguir bloqueo de lista vacía. | Pendiente | — |
| 37 | PCAOB · Sancionados | Candidato | PCAOB | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | Confirmar orden disciplinaria y sujeto frente a una simple mención. | Pendiente | — |
| 38 | DEA · Departamento de Justicia | Parcial | DEA | EE. UU. | Natural | Nombre completo | Filtro país | Filtro país | Confirmar que se solicitan fugitivos DEA y no todos los expedientes del DOJ. | Pendiente | — |
| 39 | FCPA Cases | Parcial | FCPA | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | El filtro RSS de SEC no acredita histórico completo ni casos exclusivos del DOJ. | Pendiente | — |
| 40 | Instituto Anticorrupción · Regalos | Por definir | IAREGALOS | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Confirmar si corresponde a la Oficina Anticorrupción argentina y periodo. | Pendiente | — |
| 41 | Instituto Anticorrupción · Viajes | Por definir | IAVIAJES | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Confirmar jurisdicción y cotejar beneficiario y patrocinador del viaje. | Pendiente | — |
| 42 | Gaceta Bolivia | Parcial | GACETABO | Bolivia | Ambos | Nombre o razón social | Filtro país | Filtro país | Búsqueda en título y resumen. Probar una mención exclusiva en el cuerpo. | Pendiente | — |
| 43 | Registro Público de la Propiedad | Inactiva | RPP | Internacional | Ambos | Por confirmar | Inactiva | Inactiva | Definir jurisdicción, acceso autorizado y si se consulta por titular o partida. | Pendiente | — |
| 44 | Superintendencia de Sociedades | Parcial | SUPERSOC | Colombia | Jurídica | Razón social | Filtro país | Filtro país | Confirmar si bastan sociedades supervisadas y verificar razón social por NIT. | Pendiente | — |
| 45 | Superintendencia de Sociedades · Resolución | Brecha | SUPERSOC | Colombia | Jurídica | Razón social | Sin validar | Sin validar | No se acredita consulta específica por resolución. Pedir número y acto de referencia. | Pendiente | — |
| 46 | SIMEV · Junta directiva | Inactiva | SIMEVJD | Colombia | Natural | Por confirmar | Inactiva | Inactiva | Validar miembro, emisor y periodo frente a un exmiembro. | Pendiente | — |
| 47 | Banco Mundial | Candidato | WBDEBARRED | Internacional | Ambos | Nombre y tipo de sujeto | Pasa filtros | Pasa filtros | Compara nombre y tipo. No coteja RUC. Si es obligatorio, definir evidencia adicional para resolver homónimos. | Pendiente | — |
| 48 | DIAN | Inactiva | DIAN | Colombia | Ambos | Por confirmar | Inactiva | Inactiva | Confirmar registro y acceso. Probar NIT y estado con fecha de corte. | Pendiente | — |
| 49 | Panamá Compra · Multadas | Candidato | PANAMULTA | Panamá | Ambos | Nombre o razón social | Filtro país | Filtro país | Cotejar multa y fecha sin inferir inhabilitación. | Pendiente | — |
| 50 | Banco Interamericano de Desarrollo | Candidato | IDB | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar sanción, vigencia y reconocimiento cruzado. | Pendiente | — |
| 51 | Panamá Compra · Inhabilitadas | Candidato | PANAINHAB | Panamá | Ambos | Nombre o razón social | Filtro país | Filtro país | Cotejar intervalo de inhabilitación y proveedor rehabilitado. | Pendiente | — |
| 52 | Consultoría Jurídica · Rep. Dominicana | Inactiva | CJRD | Rep. Dominicana | Ambos | Por confirmar | Inactiva | Inactiva | Definir acto consultado, acceso y ejemplo de decreto. | Pendiente | — |
| 53 | Francia · Liste Unique | Candidato | FR | Internacional | Ambos | Nombre o razón social | Pasa filtros | Pasa filtros | Verificar identificador, alias y medida vigente frente a una retirada. | Pendiente | — |
| 54 | FBI · Most wanted | Candidato | FBI | EE. UU. | Natural | Nombre completo | Filtro país | Filtro país | Probar alias y ficha retirada. Acordar categorías públicas incluidas. | Pendiente | — |
| 55 | PACO Colombia | Candidato | PACO | Colombia | Ambos | Nombre o razón social | Filtro país | Filtro país | Acordar conjunto, verificar expediente y corte de actualización. | Pendiente | — |
| 56 | Sistema Integrado de Compras Públicas CR | Inactiva | SICOPCR | Costa Rica | Jurídica | Por confirmar | Inactiva | Inactiva | Acordar módulo, acceso y ejemplo de proveedor sancionado. | Pendiente | — |
| 57 | SEC Enforcement and Press Releases | Parcial | SECENF | EE. UU. | Ambos | Nombre o razón social | Filtro país | Filtro país | Medir ventana RSS y probar expediente histórico fuera del feed reciente. | Pendiente | — |
| 58 | SIGEP · Información general | Parcial | SIGEP | Colombia | Natural | Nombre completo | Filtro país | Filtro país | El conjunto de servidores y PEP puede diferir del universo requerido. Contrastar ficha. | Pendiente | — |
| 59 | SIGEP · Detalle | Brecha | SIGEP | Colombia | Natural | Nombre completo | Sin validar | Sin validar | Falta acreditar campos de detalle y vínculo inequívoco con la ficha del punto 58. | Pendiente | — |
| 60 | SECOP I · Multas y sanciones | Candidato | SECOP | Colombia | Ambos | Nombre o razón social | Filtro país | Filtro país | Verificar contrato, proveedor y sanción específica de SECOP I. | Pendiente | — |
| 61 | Gaceta Oficial Panamá · Palabras clave | Parcial | GACETAPA | Panamá | Ambos | Nombre o razón social | Filtro país | Filtro país | Se busca por título. Confirmar si se exige texto completo o palabras libres. | Pendiente | — |
| 62 | SIMEV · Representantes legales | Candidato | SIMEVRL | Colombia | Natural | Nombre completo | Filtro país | Filtro país | Confirmar emisor, representante y vigencia del cargo. | Pendiente | — |
| 63 | SIMEV · Agente de cumplimiento | Inactiva | SIMEVAC | Colombia | Natural | Por confirmar | Inactiva | Inactiva | Confirmar acceso y probar titular frente a suplente. | Pendiente | — |
| 64 | SIMEV · Contadores | Inactiva | SIMEVCO | Colombia | Natural | Por confirmar | Inactiva | Inactiva | Validar contador y periodo, diferenciando auditor. | Pendiente | — |
| 65 | SIMEV · Comité de auditoría | Inactiva | SIMEVCA | Colombia | Natural | Por confirmar | Inactiva | Inactiva | Verificar integrante, emisor y vigencia. | Pendiente | — |
| 66 | Gaceta Oficial Panamá · Entidad | Brecha | GACETAPA | Panamá | Ambos | Nombre o razón social | Sin validar | Sin validar | Se extrae el emisor pero se busca por título. Probar emisor ausente del título. | Pendiente | — |
| 67 | Banco de Inglaterra | Por definir | UK | Internacional | Ambos | Nombre o razón social | Sin validar | Sin validar | Comparar la lista británica requerida con UK y confirmar autoridad, versión e histórico. | Pendiente | — |
| 68 | Vendata Venezuela | Parcial | VENDATA | Venezuela | Ambos | Nombre o razón social | Filtro país | Filtro país | Se leen hojas de sanciones. Confirmar si se esperan otros conjuntos. | Pendiente | — |

## Medios

| N.º | Requisito | Estado inicial | Código | Ámbito | Tipo | Consulta | Natural PE | Empresa PE | Validación pendiente | QA | Evidencia |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 69 | Adverse Media News | Parcial | AM | Internacional | Ambos | Nombre y país de edición | Pasa filtros | Pasa filtros | Preservar cada aparición y publicación, incluyendo réplicas. Comprobar límites y anexo completo. | Pendiente | — |
| 70 | Adverse Media | Por definir | AM | Internacional | Ambos | Nombre y país de edición | Sin validar | Sin validar | Acordar si significa análisis, otro proveedor o distinta cobertura. Hoy comparte AM. | Pendiente | — |
