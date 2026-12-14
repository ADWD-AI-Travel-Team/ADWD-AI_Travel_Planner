import asyncio
import logging
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager, suppress
from functools import partial

from aio_pika.abc import AbstractIncomingMessage
from fastapi import FastAPI
from opentelemetry.sdk.metrics import MeterProvider
from opentelemetry.sdk.trace import TracerProvider

from app.api.health import router as health_router
from app.config import Settings, get_settings
from app.messaging.connection import RabbitMQConnection
from app.messaging.consumer import RabbitMQConsumer
from app.messaging.event_dispatcher import EventDispatcher
from app.messaging.events import (
    EventRoutingKey,
    PlacesConfirmedIntegrationEvent,
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)
from app.messaging.integration_event_handlers import (
    PlacesConfirmedIntegrationEventHandler,
    PlanningChangedToAwaitingConfirmationIntegrationEventHandler,
    PlanningCompletedIntegrationEventHandler,
    PlanningRequestedIntegrationEventHandler,
)
from app.messaging.publisher import MessagePublisher, RabbitMQPublisher
from app.observability.logging import configure_logging
from app.observability.metrics import configure_metrics
from app.observability.tracing import configure_tracing


def create_app(settings: Settings | None = None) -> FastAPI:
    active_settings = settings or get_settings()
    configure_logging(active_settings)
    logger = logging.getLogger(__name__)

    @asynccontextmanager
    async def lifespan(application: FastAPI) -> AsyncIterator[None]:
        rabbitmq = RabbitMQConnection(active_settings)
        meter_provider: MeterProvider | None = None
        consumer_task: asyncio.Task[None] | None = None
        try:
            meter_provider, messaging_metrics = configure_metrics(active_settings)
            await rabbitmq.connect()
            application.state.rabbitmq = rabbitmq
            publisher: MessagePublisher = RabbitMQPublisher(
                rabbitmq,
                messaging_metrics,
            )
            application.state.publisher = publisher
            application.state.consumer = RabbitMQConsumer(
                rabbitmq,
                active_settings,
                messaging_metrics,
            )
            event_dispatcher = EventDispatcher()
            event_dispatcher.register(
                EventRoutingKey.PLANNING_REQUESTED.value,
                PlanningRequestedIntegrationEvent,
                partial(PlanningRequestedIntegrationEventHandler, active_settings),
            )
            event_dispatcher.register(
                EventRoutingKey.PLANNING_CHANGED_TO_AWAITING_CONFIRMATION.value,
                PlanningChangedToAwaitingConfirmationIntegrationEvent,
                PlanningChangedToAwaitingConfirmationIntegrationEventHandler,
            )
            event_dispatcher.register(
                EventRoutingKey.PLACES_CONFIRMED.value,
                PlacesConfirmedIntegrationEvent,
                lambda: PlacesConfirmedIntegrationEventHandler(
                    active_settings,
                    publisher=publisher,
                ),
            )
            event_dispatcher.register(
                EventRoutingKey.PLANNING_COMPLETED.value,
                PlanningCompletedIntegrationEvent,
                PlanningCompletedIntegrationEventHandler,
            )

            async def handle_integration_event(message: AbstractIncomingMessage) -> None:
                await event_dispatcher.dispatch(
                    message.routing_key,
                    message.body,
                )

            async def consume_integration_events() -> None:
                while True:
                    try:
                        await application.state.consumer.consume(handle_integration_event)
                        logger.warning("RabbitMQ integration event consumer stopped.")
                    except asyncio.CancelledError:
                        raise
                    except Exception:
                        logger.exception("RabbitMQ integration event consumer failed.")
                    await asyncio.sleep(5)

            consumer_task = asyncio.create_task(
                consume_integration_events(),
                name="planner-agent-integration-event-consumer",
            )
            yield
        finally:
            if consumer_task is not None:
                consumer_task.cancel()
                with suppress(asyncio.CancelledError):
                    await consumer_task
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
