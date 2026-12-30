-- Legacy screenings have no verifiable policy. Do not infer one from today's catalog.
ALTER TABLE radar.screening_requests ADD policy_key VARCHAR(64) NULL;
