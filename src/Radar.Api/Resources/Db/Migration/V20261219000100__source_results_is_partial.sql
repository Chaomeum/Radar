-- Completitud de los resultados (ADR 0012, punto 1).
-- source_results.is_partial: la fuente respondio solo en parte (por ejemplo, una edicion de noticias limitada o caida).
-- Un resultado parcial se guarda con expires_at = retrieved_at y la cache nunca lo reutiliza; las filas anteriores quedan completas (0).
ALTER TABLE radar.source_results ADD is_partial BIT NOT NULL CONSTRAINT df_source_results_is_partial DEFAULT 0;
GO
