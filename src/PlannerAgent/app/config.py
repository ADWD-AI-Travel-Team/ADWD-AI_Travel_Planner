import ssl
from functools import lru_cache
from pathlib import Path
from typing import Literal

from pydantic import Field, SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


def core_ssl_verify(ca_file: str | None) -> ssl.SSLContext | bool:
    """Build the TLS verification setting for Core API connections."""
    if not ca_file:
        return True
    if not Path(ca_file).is_file():
        raise FileNotFoundError(f"CORE_CA_FILE does not exist: {ca_file}")
    return ssl.create_default_context(cafile=ca_file)


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )

    app_name: str = "PlannerAgent"
    environment: str = "development"
    rabbitmq_url: SecretStr = Field(
        default=SecretStr("amqp://guest:guest@localhost:5672/"),
        repr=False,
    )
    rabbitmq_exchange: str = "ai-travel-events"
    rabbitmq_queue: str = "planner-agent.events"
    rabbitmq_dead_letter_queue: str = "planner-agent.dead"
    rabbitmq_dead_letter_routing_key: str = "planner-agent.dead"
    rabbitmq_prefetch_count: int = Field(default=10, ge=1)
    rabbitmq_max_retries: int = Field(default=3, ge=0)
    rabbitmq_retry_base_delay_seconds: float = Field(default=1.0, gt=0)
    rabbitmq_retry_max_delay_seconds: float = Field(default=8.0, gt=0)
    graph1_core_url: str = "https://localhost:7204"
    core_ca_file: str | None = None
    graph1_worker_secret: SecretStr | None = Field(default=None, repr=False)
    core_api_base_url: str | None = None
    mcp_secret_key: SecretStr | None = Field(default=None, repr=False)
    mcp_timeout_seconds: float = Field(default=10.0, gt=0)
    gemini_api_key: SecretStr | None = Field(default=None, repr=False)
    gemini_model_name: str = "gemini-3.5-flash-lite"
    groq_api_key: SecretStr | None = Field(default=None, repr=False)
    groq_model_name: str = "openai/gpt-oss-120b"
    groq_base_url: str = "https://api.groq.com/openai/v1"
    groq_timeout_seconds: float = Field(default=90.0, gt=0)
    groq_max_completion_tokens: int | None = Field(default=500, gt=0)
    cloudinary_cloud_name: str | None = None
    cloudinary_api_key: SecretStr | None = Field(default=None, repr=False)
    cloudinary_api_secret: SecretStr | None = Field(default=None, repr=False)
    cloudinary_delivery_type: Literal["authenticated", "private", "upload"] = "authenticated"
    otel_service_name: str = "planner-agent"
    otel_exporter_otlp_endpoint: str | None = None
    otel_exporter_otlp_protocol: Literal["grpc", "http/protobuf"] = "grpc"
    otel_exporter_otlp_headers: SecretStr | None = Field(default=None, repr=False)
    log_level: str = "INFO"


@lru_cache
def get_settings() -> Settings:
    return Settings()
