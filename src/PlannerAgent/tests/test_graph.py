from __future__ import annotations

from typing import cast

import pytest

from app.agent.SchedulingGraph.contracts import PlanningToolChoice, PlanningToolName
from app.agent.SchedulingGraph.graph import (
    GraphDependencies,
    RunContext,
    build_planning_graph,
)

RUN_ID = "run-001"
TRIP_REQUEST: dict[str, object] = {
    "dates": ["2026-12-20"],
    "startingPlaceId": "start",
}


def _schedule(first_start: str = "09:00") -> dict[str, object]:
    return {
        "days": [
            {
                "date": "2026-12-20",
                "stops": [
                    {
                        "placeId": "place-1",
                        "startTime": first_start,
                        "endTime": "10:00",
                        "items": [
                            {
                                "travelerAlias": "traveler-1",
                                "itemId": "item-1",
                                "quantity": 1,
                            },
                        ],
                    },
                    {
                        "placeId": "place-2",
                        "startTime": "10:30",
                        "endTime": "11:30",
                        "items": [
                            {
                                "travelerAlias": "traveler-1",
                                "itemId": "item-2",
                                "quantity": 1,
                            },
                        ],
                    },
                ],
            },
        ],
    }


class FakeRunContextLoader:
    def __init__(self, *, tool_calls: int = 0, repair_rounds: int = 0) -> None:
        self.tool_calls = tool_calls
        self.repair_rounds = repair_rounds

    async def load_run_context(self, run_id: str) -> RunContext:
        assert run_id == RUN_ID
        return RunContext(
            confirmed_context_ref="private://run-001/confirmed.json",
            trip_request=TRIP_REQUEST,
            traveler_aliases=["traveler-1"],
            traveler_interests=[
                {"travelerAlias": "traveler-1", "interests": ["history"]},
            ],
            member_caps={"traveler-1": 100_000},
            group_budget=100_000,
            tool_calls=self.tool_calls,
            repair_rounds=self.repair_rounds,
        )


class FakeConfirmedContextStore:
    async def load_json(self, trusted_reference: str) -> dict[str, object]:
        assert trusted_reference == "private://run-001/confirmed.json"
        return {
            "runId": RUN_ID,
            "status": "candidates_confirmed",
            "candidates": [
                {
                    "placeId": "place-1",
                    "name": "History Museum",
                    "category": "museum",
                    "items": [{"itemId": "item-1", "displayName": "Entry", "unitPriceVnd": 50_000}],
                },
                {
                    "placeId": "place-2",
                    "name": "City Gallery",
                    "category": "gallery",
                    "items": [{"itemId": "item-2", "displayName": "Entry", "unitPriceVnd": 40_000}],
                },
            ],
            "confirmation": {
                "selectedPlaceIds": ["place-1", "place-2"],
                "pinnedPlaceIds": ["place-1"],
            },
        }


class FakeToolClient:
    def __init__(self, validation_results: list[dict[str, object]]) -> None:
        self.validation_results = iter(validation_results)
        self.calls: list[tuple[str, dict[str, object]]] = []
        self.events: list[str] = []

    async def call(
        self,
        run_id: str,
        tool_name: str,
        arguments: dict[str, object],
    ) -> dict[str, object]:
        assert run_id == RUN_ID
        self.calls.append((tool_name, arguments))
        self.events.append(tool_name)
        if tool_name == "get_weather":
            return {"days": [], "publicHolidays": []}
        if tool_name == "get_travel_time":
            from_ids = cast(list[str], arguments["fromPlaceIds"])
            to_ids = cast(list[str], arguments["toPlaceIds"])
            return {
                "durations": [
                    {
                        "fromPlaceId": from_id,
                        "toPlaceId": to_id,
                        "durationMinutes": 20,
                    }
                    for from_id, to_id in zip(from_ids, to_ids, strict=True)
                ],
            }
        if tool_name == "compute_cost":
            return {
                "groupTotalVnd": 90_000,
                "members": [{"travelerAlias": "traveler-1", "totalVnd": 90_000}],
            }
        if tool_name == "validate_plan":
            return next(self.validation_results)
        raise AssertionError(f"Unexpected tool: {tool_name}")


