"""Schedule-generation, tool, and validation nodes."""

from __future__ import annotations

import logging
from collections.abc import Awaitable, Callable

from .contracts import (
    MAX_REPAIR_ROUNDS,
    ContextLoadError,
    GraphDependencies,
    JsonObject,
    PlanningToolName,
    ToolExecutionError,
)
from .runtime import _call_external, _result_object
from .state import AgentState
from .validation import (
    _confirmed_selection,
    _model_safe_places,
    _terminal_update,
    _validate_schedule,
)

Node = Callable[[AgentState], Awaitable[AgentState]]
logger = logging.getLogger(__name__)


def create_itinerary_nodes(dependencies: GraphDependencies) -> dict[str, Node]:
    def prepare_model_context_node(state: AgentState, *, revision: bool) -> JsonObject:
        trip_request = state.get("trip_request")
        selected_candidates, _, pinned_place_ids = _confirmed_selection(state)
        places = _model_safe_places(selected_candidates)
        aliases = state.get("traveler_aliases")
        member_caps = state.get("member_caps")
        group_budget = state.get("group_budget")
        interests = state.get("traveler_interests")
        reference_data = state.get("reference_data")
        if not all(
            isinstance(value, dict if key in {"trip_request", "reference_data"} else list)
            for key, value in (
                ("trip_request", trip_request),
                ("places", places),
                ("interests", interests),
                ("reference_data", reference_data),
            )
        ):
            raise ContextLoadError("Model context is missing validated planning inputs")
        if (
            not isinstance(aliases, list)
            or not aliases
            or not isinstance(member_caps, dict)
            or set(member_caps) != set(aliases)
            or type(group_budget) is not int
        ):
            raise ContextLoadError("Model context is missing validated budget limits")
        traveler_caps = {alias: member_caps[alias] for alias in aliases}
        context: JsonObject = {
            "tripRequest": trip_request,
            "places": places,
            "pinnedPlaceIds": pinned_place_ids,
            "travelerInterests": interests,
            "weather": reference_data.get("weather"),
            "travelerCaps": traveler_caps,
            "lowestGroupCapVnd": min(traveler_caps.values()),
            "groupBudgetVnd": group_budget,
            "hardConstraints": [
                "Budget caps are mandatory. Interests and preferences must never "
                "override an individual cap, the lowest group cap, or the group budget.",
                "Every place ID in pinnedPlaceIds must appear at least once in the itinerary. "
                "Do not omit a pinned place when creating or revising the schedule.",
            ],
        }
        if revision:
            current_itinerary = (
                state.get("validated_schedule")
                if state.get("schema_valid") is True
                else state.get("model_output")
            )
            context.update(
                currentItinerary=current_itinerary,
                travelTimes=reference_data.get("travelTimes"),
                costSummary=state.get("cost_summary"),
                violations=state.get("repair_feedback", []),
            )
        return context

    def validate_model_output(state: AgentState, output: object) -> AgentState:
        if not isinstance(output, (str, dict)):
            errors = ["Model output must be a JSON object or string"]
            _log_schedule_rejection(state, errors)
            return {
                "schema_valid": False,
                "schema_errors": errors,
                "repair_feedback": [
                    {
                        "code": "invalid-schema",
                        "message": errors[0],
                    }
                ],
            }
        try:
            schedule, errors = _validate_schedule(output, state)
        except ContextLoadError as error:
            errors = [str(error)]
            _log_schedule_rejection(state, errors)
            return {
                "schema_valid": False,
                "schema_errors": errors,
                "repair_feedback": [{"code": "invalid-schema", "message": errors[0]}],
            }
        if errors or schedule is None:
            _log_schedule_rejection(state, errors or ["No schedule was returned"])
            return {
                "schema_valid": False,
                "schema_errors": errors,
                "repair_feedback": [
                    {"code": "invalid-schema", "message": message} for message in errors
                ],
            }
        logger.info(
            "Graph 2 itinerary schema accepted (run_id=%s, stage=%s, repair_round=%s, "
            "days=%s, stops=%s).",
            state.get("run_id", "unknown"),
            state.get("revision_stage", "initial"),
            state.get("repair_rounds", 0),
            len(schedule.get("days", [])),
            sum(len(day.get("stops", [])) for day in schedule.get("days", [])),
        )
        return {
            "schema_valid": True,
            "schema_errors": [],
            "repair_feedback": [],
            "validated_schedule": schedule,
        }

    def _log_schedule_rejection(state: AgentState, errors: list[str]) -> None:
        summary = "; ".join(errors[:8])
        if len(errors) > 8:
            summary += f"; and {len(errors) - 8} more"
        logger.warning(
            "Graph 2 itinerary rejected (run_id=%s, stage=%s, repair_round=%s, errors=%s)",
            state.get("run_id", "unknown"),
            state.get("revision_stage", "initial"),
            state.get("repair_rounds", 0),
            summary[:1200],
        )

    def travel_time_arguments(state: AgentState, schedule: JsonObject) -> JsonObject:
        trip_request = state.get("trip_request")
        if not isinstance(trip_request, dict):
            raise ContextLoadError("Trip request is missing for travel-time lookup")
        starting_place = trip_request.get("startingPlaceId")
        from_place_ids: list[str] = []
        to_place_ids: list[str] = []
        for day in schedule.get("days", []):
            stops = day.get("stops", [])
            previous = starting_place
            for stop in stops:
                place_id = stop.get("placeId")
                if isinstance(previous, str) and isinstance(place_id, str):
                    from_place_ids.append(previous)
                    to_place_ids.append(place_id)
                previous = place_id
        if not from_place_ids:
            raise ContextLoadError(
                "The current itinerary has no route pairs for travel-time lookup"
            )
        return {"fromPlaceIds": from_place_ids, "toPlaceIds": to_place_ids}

    async def planning_tools_node(state: AgentState) -> AgentState:
        working_state: AgentState = dict(state)

        def fail(code: str, message: str) -> AgentState:
            return {**working_state, **_terminal_update(working_state, code, message)}

        run_id = working_state.get("run_id")
        if not isinstance(run_id, str):
            return fail("INVALID_RUN_CONTEXT", "A valid run ID is required.")

        schedule = working_state.get("validated_schedule")
        if working_state.get("schema_valid") is not True:
            output = working_state.get("model_output", schedule)
            if output is not None:
                schema_update = validate_model_output(working_state, output)
                working_state.update(schema_update)
                if schema_update.get("schema_valid") is not True:
                    return working_state
                schedule = working_state.get("validated_schedule")

        available_tools: list[PlanningToolName] = ["get_travel_time", "compute_cost"]
        pending_value = working_state.get("pending_planning_tools", [])
        if not isinstance(pending_value, list) or any(
            tool not in available_tools for tool in pending_value
        ):
            return fail("INVALID_TOOL_SELECTION", "Pending tool selection is invalid.")
        pending_tools = list(pending_value)
        if len(set(pending_tools)) != len(pending_tools):
            return fail("INVALID_TOOL_SELECTION", "A planning tool was selected more than once.")
        planning_tools_selected = working_state.get("planning_tools_selected") is True

        if not isinstance(schedule, dict):
            if working_state.get("schema_valid") is False:
                return working_state
            if planning_tools_selected:
                return {**working_state, "revision_stage": "tools_selected"}

            try:
                selection_context = prepare_model_context_node(working_state, revision=False)
            except ContextLoadError as error:
                return fail("INVALID_MODEL_CONTEXT", str(error))
            while available_tools:
                selection = await _call_external(
                    working_state,
                    lambda context=selection_context, choices=list(available_tools): (
                        dependencies.model.select_planning_tool(context, choices)
                    ),
                    operation="model_tool_selection",
                )
                if selection.value is None:
                    if selection.state_update.get("status") in {"failed", "limit_reached"}:
                        return {**working_state, **selection.state_update}
                    return fail("INVALID_TOOL_SELECTION", "Model returned no tool selection.")
                working_state = {**working_state, **selection.state_update}

                choice = selection.value
                if choice == "none":
                    break
                if choice == "get_travel_time" and choice in available_tools:
                    tool_name: PlanningToolName = "get_travel_time"
                elif choice == "compute_cost" and choice in available_tools:
                    tool_name = "compute_cost"
                else:
                    return fail("INVALID_TOOL_SELECTION", "Model selected an unavailable tool.")
                pending_tools.append(tool_name)
                available_tools.remove(tool_name)

            return {
                **working_state,
                "pending_planning_tools": pending_tools,
                "planning_tools_selected": True,
                "revision_stage": "tools_selected",
            }

        if working_state.get("schema_valid") is not True:
            return fail("INVALID_SCHEDULE", "A schema-valid schedule is required.")

        if any(tool not in available_tools for tool in pending_tools):
            return fail("INVALID_TOOL_SELECTION", "Pending tool selection is invalid.")

        available_tools = ["get_travel_time", "compute_cost"]
        pending_tools = list(pending_tools)
        selection_stopped = planning_tools_selected
        while available_tools:
            if pending_tools:
                tool_name = pending_tools.pop(0)
            elif selection_stopped:
                if "compute_cost" not in available_tools:
                    break
                tool_name = "compute_cost"
            else:
                try:
                    selection_context = prepare_model_context_node(working_state, revision=True)
                except ContextLoadError as error:
                    return fail("INVALID_MODEL_CONTEXT", str(error))
                selection = await _call_external(
                    working_state,
                    lambda context=selection_context, choices=list(available_tools): (
                        dependencies.model.select_planning_tool(context, choices)
                    ),
                    operation="model_tool_selection",
                )
                if selection.value is None:
                    if selection.state_update.get("status") in {"failed", "limit_reached"}:
                        return {**working_state, **selection.state_update}
                    return fail("INVALID_TOOL_SELECTION", "Model returned no tool selection.")
                working_state = {**working_state, **selection.state_update}

                choice = selection.value
                if choice == "none":
                    selection_stopped = True
                    if "compute_cost" not in available_tools:
                        break
                    tool_name = "compute_cost"
                elif choice == "get_travel_time" and choice in available_tools:
                    tool_name = "get_travel_time"
                elif choice == "compute_cost" and choice in available_tools:
                    tool_name = "compute_cost"
                else:
                    return fail("INVALID_TOOL_SELECTION", "Model selected an unavailable tool.")

            if tool_name not in available_tools:
                return fail("INVALID_TOOL_SELECTION", "Model selected an unavailable tool.")

            if tool_name == "get_travel_time":
                try:
                    arguments = travel_time_arguments(working_state, schedule)
                except ContextLoadError as error:
                    return fail("INVALID_SCHEDULE", str(error))
            else:
                arguments = schedule

            tool_result = await _call_external(
                working_state,
                lambda call_run_id=run_id, name=tool_name, args=arguments: dependencies.tools.call(
                    call_run_id, name, args
                ),
                operation=tool_name,
                counts_as_tool=True,
            )
            if tool_result.value is None:
                if tool_result.state_update.get("status") in {"failed", "limit_reached"}:
                    return {**working_state, **tool_result.state_update}
                return fail("INVALID_TOOL_RESULT", f"{tool_name} returned no result.")
            working_state = {**working_state, **tool_result.state_update}

            try:
                result_object = _result_object(tool_result.value, tool_name)
            except ToolExecutionError as error:
                code = (
                    "INVALID_TRAVEL_TIME_RESULT"
                    if tool_name == "get_travel_time"
                    else "INVALID_COST_RESULT"
                )
                return fail(code, str(error))

            if tool_name == "get_travel_time":
                durations = result_object.get("durations")
                expected_count = len(arguments["fromPlaceIds"])
                if not isinstance(durations, list) or len(durations) != expected_count:
                    return fail(
                        "INVALID_TRAVEL_TIME_RESULT",
                        "Travel-time result does not match the requested route pairs.",
                    )
                reference_data = dict(working_state.get("reference_data", {}))
                reference_data["travelTimes"] = result_object
                working_state["reference_data"] = reference_data
            else:
                if type(result_object.get("groupTotalVnd")) is not int or not isinstance(
                    result_object.get("members"), list
                ):
                    return fail("INVALID_COST_RESULT", "Cost result is incomplete.")
                working_state["cost_summary"] = result_object

            available_tools.remove(tool_name)

        return {
            **working_state,
            "pending_planning_tools": [],
            "planning_tools_selected": False,
            "revision_stage": "tools_ready",
        }

    async def repair_itinerary_node(state: AgentState) -> AgentState:
        repair_rounds = state.get("repair_rounds", 0)
        if state.get("model_output") is None and not isinstance(
            state.get("validated_schedule"), dict
        ):
            try:
                model_context = prepare_model_context_node(state, revision=False)
            except ContextLoadError as error:
                return _terminal_update(state, "INVALID_MODEL_CONTEXT", str(error))
            result = await _call_external(
                state,
                lambda: dependencies.model.generate_itinerary(model_context),
                operation="model",
            )
            if result.value is None:
                return result.state_update
            if not isinstance(result.value, (str, dict)):
                return {
                    **result.state_update,
                    **_terminal_update(
                        state,
                        "INVALID_MODEL_OUTPUT",
                        "Model returned an unsupported initial itinerary.",
                    ),
                }
            generated_state: AgentState = {
                **state,
                **result.state_update,
                "model_context": model_context,
                "model_output": result.value,
                "revision_stage": "initial",
                "validation_result": {},
            }
            return {
                **generated_state,
                **validate_model_output(generated_state, result.value),
            }

        if repair_rounds >= MAX_REPAIR_ROUNDS:
            return _terminal_update(state, "REPAIR_LIMIT", "The run reached two repair rounds.")
        logger.info(
            "Graph 2 itinerary repair started (run_id=%s, repair_round=%s, stage=%s, "
            "schema_valid=%s).",
            state.get("run_id", "unknown"),
            repair_rounds + 1,
            state.get("revision_stage", "initial"),
            state.get("schema_valid"),
        )
        try:
            model_context = prepare_model_context_node(state, revision=True)
        except ContextLoadError as error:
            return _terminal_update(state, "INVALID_MODEL_CONTEXT", str(error))
        next_round = repair_rounds + 1
        result = await _call_external(
            {
                **state,
                "repair_rounds": next_round,
            },
            lambda: dependencies.model.revise_itinerary(model_context),
            operation="model",
        )
        if result.value is None:
            return result.state_update
        if not isinstance(result.value, (str, dict)):
            return {
                **result.state_update,
                **_terminal_update(
                    state, "INVALID_MODEL_OUTPUT", "Model returned an unsupported revision."
                ),
            }
        revision_stage = (
            "tool_revision" if state.get("revision_stage") == "tools_ready" else "schema_repair"
        )
        revised_state: AgentState = {
            **result.state_update,
            "repair_rounds": next_round,
            "model_context": model_context,
            "model_output": result.value,
            "revision_stage": revision_stage,
            "validation_result": {},
        }
        return {
            **revised_state,
            **validate_model_output({**state, **revised_state}, result.value),
        }

    async def validate_plan_node(state: AgentState) -> AgentState:
        schedule = state.get("validated_schedule")
        if not isinstance(schedule, dict):
            return _terminal_update(
                state, "INVALID_SCHEDULE", "No schema-valid schedule is available."
            )
        result = await _call_external(
            state,
            lambda: dependencies.tools.call(
                state["run_id"],
                "validate_plan",
                schedule,
            ),
            operation="validate_plan",
            counts_as_tool=True,
        )
        if result.value is None:
            return result.state_update
        try:
            validation = _result_object(result.value, "validate_plan")
        except ToolExecutionError as error:
            return _terminal_update(state, "INVALID_VALIDATION_RESULT", str(error))
        if type(validation.get("valid")) is not bool or not isinstance(
            validation.get("violations"), list
        ):
            return _terminal_update(
                state,
                "INVALID_VALIDATION_RESULT",
                "Plan validator returned an incomplete result.",
            )
        logger.info(
            "Graph 2 plan validation completed (run_id=%s, valid=%s, violations=%s).",
            state.get("run_id", "unknown"),
            validation["valid"],
            len(validation["violations"]),
        )
        return {**result.state_update, "validation_result": validation}

    async def update_best_draft_node(state: AgentState) -> AgentState:
        schedule = state.get("validated_schedule")
        cost_summary = state.get("cost_summary")
        validation = state.get("validation_result")
        cost_update: AgentState = {}
        if not all(isinstance(value, dict) for value in (schedule, cost_summary, validation)):
            return _terminal_update(state, "INCOMPLETE_PLAN_RESULT", "Plan result is incomplete.")
        if validation.get("valid") is True and state.get("revision_stage") == "tool_revision":
            result = await _call_external(
                state,
                lambda: dependencies.tools.call(
                    state["run_id"],
                    "compute_cost",
                    schedule,
                ),
                operation="compute_cost",
                counts_as_tool=True,
            )
            if result.value is None:
                return result.state_update
            try:
                cost_summary = _result_object(result.value, "compute_cost")
            except ToolExecutionError as error:
                return {
                    **result.state_update,
                    **_terminal_update(state, "INVALID_COST_RESULT", str(error)),
                }
            if type(cost_summary.get("groupTotalVnd")) is not int or not isinstance(
                cost_summary.get("members"), list
            ):
                return {
                    **result.state_update,
                    **_terminal_update(
                        state,
                        "INVALID_COST_RESULT",
                        "Cost result is incomplete.",
                    ),
                }
            state = {**state, **result.state_update, "cost_summary": cost_summary}
            cost_update = {
                "tool_calls": state.get("tool_calls", 0),
                "repair_rounds": state.get("repair_rounds", 0),
                "active_execution_ms": state.get("active_execution_ms", 0),
            }

        candidate = {
            "draft": schedule,
            "costSummary": cost_summary,
            "validationResult": validation,
        }
        existing = state.get("best_draft")
        new_violations = validation.get("violations", [])
        old_violations = (
            existing.get("validationResult", {}).get("violations", [])
            if isinstance(existing, dict) and isinstance(existing.get("validationResult"), dict)
            else []
        )
        best = (
            candidate
            if not isinstance(existing, dict) or len(new_violations) < len(old_violations)
            else existing
        )
        if validation.get("valid") is True:
            return {
                **cost_update,
                "best_draft": candidate,
                "status": "draft_ready",
                "warning": None,
            }
        violations = [
            item
            for item in new_violations
            if isinstance(item, dict)
            and isinstance(item.get("code"), str)
            and isinstance(item.get("message"), str)
        ]
        return {
            "best_draft": best,
            "repair_feedback": violations,
        }

    return {
        "planning_tools": planning_tools_node,
        "repair_itinerary": repair_itinerary_node,
        "validate_plan": validate_plan_node,
        "update_best_draft": update_best_draft_node,
    }
