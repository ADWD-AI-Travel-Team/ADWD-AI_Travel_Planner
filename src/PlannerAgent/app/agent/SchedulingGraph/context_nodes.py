"""Run context, confirmed context, and weather nodes."""

from __future__ import annotations

import logging
from collections.abc import Awaitable, Callable

from .contracts import (
    MAX_ACTIVE_EXECUTION_MS,
    MAX_REPAIR_ROUNDS,
    MAX_TOOL_CALLS,
    ContextLoadError,
    GraphDependencies,
    ToolExecutionError,
)
from .runtime import _call_external, _result_object
from .state import AgentState
from .validation import (
    _menu_items_by_place,
    _model_safe_places,
    _plain_dict,
    _requested_dates,
    _terminal_update,
    _validate_confirmed_context,
    _validate_run_context,
)

Node = Callable[[AgentState], Awaitable[AgentState]]
logger = logging.getLogger(__name__)


def create_context_nodes(dependencies: GraphDependencies) -> dict[str, Node]:
    async def load_run_context_node(state: AgentState) -> AgentState:
        run_id = state.get("run_id")
        if not isinstance(run_id, str) or not run_id:
            return _terminal_update(state, "INVALID_RUN", "A run ID is required.")

        result = await _call_external(
            state,
            lambda: dependencies.run_context_loader.load_run_context(run_id),
            operation="context_load",
        )
        if result.value is None:
            return result.state_update
        try:
            run_context = _validate_run_context(result.value)
        except ContextLoadError as error:
            logger.error(
                "Graph 2 run context validation failed (run_id=%s, detail=%s).",
                run_id,
                " ".join(str(error).split())[:400],
            )
            return _terminal_update(state, "INVALID_RUN_CONTEXT", str(error))

        if run_context.repair_rounds > MAX_REPAIR_ROUNDS:
            return _terminal_update(
                state,
                "REPAIR_LIMIT",
                "The run has already used its repair-round allowance.",
            )
        if run_context.tool_calls > MAX_TOOL_CALLS:
            return _terminal_update(
                state,
                "TOOL_CALL_LIMIT",
                "The run has already used its tool-call allowance.",
            )
        if run_context.active_execution_ms >= MAX_ACTIVE_EXECUTION_MS:
            return _terminal_update(
                state,
                "TIME_LIMIT",
                "The run has already used its active-time allowance.",
            )
        logger.info(
            "Graph 2 run context loaded (run_id=%s, travelers=%s, dates=%s, "
            "tool_calls=%s, repair_rounds=%s).",
            run_id,
            len(run_context.traveler_aliases),
            len(run_context.trip_request.get("dates", []))
            if isinstance(run_context.trip_request.get("dates"), list)
            else "range",
            run_context.tool_calls,
            run_context.repair_rounds,
        )
        return {
            **result.state_update,
            "confirmed_context_ref": run_context.confirmed_context_ref,
            "trip_request": run_context.trip_request,
            "traveler_aliases": run_context.traveler_aliases,
            "traveler_interests": run_context.traveler_interests,
            "member_caps": run_context.member_caps,
            "group_budget": run_context.group_budget,
            "tool_calls": run_context.tool_calls,
            "repair_rounds": run_context.repair_rounds,
            "active_execution_ms": (
                run_context.active_execution_ms + result.state_update.get("active_execution_ms", 0)
            ),
        }

    async def load_confirmed_context_node(state: AgentState) -> AgentState:
        reference = state.get("confirmed_context_ref")
        run_id = state.get("run_id")
        if not isinstance(reference, str) or not isinstance(run_id, str):
            return _terminal_update(
                state, "INVALID_RUN_CONTEXT", "Trusted context reference is missing."
            )
        result = await _call_external(
            state,
            lambda: dependencies.confirmed_context_store.load_json(reference),
            operation="context_load",
        )
        if result.value is None:
            return result.state_update
        try:
            context = _plain_dict(result.value, "Confirmed context")
            candidates, selected_ids, pinned_ids = _validate_confirmed_context(context, run_id)
            items_by_place = _menu_items_by_place(candidates)
            aliases = state.get("traveler_aliases", [])
            interests = state.get("traveler_interests", [])
            if not any(items_by_place.values()):
                raise ContextLoadError("Confirmed selection has no validated menu items")
            if not isinstance(aliases, list) or not aliases:
                raise ContextLoadError("Run context has no traveler aliases")
            if not isinstance(interests, list):
                raise ContextLoadError("Run context has invalid traveler interests")
            if any(
                not isinstance(item, dict) or item.get("travelerAlias") not in aliases
                for item in interests
            ):
                raise ContextLoadError("Traveler interests must use run-scoped aliases")
            _model_safe_places(candidates)
        except ContextLoadError as error:
            logger.error(
                "Graph 2 confirmed places validation failed (run_id=%s, detail=%s).",
                run_id,
                " ".join(str(error).split())[:400],
            )
            return _terminal_update(state, "INVALID_CONFIRMED_CONTEXT", str(error))

        logger.info(
            "Graph 2 confirmed places loaded (run_id=%s, selected_places=%s, pinned_places=%s).",
            run_id,
            len(selected_ids),
            len(pinned_ids),
        )
        return {
            **result.state_update,
            "confirmed_context": context,
            "reference_data": {},
            "repair_feedback": [],
            "status": "",
        }

    async def get_weather_node(state: AgentState) -> AgentState:
        trip_request = state.get("trip_request", {})
        try:
            dates = _requested_dates(trip_request)
        except ContextLoadError as error:
            return _terminal_update(state, "INVALID_TRIP_DATES", str(error))
        result = await _call_external(
            state,
            lambda: dependencies.tools.call(
                state["run_id"],
                "get_weather",
                {"startDate": dates[0], "endDate": dates[-1]},
            ),
            operation="get_weather",
            counts_as_tool=True,
        )
        if result.value is None:
            return result.state_update
        try:
            weather = _result_object(result.value, "get_weather")
        except ToolExecutionError as error:
            return _terminal_update(state, "INVALID_WEATHER_RESULT", str(error))
        if not isinstance(weather.get("days"), list) or not isinstance(
            weather.get("publicHolidays"), list
        ):
            return _terminal_update(
                state, "INVALID_WEATHER_RESULT", "Weather result is incomplete."
            )
        logger.info(
            "Graph 2 weather data loaded (run_id=%s, days=%s, holidays=%s).",
            state.get("run_id", "unknown"),
            len(weather["days"]),
            len(weather["publicHolidays"]),
        )
        reference_data = dict(state.get("reference_data", {}))
        reference_data["weather"] = weather
        return {**result.state_update, "reference_data": reference_data}

    return {
        "load_run_context": load_run_context_node,
        "load_confirmed_context": load_confirmed_context_node,
        "get_weather": get_weather_node,
    }