class FakeItineraryModel:
    def __init__(self, *, invalid_output: bool = False, no_tools: bool = False) -> None:
        self.invalid_output = invalid_output
        self.no_tools = no_tools
        self.revision_contexts: list[dict[str, object]] = []
        self.available_tool_choices: list[list[PlanningToolName]] = []
        self.selection_contexts: list[dict[str, object]] = []
        self.events: list[str] = []

    async def generate_itinerary(self, model_context: dict[str, object]) -> dict[str, object]:
        self.events.append("generate_itinerary")
        assert "accountId" not in model_context
        assert "weather" in model_context
        schedule = _schedule()
        if self.invalid_output:
            cast(dict[str, object], cast(list[object], schedule["days"])[0])["extra"] = "reject"
        return schedule

    async def select_planning_tool(
        self,
        model_context: dict[str, object],
        available_tools: list[PlanningToolName],
    ) -> PlanningToolChoice:
        self.events.append("select_planning_tool")
        self.selection_contexts.append(model_context)
        assert "accountId" not in model_context
        self.available_tool_choices.append(list(available_tools))
        if self.no_tools:
            return "none"
        if "compute_cost" in available_tools:
            return "compute_cost"
        return "get_travel_time"

    async def revise_itinerary(self, model_context: dict[str, object]) -> dict[str, object]:
        self.events.append("revise_itinerary")
        self.revision_contexts.append(model_context)
        revision_number = len(self.revision_contexts)
        if self.invalid_output:
            schedule = _schedule()
            schedule["unrecognized"] = True
            return schedule
        schedule = cast(dict[str, object], model_context["currentItinerary"])
        first_day = cast(dict[str, object], cast(list[object], schedule["days"])[0])
        first_stop = cast(dict[str, object], cast(list[object], first_day["stops"])[0])
        first_stop["startTime"] = "09:15" if revision_number == 1 else "09:30"
        return schedule


def _dependencies(
    tools: FakeToolClient,
    model: FakeItineraryModel,
    *,
    initial_tool_calls: int = 0,
    initial_repair_rounds: int = 0,
) -> GraphDependencies:
    tools.events = model.events
    return GraphDependencies(
        run_context_loader=FakeRunContextLoader(
            tool_calls=initial_tool_calls,
            repair_rounds=initial_repair_rounds,
        ),
        confirmed_context_store=FakeConfirmedContextStore(),
        tools=tools,
        model=model,
    )


