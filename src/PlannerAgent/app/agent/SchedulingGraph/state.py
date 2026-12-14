from typing import Literal, TypedDict

PlanningToolName = Literal["get_travel_time", "compute_cost"]
PlanningToolChoice = Literal["get_travel_time", "compute_cost", "none"]


class AgentState(TypedDict, total=False):
    """Scheduling graph state. Backend-only fields must not be sent directly to the model."""

    run_id: str
    trip_request: dict[str, object]
    confirmed_context_ref: str
    confirmed_context: dict[str, object]
    traveler_aliases: list[str]
    traveler_interests: list[dict[str, object]]
    member_caps: dict[str, int]
    group_budget: int
    reference_data: dict[str, object]
    model_context: dict[str, object]
    revision_stage: str
    pending_planning_tools: list[PlanningToolName]
    planning_tools_selected: bool
    model_output: str | dict[str, object]
    validated_schedule: dict[str, object]
    schema_valid: bool
    schema_errors: list[str]
    cost_summary: dict[str, object]
    validation_result: dict[str, object]
    repair_feedback: list[dict[str, object]]
    best_draft: dict[str, object]
    tool_calls: int
    repair_rounds: int
    active_execution_ms: int
    status: str
    warning: str | None
    failure: dict[str, object] | None
