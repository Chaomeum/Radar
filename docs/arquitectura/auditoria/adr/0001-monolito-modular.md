# ADR propuesto 0001: monolito modular con fronteras ejecutables

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-013 y HAL-021

## Contexto

La API ya se organiza por capacidad (`src/Radar.Api/Screening`, `Suppliers`, `Monitoring`, `Results`, `Admin`…), pero las
fronteras no se hacen cumplir: `Monitoring` usa clases internas de `Screening` y `Suppliers`, `RadarDbContext.cs` configura
todo el modelo (35 `DbSet`) y hay consultas EF en controladores. Funcionalidades próximas (casos, malla societaria, modo
light) añadirán módulos. El equipo es pequeño y todo se despliega como una versión (`cd.yml:3`); el 39 % de los commits ya
cruza componentes.

## Decisión

Mantener un único desplegable de API organizado como **monolito modular**:

1. Cada módulo (Clientes y acceso, Ingesta, Búsqueda y screening, Casos y evidencia, Malla societaria, Monitoreo,
   Proveedores) es una carpeta raíz con una interfaz pública (`public` solo en `<Módulo>/Api/*`); el resto, `internal`.
2. Reglas ArchUnit: un módulo solo usa la interfaz pública de otro; los controladores no usan `RadarDbContext`.
3. Configuración EF por módulo (`IEntityTypeConfiguration<T>` en su carpeta, aplicadas con `ApplyConfigurationsFromAssembly`).
4. Las reglas nuevas se introducen con una lista de excepciones que solo se reduce (patrón `FileLayoutKnown.txt`).

## Alternativas consideradas

- **Microservicios por capacidad:** transacciones distribuidas y más operación sin beneficio para el tamaño del equipo.
- **Núcleo + servicio de ingesta separado:** se deja como evolución posible del módulo Ingesta (ver ADR propuesto 0006/0007).
- **No hacer nada:** el acoplamiento cruzado crece con cada módulo nuevo.

## Consecuencias

- Positivas: fronteras verificables, refactorización incremental, una sola transacción local.
- Negativas: trabajo de mover tipos y ajustar visibilidad; varias PR pequeñas.
- Neutras: no cambia contratos públicos ni despliegue.
