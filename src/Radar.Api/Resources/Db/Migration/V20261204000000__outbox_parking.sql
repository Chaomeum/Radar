-- Outbox: un mensaje que Kafka rechaza una y otra vez se aparta (parked_at) en vez de bloquear los que vienen detras.

ALTER TABLE radar.outbox_messages ADD parked_at DATETIMEOFFSET NULL;

EXEC (N'DROP INDEX ix_outbox_messages_unpublished ON radar.outbox_messages');
EXEC (N'CREATE INDEX ix_outbox_messages_unpublished ON radar.outbox_messages (created_at) WHERE published_at IS NULL AND parked_at IS NULL');
EXEC (N'CREATE INDEX ix_outbox_messages_parked ON radar.outbox_messages (parked_at) WHERE parked_at IS NOT NULL AND published_at IS NULL');
