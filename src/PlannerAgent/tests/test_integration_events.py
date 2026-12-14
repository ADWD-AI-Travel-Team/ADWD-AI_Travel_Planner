import logging
from collections.abc import Mapping
from datetime import UTC, datetime
from functools import partial
from typing import cast
from uuid import UUID

import pytest
from pydantic import BaseModel

from app.agent.SchedulingGraph.graph import CompiledStateGraph
from app.config import Settings
from app.messaging.event_dispatcher import EventDispatcher
from app.messaging.events import (
    EventRoutingKey,
    IntegrationEvent,
    PlacesConfirmedIntegrationEvent,
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)
from app.messaging.integration_event_handlers import (
    PlacesConfirmedIntegrationEventHandler,
    PlanningCompletedIntegrationEventHandler,
    PlanningRequestedIntegrationEventHandler,
)


class FakePublisher:
    def __init__(self) -> None:
        self.messages: list[
            tuple[EventRoutingKey | str, Mapping[str, object], str | None, str | None]
        ] = []

    async def publish(
        self,
        routing_key: EventRoutingKey | str,
        payload: BaseModel | Mapping[str, object] | bytes,
        *,
        message_id: str | None = None,
        correlation_id: str | None = None,
    ) -> None:
        if not isinstance(payload, Mapping):
            raise AssertionError("Expected a mapping event payload.")
        self.messages.append((routing_key, dict(payload), message_id, correlation_id))


@pytest.mark.parametrize(
    ("event_type", "plan_field"),
    [
        (PlanningRequestedIntegrationEvent, "tripId"),
        (PlanningChangedToAwaitingConfirmationIntegrationEvent, "tripId"),
        (PlanningCompletedIntegrationEvent, "planId"),
    ],
)
def test_event_models_validate_dotnet_payloads(
    event_type: type[IntegrationEvent],
    plan_field: str,
) -> None:
    event = event_type.model_validate_json(
        (
            '{"id":"11111111-1111-1111-1111-111111111111",'
            '"creationDate":"2026-12-12T10:00:00Z",'
            f'"{plan_field}":"sample-1"'
            "}"
        ),
    )

    assert event.id == UUID("11111111-1111-1111-1111-111111111111")
    assert event.creation_date == datetime(2026, 12, 12, 10, tzinfo=UTC)
    assert event.payload == {plan_field: "sample-1"}


@pytest.mark.asyncio
async def test_dispatcher_validates_payload_and_calls_registered_handler(
    capsys: pytest.CaptureFixture[str],
) -> None:
    dispatcher = EventDispatcher()
    dispatcher.register(
        EventRoutingKey.PLANNING_COMPLETED.value,
        PlanningCompletedIntegrationEvent,
        PlanningCompletedIntegrationEventHandler,
    )
    payload = (
        b'{"id":"11111111-1111-1111-1111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z","planId":"plan-001"}'
    )

    await dispatcher.dispatch(EventRoutingKey.PLANNING_COMPLETED.value, payload)

    assert capsys.readouterr().out == (
        "Sending email for plan-001\nSending notification for plan-001\n"
    )


@pytest.mark.asyncio
async def test_dispatcher_rejects_unknown_event_name() -> None:
    dispatcher = EventDispatcher()

    with pytest.raises(ValueError, match="Unknown event"):
        await dispatcher.dispatch("UnknownEvent", b"{}")


