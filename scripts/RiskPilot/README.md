# Radar · Decisión sobre investigación por niveles

Desde la raíz, con .NET SDK 10, ejecutar `dotnet run --project scripts/RiskPilot`.
En ocho casos ficticios se verifica la severidad máxima con el código de Radar y se compara con una ruta propuesta. Un desacuerdo con el resultado esperado interrumpe la prueba.

## Qué mostrar a Luis

Comparar las dos primeras filas. Ambas dan None. Con 3/3 fuentes aplicables completadas y cero hallazgos se puede informar el alcance revisado. Con 1/3 queda trabajo pendiente. Comparar después las dos alertas High con identidad ambigua y corroborada. La alerta se conserva en ambos casos. La identidad es un dato simulado y requiere validación independiente.

| Nivel propuesto | Acción humana | Condición |
|---|---|---|
| N1 | Informar sin hallazgos dentro del alcance | Cobertura completa con al menos una fuente y sin hallazgos |
| N2 | Verificar identidad, completar cobertura o revisar hallazgos | Identidad dudosa con prioridad sobre el escalamiento, datos insuficientes o severidad baja o media |
| N3 | Solicitar revisión especializada | Severidad alta sin duda de identidad en el supuesto de prueba. Las fuentes pendientes siguen visibles |

El piloto asume fuentes aplicables ya identificadas y una identidad común por caso. Antes de integrar, evaluar identidad por hallazgo para evitar que un homónimo oculte una alerta independiente. No estima precisión, no decide sobre el tercero y no ejecuta investigaciones adicionales.

## Decisiones antes de QA

1. Confirmar si los niveles se refieren a profundidad de revisión, expansión a vinculados (propuesta de malla societaria, PR 211) o ambas. Acordar fuentes autorizadas, alcance y responsable de cada nivel.
2. Validar con Legal la finalidad, los datos permitidos, accesos, retención y auditoría. D-8 trata el envío a Foundry y D-9 la auditoría y retención. Consultar docs/traspaso.md, secciones 5 y 7.
3. Convertir observaciones de QA en casos con resultados esperados. Comparar motor, API y PDF por fuente, incluyendo fallos y homónimos. Tras aprobación, probar en paralelo sin modificar las decisiones actuales y revisar discrepancias con un analista antes de habilitar cambios.

La ejecución local no usa IA, datos de clientes, API, Docker ni paquetes privados. No cambia el servicio desplegado.
