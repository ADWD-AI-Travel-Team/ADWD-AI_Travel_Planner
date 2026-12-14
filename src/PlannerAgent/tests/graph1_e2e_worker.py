"""Synthetic-only worker used by the opt-in Core-to-broker integration test."""

import asyncio
import os
import ssl
from contextlib import nullcontext
from unittest.mock import patch

import httpx
from aio_pika.abc import AbstractIncomingMessage
from aio_pika.exceptions import QueueEmpty
from opentelemetry import metrics

from app.config import get_settings
from app.messaging.connection import RabbitMQConnection
from app.messaging.consumer import RabbitMQConsumer
from app.messaging.event_dispatcher import EventDispatcher
from app.messaging.events import EventRoutingKey, PlanningRequestedIntegrationEvent
from app.messaging.integration_event_handlers import PlanningRequestedIntegrationEventHandler
from app.observability.metrics import MessagingMetrics


class FixtureModel:
    def __init__(self, client: object, model_name: str) -> None:
        pass

    @classmethod
    def from_settings(cls, settings: object) -> "FixtureModel":
        return cls(object(), "fixture")

    async def aclose(self) -> None:
        pass

    async def select_tool(self, model_context: dict[str, object], available: list[str]) -> str:
        return available[0] if available else "none"

    async def propose(self, planning_data: str, *, repair: bool) -> dict[str, object]:
        if repair:
            raise RuntimeError("The fixture proposal unexpectedly required repair.")
        return {
            "candidates": [
                {
                    "placeId": f"p{i:03}",
                    "scores": [
                        {"travelerAlias": "traveler-1", "score": 8, "reason": "Matches history."}
                    ],
                }
                for i in range(1, 9)
            ],
            "dayFramework": [
                {"date": "2026-12-20", "morning": ["p001"], "afternoon": [], "evening": []}
            ],
        }


async def main() -> None:
    core_ca = os.environ.pop("SSL_CERT_FILE")
    client_type = httpx.AsyncClient

    def test_client(
        *, base_url: str = "", timeout: float = 20.0, trust_env: bool = True
    ) -> httpx.AsyncClient:
        if base_url:
            return client_type(
                base_url=base_url,
                timeout=timeout,
                verify=ssl.create_default_context(cafile=core_ca),
            )
        return client_type(timeout=timeout, trust_env=trust_env)

    settings = get_settings()
    connection = RabbitMQConnection(settings)
    await connection.connect()
    meter = metrics.get_meter("graph1.synthetic-e2e")
    counters = MessagingMetrics(
        messages_published=meter.create_counter("graph1.e2e.published"),
        messages_consumed=meter.create_counter("graph1.e2e.consumed"),
        messages_retried=meter.create_counter("graph1.e2e.retried"),
        messages_dead_lettered=meter.create_counter("graph1.e2e.dead"),
    )
    dispatcher = EventDispatcher()
    dispatcher.register(
        EventRoutingKey.PLANNING_REQUESTED.value,
        PlanningRequestedIntegrationEvent,
        PlanningRequestedIntegrationEventHandler,
    )

    handled = False

    async def handle(message: AbstractIncomingMessage) -> None:
        nonlocal handled
        await dispatcher.dispatch(message.routing_key, message.body)
        handled = True

    try:
        print("READY", flush=True)
        model = (
            nullcontext()
            if os.environ.get("GRAPH1_E2E_MODEL") == "live"
            else patch("app.agent.graph1_runtime.GeminiCandidateModel", FixtureModel)
        )
        with model, patch("app.agent.graph1_runtime.httpx.AsyncClient", test_client):
            consumer = RabbitMQConsumer(connection, settings, counters)
            async with asyncio.timeout(105):
                while not handled:
                    try:
                        await consumer.consume_once(handle, timeout=1)
                    except QueueEmpty:
                        await asyncio.sleep(0.1)
    finally:
        await connection.close()


if __name__ == "__main__":
    asyncio.run(main())
