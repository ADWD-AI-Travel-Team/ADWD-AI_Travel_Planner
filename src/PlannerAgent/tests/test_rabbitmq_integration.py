import asyncio
import os
import uuid

import pytest
from aio_pika.abc import AbstractIncomingMessage
from opentelemetry import metrics as otel_metrics

from app.config import get_settings
from app.messaging.connection import RabbitMQConnection
from app.messaging.consumer import RabbitMQConsumer
from app.messaging.publisher import RabbitMQPublisher
from app.observability.metrics import MessagingMetrics

pytestmark = pytest.mark.skipif(
    os.getenv("RUN_RABBITMQ_INTEGRATION") != "1",
    reason="Set RUN_RABBITMQ_INTEGRATION=1 when a RabbitMQ broker is available.",
)


@pytest.mark.asyncio
async def test_message_can_be_published_and_manually_consumed() -> None:
    settings = get_settings()
    connection = RabbitMQConnection(settings)
    await connection.connect()
    meter = otel_metrics.get_meter("project_planner_agent.tests")
    messaging_metrics = MessagingMetrics(
        messages_published=meter.create_counter("test.messages.published"),
        messages_consumed=meter.create_counter("test.messages.consumed"),
        messages_retried=meter.create_counter("test.messages.retried"),
        messages_dead_lettered=meter.create_counter("test.messages.dead_lettered"),
    )
    routing_key = f"integration-test.{uuid.uuid4().hex}"
    queue = await connection.declare_queue(
        f"planner-agent-test-{uuid.uuid4().hex}",
        routing_key,
        durable=False,
        exclusive=True,
        auto_delete=True,
    )
    publisher = RabbitMQPublisher(connection, messaging_metrics)
    consumer = RabbitMQConsumer(
        connection,
        settings,
        messaging_metrics,
        queue=queue,
    )
    received: asyncio.Future[bytes] = asyncio.get_running_loop().create_future()

    async def handle_message(message: AbstractIncomingMessage) -> None:
        if not received.done():
            received.set_result(message.body)

    try:
        await publisher.publish(routing_key, {"test": "round-trip"})
        await consumer.consume_once(handle_message)
        assert await asyncio.wait_for(received, timeout=5) == b'{"test": "round-trip"}'
    finally:
        await connection.close()
