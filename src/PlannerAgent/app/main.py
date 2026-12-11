from collections.abc import AsyncIterator
from contextlib import asynccontextmanager

from fastapi import FastAPI
from opentelemetry.sdk.metrics import MeterProvider
from opentelemetry.sdk.trace import TracerProvider

from app.api.health import router as health_router
from app.config import Settings, get_settings
from app.integrations.core_client import CoreClient
from app.messaging.connection import RabbitMQConnection
from app.messaging.consumer import RabbitMQConsumer
from app.messaging.publisher import RabbitMQPublisher
from app.observability.logging import configure_logging
from app.observability.metrics import configure_metrics
from app.observability.tracing import configure_tracing


def create_app(settings: Settings | None = None) -> FastAPI:
    active_settings = settings or get_settings()
    configure_logging(active_settings)

    @asynccontextmanager
    async def lifespan(application: FastAPI) -> AsyncIterator[None]:
        rabbitmq = RabbitMQConnection(active_settings)
        meter_provider: MeterProvider | None = None
        try:
            meter_provider, messaging_metrics = configure_metrics(active_settings)
            await rabbitmq.connect()
            application.state.rabbitmq = rabbitmq
            application.state.publisher = RabbitMQPublisher(
                rabbitmq,
                messaging_metrics,
            )
            application.state.consumer = RabbitMQConsumer(
                rabbitmq,
                active_settings,
                messaging_metrics,
            )
            application.state.core_client = CoreClient(
                active_settings.core_api_base_url,
            )
            yield
        finally:
            await rabbitmq.close()
            if meter_provider is not None:
                meter_provider.shutdown()
            application.state.tracer_provider.shutdown()

    application = FastAPI(title=active_settings.app_name, lifespan=lifespan)
    application.state.settings = active_settings
    application.state.tracer_provider: TracerProvider = configure_tracing(
        application,
        active_settings,
    )
    application.include_router(health_router)
    return application


app = create_app()
