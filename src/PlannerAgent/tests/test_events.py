from app.messaging.events import (
    EventRoutingKey,
    PlanningCompletedEvent,
    PlanningFailedEvent,
    PlanningRequestedEvent,
)


def test_placeholder_routing_keys_are_defined() -> None:
    assert {route.value for route in EventRoutingKey} == {
        "planning.requested",
        "planning.completed",
        "planning.failed",
    }


def test_placeholder_event_schemas_allow_contract_to_be_defined_later() -> None:
    placeholder_types = (
        PlanningRequestedEvent,
        PlanningCompletedEvent,
        PlanningFailedEvent,
    )

    for event_type in placeholder_types:
        event = event_type(future_contract_field="placeholder")
        assert event.model_dump() == {"future_contract_field": "placeholder"}
