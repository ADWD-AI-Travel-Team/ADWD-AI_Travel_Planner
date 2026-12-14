"""Graph 2 planning workflow assembly."""

from __future__ import annotations

from langgraph.graph import END, START, StateGraph
from langgraph.graph.state import CompiledStateGraph

from .context_nodes import create_context_nodes
from .contracts import (
    MAX_REPAIR_ROUNDS,
    GraphDependencies,
    RunContext,
)
from .itinerary_nodes import create_itinerary_nodes
from .runtime import _is_terminal, _time_node
from .state import AgentState
from .validation import _terminal_update

__all__ = ["GraphDependencies", "RunContext", "build_graph", "build_planning_graph"]


def build_planning_graph(dependencies: GraphDependencies) -> CompiledStateGraph:
    """Build Graph 2 with explicit cloud, tool, and model adapters."""
    graph = StateGraph(AgentState)
    nodes = {**create_context_nodes(dependencies), **create_itinerary_nodes(dependencies)}

    def route_after_context(state: AgentState) -> str:
        return "end" if _is_terminal(state) else "confirmed_context"

    def route_after_confirmed_context(state: AgentState) -> str:
        return "end" if _is_terminal(state) else "weather"

    def route_after_weather(state: AgentState) -> str:
        return "end" if _is_terminal(state) else "planning_tools"

    def route_after_schema_failure(state: AgentState) -> str:
        if state.get("best_draft"):
            return "limit_result"
        return "failed_result"

    def route_after_planning_tools(state: AgentState) -> str:
        if _is_terminal(state):
            return "end"
        if state.get("schema_valid") is not True:
            if state.get("pending_planning_tools") and state.get("model_output") is None:
                return "repair"
            if state.get("repair_rounds", 0) < MAX_REPAIR_ROUNDS:
                return "repair"
            return "schema_failure"
        validation = state.get("validation_result")
        if isinstance(validation, dict) and validation.get("valid") is False:
            if state.get("repair_rounds", 0) < MAX_REPAIR_ROUNDS:
                return "repair"
            return "limit_result"
        return "validate"

    def route_after_repair(state: AgentState) -> str:
        if _is_terminal(state):
            return "end"
        if state.get("schema_valid") is not True:
            if state.get("repair_rounds", 0) < MAX_REPAIR_ROUNDS:
                return "repair"
            return "schema_failure"
        if state.get("revision_stage") in {"initial", "schema_repair"}:
            return "planning_tools"
        return "validate"

    def route_after_validation(state: AgentState) -> str:
        return "end" if _is_terminal(state) else "best"

    def route_after_best(state: AgentState) -> str:
        if _is_terminal(state):
            return "end"
        if state.get("repair_rounds", 0) < MAX_REPAIR_ROUNDS:
            return "planning_tools"
        return "limit_result"

    def finish_schema_failure(state: AgentState) -> AgentState:
        return _terminal_update(
            state,
            "REPAIR_LIMIT",
            "The model did not produce a schema-valid itinerary within the repair limit.",
        )

    def finish_repair_limit(state: AgentState) -> AgentState:
        return {
            "status": "limit_reached",
            "warning": "REPAIR_LIMIT",
            "failure": {
                "code": "REPAIR_LIMIT",
                "message": "The itinerary is still invalid after two repair rounds.",
            },
        }

    def finish_failed(_state: AgentState) -> AgentState:
        if not _state.get("failure"):
            return {
                "status": "failed",
                "failure": {
                    "code": "NO_USABLE_DRAFT",
                    "message": "No usable itinerary was produced.",
                },
            }
        return {"status": "failed"}

    graph.add_node("load_run_context", _time_node(nodes["load_run_context"]))
    graph.add_node("load_confirmed_context", _time_node(nodes["load_confirmed_context"]))
    graph.add_node("get_weather", _time_node(nodes["get_weather"]))
    graph.add_node("planning_tools", _time_node(nodes["planning_tools"]))
    graph.add_node("repair_itinerary", _time_node(nodes["repair_itinerary"]))
    graph.add_node("validate_plan", _time_node(nodes["validate_plan"]))
    graph.add_node("update_best_draft", _time_node(nodes["update_best_draft"]))
    graph.add_node("schema_failure", finish_schema_failure)
    graph.add_node("limit_result", finish_repair_limit)
    graph.add_node("failed_result", finish_failed)

    graph.add_edge(START, "load_run_context")
    graph.add_conditional_edges(
        "load_run_context",
        route_after_context,
        {"confirmed_context": "load_confirmed_context", "end": END},
    )
    graph.add_conditional_edges(
        "load_confirmed_context",
        route_after_confirmed_context,
        {"weather": "get_weather", "end": END},
    )
    graph.add_conditional_edges(
        "get_weather",
        route_after_weather,
        {"planning_tools": "planning_tools", "end": END},
    )
    graph.add_conditional_edges(
        "schema_failure",
        route_after_schema_failure,
        {"limit_result": "limit_result", "failed_result": "failed_result"},
    )
    graph.add_conditional_edges(
        "planning_tools",
        route_after_planning_tools,
        {
            "validate": "validate_plan",
            "repair": "repair_itinerary",
            "schema_failure": "schema_failure",
            "limit_result": "limit_result",
            "end": END,
        },
    )
    graph.add_conditional_edges(
        "repair_itinerary",
        route_after_repair,
        {
            "planning_tools": "planning_tools",
            "validate": "validate_plan",
            "repair": "repair_itinerary",
            "schema_failure": "schema_failure",
            "end": END,
        },
    )
    graph.add_conditional_edges(
        "validate_plan",
        route_after_validation,
        {"best": "update_best_draft", "end": END},
    )
    graph.add_conditional_edges(
        "update_best_draft",
        route_after_best,
        {"planning_tools": "planning_tools", "limit_result": "limit_result", "end": END},
    )
    graph.add_edge("limit_result", END)
    graph.add_edge("failed_result", END)
    return graph.compile()


def build_graph(dependencies: GraphDependencies) -> CompiledStateGraph:
    """Compatibility entry point for callers that build the itinerary graph."""
    return build_planning_graph(dependencies)
