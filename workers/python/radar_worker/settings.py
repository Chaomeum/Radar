"""Worker configuration from environment variables (the defaults are enough to run everything locally)."""

from __future__ import annotations

import os
from dataclasses import dataclass

# Well-known public Azurite key: only useful for local development.
AZURITE_CONNECTION_STRING = (
    "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;"
    "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;"
    "BlobEndpoint=http://127.0.0.1:10000/devstoreaccount1;"
)

ALLOW_DEV_STORAGE_VARIABLE = "RADAR_PYTHON_ALLOW_DEV_STORAGE"


class ConfigurationError(Exception):
    """The worker is not configured well enough to start."""


@dataclass(frozen=True)
class Settings:
    kafka_bootstrap_servers: str = "localhost:9094"
    consumer_group: str = "radar-worker-python"
    consumers: int = 2
    max_attempts: int = 2
    retry_delay_seconds: int = 5
    max_processing_seconds: int = 270
    max_delivery_attempts: int = 5
    evidences_connection_string: str | None = None
    evidences_service_uri: str | None = None
    evidences_container: str = "radar-evidences"
    log_level: str = "INFO"
    health_host: str = "127.0.0.1"
    health_port: int = 0
    capture_calls: bool = False

    @staticmethod
    def from_environment() -> "Settings":
        env = os.environ
        connection_string = env.get("RADAR_EVIDENCES_CONNECTION_STRING") or None
        service_uri = env.get("RADAR_EVIDENCES_SERVICE_URI") or None
        if connection_string is None and service_uri is None:
            if env.get(ALLOW_DEV_STORAGE_VARIABLE, "").strip().lower() not in ("1", "true", "yes"):
                raise ConfigurationError(
                    "No evidence storage is configured: set RADAR_EVIDENCES_SERVICE_URI or RADAR_EVIDENCES_CONNECTION_STRING "
                    f"(or {ALLOW_DEV_STORAGE_VARIABLE}=true to use Azurite locally)."
                )
            connection_string = AZURITE_CONNECTION_STRING
        return Settings(
            kafka_bootstrap_servers=env.get("KAFKA_BOOTSTRAP_SERVERS", "localhost:9094"),
            consumer_group=env.get("RADAR_PYTHON_CONSUMER_GROUP", "radar-worker-python"),
            consumers=max(1, int(env.get("RADAR_PYTHON_CONSUMERS", "2"))),
            max_attempts=max(1, min(10, int(env.get("RADAR_PYTHON_MAX_ATTEMPTS", "2")))),
            retry_delay_seconds=max(0, int(env.get("RADAR_PYTHON_RETRY_DELAY_SECONDS", "5"))),
            max_processing_seconds=max(1, int(env.get("RADAR_PYTHON_MAX_PROCESSING_SECONDS", "270"))),
            max_delivery_attempts=max(1, int(env.get("RADAR_PYTHON_MAX_DELIVERY_ATTEMPTS", "5"))),
            evidences_connection_string=connection_string,
            evidences_service_uri=service_uri,
            evidences_container=env.get("RADAR_EVIDENCES_CONTAINER", "radar-evidences"),
            log_level=env.get("RADAR_LOG_LEVEL", "INFO"),
            health_host=env.get("RADAR_PYTHON_HEALTH_HOST", "127.0.0.1"),
            health_port=max(0, int(env.get("RADAR_PYTHON_HEALTH_PORT", "0"))),
            capture_calls=env.get("RADAR_DIAGNOSTICS_CAPTURE_CALLS", "").strip().lower() in ("1", "true", "yes"),
        )
