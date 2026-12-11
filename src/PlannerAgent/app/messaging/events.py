from enum import StrEnum

from pydantic import BaseModel, ConfigDict


class EventRoutingKey(StrEnum):
    PLANNING_REQUESTED = "planning.requested"
    PLANNING_COMPLETED = "planning.completed"
    PLANNING_FAILED = "planning.failed"


class PlaceholderEvent(BaseModel):
    """Open placeholder only; this is not a Core System event contract."""

    model_config = ConfigDict(extra="allow")


class PlanningRequestedEvent(PlaceholderEvent):
    """Placeholder schema; define fields after reviewing the Core event contract."""


class PlanningCompletedEvent(PlaceholderEvent):
    """Placeholder schema; define fields after reviewing the Core event contract."""


class PlanningFailedEvent(PlaceholderEvent):
    """Placeholder schema; define fields after reviewing the Core event contract."""
