from app.messaging.events import (
    EventRoutingKey,
    IntegrationEvent,
    PlanningRequestedIntegrationEvent,
)


def test_integration_event_routing_keys_are_defined() -> None:
    assert {route.value for route in EventRoutingKey} == {
        "PlanningRequestedIntegrationEvent",
        "PlanningChangedToAwaitingConfirmationIntegrationEvent",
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
