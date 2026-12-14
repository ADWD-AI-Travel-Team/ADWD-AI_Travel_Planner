from app.messaging.events import (
    EventRoutingKey,
    IntegrationEvent,
    PlacesConfirmedIntegrationEvent,
    PlanningRequestedIntegrationEvent,
)


def test_integration_event_routing_keys_are_defined() -> None:
    assert {route.value for route in EventRoutingKey} == {
        "PlanningRequestedIntegrationEvent",
        "PlanningChangedToAwaitingConfirmationIntegrationEvent",
        "PlacesConfirmedIntegrationEvent",
        "PlanningCompletedIntegrationEvent",
    }


def test_concrete_event_models_accept_base_fields_and_extra_payload() -> None:
    event_type = PlanningRequestedIntegrationEvent
    event = event_type.model_validate_json(
        b'{"id":"11111111-1111-1111-1111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z",'
        b'"tripId":"trip-1"}',
    )

    assert isinstance(event, IntegrationEvent)
    assert event.creation_date.isoformat() == "2026-12-12T10:00:00+00:00"
    assert event.payload == {"tripId": "trip-1"}


def test_places_confirmed_event_requires_a_run_id() -> None:
    event = PlacesConfirmedIntegrationEvent.model_validate_json(
        b'{"id":"11111111-1111-1111-1111-111111111111",'
        b'"creationDate":"2026-12-12T10:00:00Z",'
        b'"runId":"22222222-2222-2222-2222-222222222222"}',
    )

    assert str(event.run_id) == "22222222-2222-2222-2222-222222222222"
    assert event.payload == {}