@pytest.mark.asyncio
async def test_graph_validates_then_revises_with_feedback_until_plan_is_valid() -> None:
    tools = FakeToolClient(
        [
            {
                "valid": False,
                "violations": [
                    {
                        "rule": "V3",
                        "code": "travel-gap-too-short",
                        "message": "The travel gap is too short.",
                    },
                ],
            },
            {"valid": True, "violations": []},
        ],
    )
    model = FakeItineraryModel()
    graph = build_planning_graph(_dependencies(tools, model))
    graph_nodes = graph.get_graph().nodes

    assert "planning_tools" in graph_nodes
    assert {"generate_itinerary", "validate_schema"}.isdisjoint(graph_nodes)

    result = await graph.ainvoke({"run_id": RUN_ID})

    assert result["status"] == "draft_ready"
    assert not {
        "selected_candidates",
        "confirmed_place_ids",
        "pinned_place_ids",
        "model_safe_places",
        "should_repair",
    }.intersection(result)
    assert result["repair_rounds"] == 1
    assert result["tool_calls"] == 8
    assert len(model.revision_contexts) == 1
    assert model.events.index("select_planning_tool") < model.events.index("generate_itinerary")
    assert model.events.index("generate_itinerary") < model.events.index("compute_cost")
    assert model.events.index("validate_plan") < model.events.index("revise_itinerary")
    assert all("currentItinerary" not in context for context in model.selection_contexts[:2])
    assert model.available_tool_choices == [
        ["get_travel_time", "compute_cost"],
        ["get_travel_time"],
        ["get_travel_time", "compute_cost"],
        ["get_travel_time"],
    ]
    assert model.selection_contexts[2]["violations"] == [
        {
            "code": "travel-gap-too-short",
            "message": "The travel gap is too short.",
            "rule": "V3",
        },
    ]
    assert model.revision_contexts[0]["violations"] == model.selection_contexts[2]["violations"]
    assert model.selection_contexts[0]["travelerCaps"] == {"traveler-1": 100_000}
    assert model.selection_contexts[0]["lowestGroupCapVnd"] == 100_000
    assert model.selection_contexts[0]["groupBudgetVnd"] == 100_000
    assert "must never override" in model.revision_contexts[0]["hardConstraints"][0]
    assert [name for name, _ in tools.calls] == [
        "get_weather",
        "compute_cost",
        "get_travel_time",
        "validate_plan",
        "compute_cost",
        "get_travel_time",
        "validate_plan",
        "compute_cost",
    ]


@pytest.mark.asyncio
async def test_invalid_schema_is_repaired_and_never_reaches_plan_validator() -> None:
    tools = FakeToolClient([])
    model = FakeItineraryModel(invalid_output=True)
    graph = build_planning_graph(_dependencies(tools, model))

    result = await graph.ainvoke({"run_id": RUN_ID})

    assert result["status"] == "failed"
    assert result["failure"]["code"] == "REPAIR_LIMIT"
    assert result["repair_rounds"] == 2
    assert [name for name, _ in tools.calls] == ["get_weather"]
    assert len(model.revision_contexts) == 2


@pytest.mark.asyncio
async def test_tool_call_budget_includes_calls_made_before_graph_two() -> None:
    tools = FakeToolClient([])
    model = FakeItineraryModel()
    graph = build_planning_graph(
        _dependencies(tools, model, initial_tool_calls=12),
    )

    result = await graph.ainvoke({"run_id": RUN_ID})

    assert result["status"] == "failed"
    assert result["failure"]["code"] == "TOOL_CALL_LIMIT"
    assert result["tool_calls"] == 12
    assert tools.calls == []


@pytest.mark.asyncio
async def test_first_schedule_is_generated_after_tool_selection_even_at_repair_limit() -> None:
    tools = FakeToolClient([{"valid": True, "violations": []}])
    model = FakeItineraryModel()
    graph = build_planning_graph(
        _dependencies(tools, model, initial_repair_rounds=2),
    )

    result = await graph.ainvoke({"run_id": RUN_ID})

    assert result["status"] == "draft_ready"
    assert model.events.index("select_planning_tool") < model.events.index("generate_itinerary")
    assert "revise_itinerary" not in model.events
    assert result["repair_rounds"] == 2


@pytest.mark.asyncio
async def test_model_can_skip_planning_tools_and_backend_still_computes_cost_summary() -> None:
    tools = FakeToolClient([{"valid": True, "violations": []}])
    model = FakeItineraryModel(no_tools=True)
    graph = build_planning_graph(_dependencies(tools, model))

    result = await graph.ainvoke({"run_id": RUN_ID})

    assert result["status"] == "draft_ready"
    assert result["best_draft"]["costSummary"] == {
        "groupTotalVnd": 90_000,
        "members": [{"travelerAlias": "traveler-1", "totalVnd": 90_000}],
    }
    assert model.events.index("select_planning_tool") < model.events.index("generate_itinerary")
    assert model.events.count("select_planning_tool") == 1
    assert [name for name, _ in tools.calls] == [
        "get_weather",
        "compute_cost",
        "validate_plan",
    ]
