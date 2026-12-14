from datetime import UTC, datetime
from functools import partial
from uuid import UUID

import pytest

from app.config import Settings
from app.messaging.event_dispatcher import EventDispatcher
from app.messaging.events import (
    EventRoutingKey,
    IntegrationEvent,
    PlanningChangedToAwaitingConfirmationIntegrationEvent,
    PlanningCompletedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)
from app.messaging.integration_event_handlers import (
    PlanningCompletedIntegrationEventHandler,
    PlanningRequestedIntegrationEventHandler,
)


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
