from __future__ import annotations

from datetime import datetime
from enum import StrEnum
from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field


class EventRoutingKey(StrEnum):
    PLANNING_REQUESTED = "PlanningRequestedIntegrationEvent"
    PLANNING_CHANGED_TO_AWAITING_CONFIRMATION = (
        "PlanningChangedToAwaitingConfirmationIntegrationEvent"
    )
    PLACES_CONFIRMED = "PlacesConfirmedIntegrationEvent"
    PLANNING_COMPLETED = "PlanningCompletedIntegrationEvent"


class IntegrationEvent(BaseModel):
    model_config = ConfigDict(extra="allow", populate_by_name=True)

    id: UUID
    creation_date: datetime = Field(alias="creationDate")

    @property
    def payload(self) -> dict[str, object]:
        return dict(self.model_extra or {})


class PlanningRequestedIntegrationEvent(IntegrationEvent):
    pass


class PlanningChangedToAwaitingConfirmationIntegrationEvent(IntegrationEvent):
    pass


class PlacesConfirmedIntegrationEvent(IntegrationEvent):
    run_id: UUID = Field(alias="runId")


class PlanningCompletedIntegrationEvent(IntegrationEvent):
    pass
