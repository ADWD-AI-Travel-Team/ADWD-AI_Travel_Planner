from functools import lru_cache

from pydantic import AnyHttpUrl, Field, SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )

    app_name: str = "PlannerAgent"
    environment: str = "development"
    core_api_base_url: AnyHttpUrl = "http://localhost:5000"
    rabbitmq_url: SecretStr = Field(
        default=SecretStr("amqp://guest:guest@localhost:5672/"),
        repr=False,
    )
    rabbitmq_exchange: str = "travel.events"
    rabbitmq_queue: str = "planner-agent.events"
    rabbitmq_dead_letter_queue: str = "planner-agent.dead"
    rabbitmq_dead_letter_routing_key: str = "planner-agent.dead"
    rabbitmq_prefetch_count: int = Field(default=10, ge=1)
    rabbitmq_max_retries: int = Field(default=3, ge=0)
    rabbitmq_retry_base_delay_seconds: float = Field(default=1.0, gt=0)
    rabbitmq_retry_max_delay_seconds: float = Field(default=8.0, gt=0)
    llm_provider_api_key: SecretStr | None = Field(default=None, repr=False)
    llm_model_name: str = "placeholder-model"
    otel_service_name: str = "planner-agent"
    otel_exporter_otlp_endpoint: str | None = None
    log_level: str = "INFO"


@lru_cache
def get_settings() -> Settings:
    return Settings()