@pytest.mark.asyncio
async def test_planning_handler_uses_configured_settings_and_command_id(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    settings = Settings(graph1_synthetic_demo=True, _env_file=None)
    observed: list[tuple[Settings, UUID, UUID]] = []

    async def execute(active: Settings, run_id: UUID, command_id: UUID) -> None:
        observed.append((active, run_id, command_id))

    monkeypatch.setattr("app.messaging.integration_event_handlers.execute_command", execute)
    dispatcher = EventDispatcher()
    dispatcher.register(
        EventRoutingKey.PLANNING_REQUESTED.value,
        PlanningRequestedIntegrationEvent,
        partial(PlanningRequestedIntegrationEventHandler, settings),
    )
    await dispatcher.dispatch(
        EventRoutingKey.PLANNING_REQUESTED.value,
        b'{"id":"11111111-1111-4111-8111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z",'
        b'"runId":"22222222-2222-4222-8222-222222222222",'
        b'"correlationId":"33333333-3333-4333-8333-333333333333","schemaVersion":1}',
    )
    assert observed == [
        (
            settings,
            UUID("22222222-2222-4222-8222-222222222222"),
            UUID("11111111-1111-4111-8111-111111111111"),
        )
    ]


@pytest.mark.asyncio
async def test_places_confirmed_handler_invokes_graph_and_logs_run_progress(
    caplog: pytest.LogCaptureFixture,
) -> None:
    caplog.set_level(logging.INFO)

    class FakeGraph:
        def __init__(self) -> None:
            self.inputs: list[dict[str, object]] = []

        async def ainvoke(self, input: dict[str, object]) -> dict[str, object]:
            self.inputs.append(input)
            return {
                "status": "draft_ready",
                "validation_result": {"valid": True, "violations": []},
            }

    graph = FakeGraph()
    publisher = FakePublisher()
    handler = PlacesConfirmedIntegrationEventHandler(
        graph=cast(CompiledStateGraph, graph),
        publisher=publisher,
    )
    dispatcher = EventDispatcher()
    dispatcher.register(
        EventRoutingKey.PLACES_CONFIRMED.value,
        PlacesConfirmedIntegrationEvent,
        lambda: handler,
    )

    await dispatcher.dispatch(
        EventRoutingKey.PLACES_CONFIRMED.value,
        b'{"id":"11111111-1111-1111-1111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z",'
        b'"runId":"22222222-2222-2222-2222-222222222222"}',
    )

    assert graph.inputs == [{"run_id": "22222222-2222-2222-2222-222222222222"}]
    assert "Received places-confirmed event (run_id=22222222-2222-2222-2222-222222222222)" in (
        caplog.text
    )
    assert "Starting Graph 2 (run_id=22222222-2222-2222-2222-222222222222)" in caplog.text
    assert (
        "Graph 2 finished (run_id=22222222-2222-2222-2222-222222222222, status=draft_ready"
    ) in caplog.text
    assert len(publisher.messages) == 1
    routing_key, payload, message_id, correlation_id = publisher.messages[0]
    assert routing_key == EventRoutingKey.PLANNING_COMPLETED
    assert payload["runId"] == "22222222-2222-2222-2222-222222222222"
    assert UUID(str(payload["id"]))
    assert datetime.fromisoformat(str(payload["creationDate"])).tzinfo == UTC
    assert message_id == payload["id"]
    assert correlation_id == "11111111-1111-1111-1111-111111111111"
    completed_event = PlanningCompletedIntegrationEvent.model_validate(payload)
    assert completed_event.payload["runId"] == "22222222-2222-2222-2222-222222222222"


@pytest.mark.asyncio
async def test_places_confirmed_handler_does_not_publish_when_graph_is_not_valid(
    caplog: pytest.LogCaptureFixture,
) -> None:
    class FailedGraph:
        async def ainvoke(self, input: dict[str, object]) -> dict[str, object]:
            return {"status": "failed", "failure": {"code": "INVALID_PLAN"}}

    publisher = FakePublisher()
    handler = PlacesConfirmedIntegrationEventHandler(
        graph=cast(CompiledStateGraph, FailedGraph()),
        publisher=publisher,
    )
    event = PlacesConfirmedIntegrationEvent.model_validate_json(
        b'{"id":"11111111-1111-1111-1111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z",'
        b'"runId":"22222222-2222-2222-2222-222222222222"}',
    )

    await handler.handle(event)

    assert publisher.messages == []
