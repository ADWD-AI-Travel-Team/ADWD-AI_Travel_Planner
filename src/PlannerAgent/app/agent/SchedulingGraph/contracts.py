"""Contracts and schemas shared by the planning graph modules."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Protocol

from pydantic import BaseModel, ConfigDict, Field

from .state import AgentState, PlanningToolChoice, PlanningToolName

MAX_TOOL_CALLS = 12
MAX_REPAIR_ROUNDS = 2
MAX_ACTIVE_EXECUTION_MS = 90_000

JsonObject = dict[str, object]
ModelOutput = str | JsonObject


class ContextLoadError(Exception):
    """Raised when trusted run metadata or its confirmed-context object is invalid."""


class ToolExecutionError(Exception):
    """Raised by a tool adapter when the backend rejects or cannot execute a tool."""


class ModelInvocationError(Exception):
    """Raised by the model adapter when generation or revision fails."""


@dataclass(frozen=True)
class RunContext:
    confirmed_context_ref: str
    trip_request: JsonObject
    traveler_aliases: list[str]
    traveler_interests: list[JsonObject]
    member_caps: dict[str, int]
    group_budget: int
    tool_calls: int = 0
    repair_rounds: int = 0
    active_execution_ms: int = 0


class RunContextLoader(Protocol):
    async def load_run_context(self, run_id: str) -> RunContext: ...


class ConfirmedContextStore(Protocol):
    async def load_json(self, trusted_reference: str) -> JsonObject: ...


class PlanningToolClient(Protocol):
    async def call(
        self,
        run_id: str,
        tool_name: str,
        arguments: JsonObject,
    ) -> JsonObject: ...


class ItineraryModel(Protocol):
    async def generate_itinerary(self, model_context: JsonObject) -> ModelOutput: ...

    async def select_planning_tool(
        self,
        model_context: JsonObject,
        available_tools: list[PlanningToolName],
    ) -> PlanningToolChoice: ...

    async def revise_itinerary(self, model_context: JsonObject) -> ModelOutput: ...


@dataclass(frozen=True)
class GraphDependencies:
    run_context_loader: RunContextLoader
    confirmed_context_store: ConfirmedContextStore
    tools: PlanningToolClient
    model: ItineraryModel


class ScheduleItem(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True, populate_by_name=True)

    traveler_alias: str = Field(alias="travelerAlias", min_length=1)
    item_id: str = Field(alias="itemId", min_length=1)
    quantity: int = Field(gt=0)


class ScheduleStop(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True, populate_by_name=True)

    place_id: str = Field(alias="placeId", min_length=1)
    start_time: str = Field(alias="startTime", pattern=r"^\d{2}:\d{2}$")
    end_time: str = Field(alias="endTime", pattern=r"^\d{2}:\d{2}$")
    items: list[ScheduleItem] = Field(min_length=1)


class ScheduleDay(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True, populate_by_name=True)

    date: str = Field(pattern=r"^\d{4}-\d{2}-\d{2}$")
    stops: list[ScheduleStop] = Field(min_length=1, max_length=12)


class ItinerarySchedule(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True, populate_by_name=True)

    days: list[ScheduleDay] = Field(min_length=1, max_length=7)


@dataclass(frozen=True)
class ExternalCallResult:
    value: object | None
    state_update: AgentState
