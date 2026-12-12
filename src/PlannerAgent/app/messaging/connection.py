from typing import Any

import aio_pika
from aio_pika.abc import (
    AbstractExchange,
    AbstractQueue,
    AbstractRobustChannel,
    AbstractRobustConnection,
)

from app.config import Settings
from app.messaging.events import EventRoutingKey


class RabbitMQConnection:
    def __init__(self, settings: Settings) -> None:
        self._settings = settings
        self._connection: AbstractRobustConnection | None = None
        self._channel: AbstractRobustChannel | None = None
        self._exchange: AbstractExchange | None = None
        self._queue: AbstractQueue | None = None
        self._dead_letter_queue: AbstractQueue | None = None

    @property
    def is_connected(self) -> bool:
        return (
            self._connection is not None
            and not self._connection.is_closed
            and self._channel is not None
            and not self._channel.is_closed
        )

    @property
    def channel(self) -> AbstractRobustChannel:
        if self._channel is None or self._channel.is_closed:
            raise RuntimeError("RabbitMQ channel is not connected.")
        return self._channel

    @property
    def exchange(self) -> AbstractExchange:
        if self._exchange is None:
            raise RuntimeError("RabbitMQ exchange has not been declared.")
        return self._exchange

    @property
    def queue(self) -> AbstractQueue:
        if self._queue is None:
            raise RuntimeError("RabbitMQ work queue has not been declared.")
        return self._queue

    async def connect(self) -> None:
        if self.is_connected:
            return

        self._connection = await aio_pika.connect_robust(
            self._settings.rabbitmq_url.get_secret_value(),
        )
        self._channel = await self._connection.channel(publisher_confirms=True)
        await self._channel.set_qos(
            prefetch_count=self._settings.rabbitmq_prefetch_count,
        )

        self._exchange = await self._channel.declare_exchange(
            name=self._settings.rabbitmq_exchange,
            type=aio_pika.ExchangeType.DIRECT,
            durable=True,
        )
        self._dead_letter_queue = await self._channel.declare_queue(
            name=self._settings.rabbitmq_dead_letter_queue,
            durable=True,
        )
        await self._dead_letter_queue.bind(
            self._exchange,
            routing_key=self._settings.rabbitmq_dead_letter_routing_key,
        )

        self._queue = await self._channel.declare_queue(
            name=self._settings.rabbitmq_queue,
            durable=True,
            arguments={
                "x-dead-letter-exchange": self._settings.rabbitmq_exchange,
                "x-dead-letter-routing-key": self._settings.rabbitmq_dead_letter_routing_key,
            },
        )
        for routing_key in EventRoutingKey:
            await self._queue.bind(self._exchange, routing_key=routing_key.value)

    async def declare_queue(
        self,
        name: str,
        routing_key: str,
        *,
        durable: bool = True,
        exclusive: bool = False,
        auto_delete: bool = False,
        arguments: dict[str, Any] | None = None,
    ) -> AbstractQueue:
        queue = await self.channel.declare_queue(
            name=name,
            durable=durable,
            exclusive=exclusive,
            auto_delete=auto_delete,
            arguments=arguments,
        )
        await queue.bind(self.exchange, routing_key=routing_key)
        return queue

    async def close(self) -> None:
        if self._channel is not None and not self._channel.is_closed:
            await self._channel.close()
        if self._connection is not None and not self._connection.is_closed:
            await self._connection.close()

        self._channel = None
        self._connection = None
        self._exchange = None
        self._queue = None
        self._dead_letter_queue = None
