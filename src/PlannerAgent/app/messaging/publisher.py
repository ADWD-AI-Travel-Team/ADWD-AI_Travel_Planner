import json
from collections.abc import Mapping
from typing import Protocol

import aio_pika
from pydantic import BaseModel

from app.messaging.connection import RabbitMQConnection
from app.messaging.events import EventRoutingKey
from app.observability.metrics import MessagingMetrics


class MessagePublisher(Protocol):
    async def publish(
        self,
        routing_key: EventRoutingKey | str,
        payload: BaseModel | Mapping[str, object] | bytes,
        *,
        message_id: str | None = None,
        correlation_id: str | None = None,
    ) -> None: ...


class RabbitMQPublisher(MessagePublisher):
    def __init__(
        self,
        connection: RabbitMQConnection,
        metrics: MessagingMetrics,
    ) -> None:
        self._connection = connection
        self._metrics = metrics

    async def publish(
        self,
        routing_key: EventRoutingKey | str,
        payload: BaseModel | Mapping[str, object] | bytes,
        *,
        message_id: str | None = None,
        correlation_id: str | None = None,
    ) -> None:
        if isinstance(payload, bytes):
            body = payload
        elif isinstance(payload, BaseModel):
            body = payload.model_dump_json().encode("utf-8")
        else:
            body = json.dumps(payload).encode("utf-8")

        message = aio_pika.Message(
            body=body,
            content_type="application/json",
            delivery_mode=aio_pika.DeliveryMode.PERSISTENT,
            message_id=message_id,
            correlation_id=correlation_id,
        )
        await self._connection.exchange.publish(
            message,
            routing_key=str(routing_key),
            mandatory=True,
        )
        self._metrics.messages_published.add(1, {"routing_key": str(routing_key)})
