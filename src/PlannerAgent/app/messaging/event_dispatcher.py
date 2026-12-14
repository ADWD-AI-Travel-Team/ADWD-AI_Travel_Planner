from __future__ import annotations

from collections.abc import Callable
from typing import Any, Protocol, TypeVar, cast

from pydantic import BaseModel

EventT = TypeVar("EventT", bound=BaseModel)


class EventHandler(Protocol[EventT]):
    async def handle(self, event: EventT) -> None: ...


class EventDispatcher:
    def __init__(self) -> None:
        self._handlers: dict[
            str,
            tuple[type[BaseModel], Callable[[], EventHandler[Any]]],
        ] = {}

    def register(
        self,
        event_name: str,
        event_type: type[EventT],
        handler_factory: Callable[[], EventHandler[EventT]],
    ) -> None:
        self._handlers[event_name] = (
            event_type,
            cast(Callable[[], EventHandler[Any]], handler_factory),
        )

    async def dispatch(self, event_name: str, payload: str | bytes | bytearray) -> None:
        registration = self._handlers.get(event_name)
        if registration is None:
            raise ValueError(f"Unknown event: {event_name}")

        event_type, handler_factory = registration
        event = event_type.model_validate_json(payload)
        handler = handler_factory()
        await handler.handle(event)
