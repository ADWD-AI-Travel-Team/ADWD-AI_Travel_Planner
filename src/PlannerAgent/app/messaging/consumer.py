import asyncio
import logging
from collections.abc import Awaitable, Callable

import aio_pika
from aio_pika.abc import AbstractIncomingMessage, AbstractQueue

from app.config import Settings
from app.messaging.connection import RabbitMQConnection
from app.observability.metrics import MessagingMetrics

MessageHandler = Callable[[AbstractIncomingMessage], Awaitable[None]]
RETRY_COUNT_HEADER = "x-retry-count"


class RabbitMQConsumer:
    def __init__(
        self,
        connection: RabbitMQConnection,
        settings: Settings,
        metrics: MessagingMetrics,
        *,
        queue: AbstractQueue | None = None,
    ) -> None:
        self._connection = connection
        self._settings = settings
        self._metrics = metrics
        self._queue = queue
        self._logger = logging.getLogger(__name__)

    async def consume(self, handler: MessageHandler) -> None:
        queue = self._queue or self._connection.queue
        async with queue.iterator() as iterator:
            async for message in iterator:
                await self._process_message(message, handler)

    async def consume_once(
        self,
        handler: MessageHandler,
        *,
        timeout: float = 5.0,
    ) -> None:
        queue = self._queue or self._connection.queue
        message = await queue.get(timeout=timeout, fail=True, no_ack=False)
        await self._process_message(message, handler)

    async def _process_message(
        self,
        message: AbstractIncomingMessage,
        handler: MessageHandler,
    ) -> None:
        try:
            await handler(message)
        except asyncio.CancelledError:
            raise
        except Exception as error:
            retry_count = int((message.headers or {}).get(RETRY_COUNT_HEADER, 0))
            if retry_count < self._settings.rabbitmq_max_retries:
                await self._retry_message(message, retry_count)
                self._metrics.messages_retried.add(1)
                self._logger.warning(
                    "Retried RabbitMQ message %s (event_type=%s, retry=%s/%s) after "
                    "handler failure: %s",
                    message.message_id,
                    message.type or "unknown",
                    retry_count + 1,
                    self._settings.rabbitmq_max_retries,
                    error,
                )
                return

            await message.reject(requeue=False)
            self._metrics.messages_dead_lettered.add(1)
            self._logger.error(
                "Dead-lettered RabbitMQ message %s (event_type=%s, retries=%s) after "
                "handler failure: %s",
                message.message_id,
                message.type or "unknown",
                retry_count,
                error,
            )
            return

        await message.ack()
        self._metrics.messages_consumed.add(1)

    async def _retry_message(
        self,
        message: AbstractIncomingMessage,
        retry_count: int,
    ) -> None:
        delay = min(
            self._settings.rabbitmq_retry_base_delay_seconds * (2**retry_count),
            self._settings.rabbitmq_retry_max_delay_seconds,
        )
        await asyncio.sleep(delay)

        headers = dict(message.headers or {})
        headers[RETRY_COUNT_HEADER] = retry_count + 1
        retry = aio_pika.Message(
            body=message.body,
            headers=headers,
            content_type=message.content_type,
            delivery_mode=aio_pika.DeliveryMode.PERSISTENT,
            message_id=message.message_id,
            correlation_id=message.correlation_id,
            type=message.type,
        )
        await self._connection.exchange.publish(
            retry,
            routing_key=message.routing_key,
            mandatory=True,
        )
        await message.ack()
