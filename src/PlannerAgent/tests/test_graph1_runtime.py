import asyncio
import json
from types import SimpleNamespace
from uuid import UUID

import httpx
import pytest
from pydantic import SecretStr

from app.agent.graph1_runtime import (
    CoreClient,
    GeminiCandidateModel,
    GraphAlreadyHandled,
    GraphFailure,
    Lease,
    _run_with_heartbeat,
    build_candidate_graph,
    build_day_framework,
    execute_command,
    proposal_schema,
    rank_candidates,
    read_place_facets,
    select_final_proposal,
)
from app.config import Settings

RUN_ID = UUID("11111111-1111-4111-8111-111111111111")
VERSION = "22222222-2222-4222-8222-222222222222"


def proposal() -> dict[str, object]:
    return {
        "candidates": [
            {
                "placeId": f"p{i:03}",
                "scores": [{"travelerAlias": "traveler-1", "score": 8, "reason": "History."}],
            }
            for i in range(1, 9)
        ],
        "dayFramework": [
            {"date": "2026-12-20", "morning": ["p001"], "afternoon": [], "evening": []}
        ],
    }


class FakeGemini:
    def __init__(
        self,
        tool_choices: list[str] | None = None,
        responses: list[str] | None = None,
    ) -> None:
        self.tool_choices = tool_choices or []
        self.responses = responses or []
        self.tool_requests: list[dict[str, object]] = []
        self.proposal_requests: list[dict[str, object]] = []

    async def select_tool(self, model_context: dict[str, object], available: list[str]) -> str:
        self.tool_requests.append({"context": model_context, "available": list(available)})
        return self.tool_choices.pop(0) if self.tool_choices else "none"

    async def propose(self, planning_data: str, *, repair: bool) -> dict[str, object]:
        self.proposal_requests.append({"planning_data": planning_data, "repair": repair})
        if self.responses:
            return json.loads(self.responses.pop(0))
        return proposal()


@pytest.mark.asyncio
async def test_graph_selects_discovery_tools_and_persists_before_menu() -> None:
    calls: list[str] = []
    invalid_first = True

    def core_handler(request: httpx.Request) -> httpx.Response:
        nonlocal invalid_first
        path = request.url.path
        body = json.loads(request.content) if request.content else {}
        if path.endswith("/context"):
            calls.append("context")
            return httpx.Response(
                200,
                json={
                    "dates": ["2026-12-20"],
                    "dailyWindow": {"startTime": "09:00", "endTime": "21:00"},
                },
            )
        if path == "/mcp/tools":
            tool = body["toolName"]
            calls.append(tool)
            if tool == "get_profile":
                return httpx.Response(
                    200,
                    json={
                        "result": {
                            "members": [
                                {
                                    "travelerAlias": "traveler-1",
                                    "interests": ["history"],
                                    "visitedPlaceIds": ["private-marker"],
                                }
                            ]
                        }
                    },
                )
            if tool == "search_places":
                return httpx.Response(
                    200,
                    json={
                        "result": {
                            "items": [
                                {
                                    "placeId": f"p{i:03}",
                                    "name": f"Place {i}",
                                    "category": "museum",
                                    "district": "District 1",
                                    "interests": ["history"],
                                    "indoorOutdoor": "indoor",
                                    "ticketPriceVnd": 123,
                                }
                                for i in range(1, 9)
                            ]
                        }
                    },
                )
            return httpx.Response(200, json={"result": {"places": []}})
        if path.endswith("/proposal"):
            calls.append("proposal")
            if invalid_first:
                invalid_first = False
                return httpx.Response(422, json={"code": "invalid-candidate-proposal"})
            return httpx.Response(200, json={"proposalVersion": str(uuid_value)})
        if path.endswith("/repair-reservations"):
            calls.append("repair")
            return httpx.Response(200, json={"repairRound": 1})
        if path.endswith("/candidate-completions"):
            calls.append("complete")
            return httpx.Response(200, json={"status": "awaiting_candidate_confirmation"})
        raise AssertionError(path)

    uuid_value = UUID("22222222-2222-4222-8222-222222222222")
    model = FakeGemini(tool_choices=["search_places", "get_profile"])
    async with httpx.AsyncClient(
        base_url="https://core.test", transport=httpx.MockTransport(core_handler)
    ) as core_http:
        core = CoreClient(core_http, RUN_ID, "synthetic-worker")
        core.lease = Lease("lease-id", "1", "synthetic-capability")
        await build_candidate_graph(core, model).ainvoke({})

    assert calls == [
        "context",
        "search_places",
        "get_profile",
        "proposal",
        "repair",
        "proposal",
        "get_menu",
        "complete",
    ]
    assert [request["available"] for request in model.tool_requests] == [
        ["get_profile", "search_places"],
        ["get_profile"],
    ]
    assert len(model.proposal_requests) == 2
    assert model.proposal_requests[0]["repair"] is False
    assert model.proposal_requests[1]["repair"] is True
    assert all(
        "private-marker" not in request["planning_data"] and "123" not in request["planning_data"]
        for request in model.proposal_requests
    )


@pytest.mark.asyncio
async def test_graph_stops_tool_discovery_when_model_selects_none() -> None:
    calls: list[str] = []

    def core_handler(request: httpx.Request) -> httpx.Response:
        path = request.url.path
        if path.endswith("/context"):
            return httpx.Response(
                200,
                json={
                    "dates": ["2026-12-20"],
                    "dailyWindow": {"startTime": "09:00", "endTime": "21:00"},
                },
            )
        if path == "/mcp/tools":
            tool = json.loads(request.content)["toolName"]
            calls.append(tool)
            if tool == "get_profile":
                return httpx.Response(
                    200,
                    json={"result": {"members": [{"travelerAlias": "t", "interests": []}]}},
                )
            if tool == "get_menu":
                return httpx.Response(200, json={"result": {"places": []}})
            if tool == "search_places":
                return httpx.Response(
                    200,
                    json={
                        "result": {
                            "items": [
                                {
                                    "placeId": f"p{i:03}",
                                    "name": f"Place {i}",
                                    "category": "museum",
                                    "district": "D1",
                                    "interests": [],
                                    "indoorOutdoor": "indoor",
                                }
                                for i in range(1, 9)
                            ]
                        }
                    },
                )
            raise AssertionError(tool)
        if path.endswith("/proposal"):
            return httpx.Response(200, json={"proposalVersion": str(UUID(int=2))})
        if path.endswith("/candidate-completions"):
            return httpx.Response(200, json={"status": "awaiting_candidate_confirmation"})
        raise AssertionError(path)

    model = FakeGemini(tool_choices=["get_profile", "none"])
    async with httpx.AsyncClient(
        base_url="https://core.test", transport=httpx.MockTransport(core_handler)
    ) as core_http:
        core = CoreClient(core_http, RUN_ID, "worker")
        core.lease = Lease("lease-id", "1", "capability")
        await build_candidate_graph(core, model).ainvoke({})

    assert calls == ["get_profile", "search_places", "get_menu"]


@pytest.mark.asyncio
async def test_catalog_change_is_reported_as_already_persisted_terminal_failure() -> None:
    def core_handler(request: httpx.Request) -> httpx.Response:
        return httpx.Response(409, json={"code": "candidate-catalog-changed"})

    async with httpx.AsyncClient(
        base_url="https://core.test", transport=httpx.MockTransport(core_handler)
    ) as core_http:
        core = CoreClient(core_http, RUN_ID, "synthetic-worker")
        core.lease = Lease("lease-id", "1", "synthetic-capability")
        with pytest.raises(GraphAlreadyHandled, match="candidate-catalog-changed"):
            await core.complete("22222222-2222-4222-8222-222222222222")


@pytest.mark.asyncio
async def test_duplicate_command_does_not_start_a_second_worker(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    calls: list[str] = []

    def core_handler(request: httpx.Request) -> httpx.Response:
        calls.append(request.url.path)
        return httpx.Response(409, json={"code": "command-not-claimable"})

    client_type = httpx.AsyncClient

    def client_factory(*, base_url: str = "", timeout: float = 20.0) -> httpx.AsyncClient:
        return client_type(
            base_url=base_url, timeout=timeout, transport=httpx.MockTransport(core_handler)
        )

    class ClosingModel:
        def __init__(self) -> None:
            self.closed = False

        async def aclose(self) -> None:
            self.closed = True

    closing_model = ClosingModel()

    def model_factory(active: Settings) -> ClosingModel:
        return closing_model

    monkeypatch.setattr("app.agent.graph1_runtime.httpx.AsyncClient", client_factory)
    monkeypatch.setattr(
        "app.agent.graph1_runtime.GeminiCandidateModel.from_settings", model_factory
    )
    settings = Settings(
        graph1_worker_secret=SecretStr("synthetic-worker"),
        graph1_core_url="https://core.test",
        _env_file=None,
    )
    await execute_command(settings, RUN_ID, UUID("22222222-2222-4222-8222-222222222222"))
    assert calls == [f"/internal/agent/runs/{RUN_ID}/claims"]
    assert closing_model.closed is True


@pytest.mark.asyncio
async def test_execute_command_uses_core_ca_file(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    captured: dict[str, object] = {}

    def core_handler(request: httpx.Request) -> httpx.Response:
        return httpx.Response(409, json={"code": "command-not-claimable"})

    client_type = httpx.AsyncClient

    def client_factory(
        *, base_url: str = "", timeout: float = 20.0, verify: object = True
    ) -> httpx.AsyncClient:
        captured["verify"] = verify
        return client_type(
            base_url=base_url, timeout=timeout, transport=httpx.MockTransport(core_handler)
        )

    class ClosingModel:
        async def aclose(self) -> None:
            pass

    monkeypatch.setattr("app.agent.graph1_runtime.httpx.AsyncClient", client_factory)
    monkeypatch.setattr(
        "app.agent.graph1_runtime.core_ssl_verify", lambda ca_file: f"verify:{ca_file}"
    )
    monkeypatch.setattr(
        "app.agent.graph1_runtime.GeminiCandidateModel.from_settings",
        lambda active: ClosingModel(),
    )
    settings = Settings(
        graph1_worker_secret=SecretStr("synthetic-worker"),
        graph1_core_url="https://core.test",
        core_ca_file="core-dev-cert.pem",
        _env_file=None,
    )

    await execute_command(settings, RUN_ID, UUID("22222222-2222-4222-8222-222222222222"))

    assert captured["verify"] == "verify:core-dev-cert.pem"


@pytest.mark.asyncio
async def test_time_limit_publishes_the_accepted_proposal_instead_of_failing(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    calls: list[tuple[str, object]] = []

    def core_handler(request: httpx.Request) -> httpx.Response:
        body = json.loads(request.content) if request.content else {}
        if request.url.path.endswith("/candidate-completions"):
            calls.append(("complete", body.get("proposalVersion")))
            return httpx.Response(200, json={"status": "awaiting_candidate_confirmation"})
        return httpx.Response(204)

    class SlowModel:
        async def select_tool(self, model_context: dict[str, object], available: list[str]) -> str:
            raise AssertionError("the graph should not get past discovery")

    async def never_finishing_graph(*_args: object, **_kwargs: object) -> object:
        await asyncio.sleep(3600)
        return {}

    class FakeGraph:
        def __init__(self, progress: dict[str, object] | None) -> None:
            self.progress = progress

        async def ainvoke(self, _state: object) -> object:
            if self.progress is not None:
                self.progress["proposal_version"] = VERSION
            await asyncio.sleep(3600)
            return {}

    monkeypatch.setattr("app.agent.graph1_runtime.CANDIDATE_SOFT_DEADLINE_SECONDS", 0.05)
    monkeypatch.setattr("app.agent.graph1_runtime.CANDIDATE_HARD_DEADLINE_SECONDS", 1.0)
    monkeypatch.setattr(
        "app.agent.graph1_runtime.build_candidate_graph",
        lambda core, model, progress=None: FakeGraph(progress),
    )

    async with httpx.AsyncClient(
        base_url="https://core.test", transport=httpx.MockTransport(core_handler)
    ) as core_http:
        core = CoreClient(core_http, RUN_ID, "worker")
        core.lease = Lease("lease-id", "1", "capability")
        await _run_with_heartbeat(core, SlowModel())

    assert calls == [("complete", VERSION)]


@pytest.mark.asyncio
async def test_time_limit_without_a_proposal_records_a_warning(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    calls: list[tuple[str, object]] = []

    def core_handler(request: httpx.Request) -> httpx.Response:
        body = json.loads(request.content) if request.content else {}
        calls.append((request.url.path.rsplit("/", 1)[-1], body.get("code")))
        return httpx.Response(204)

    class SlowModel:
        async def select_tool(self, model_context: dict[str, object], available: list[str]) -> str:
            raise AssertionError("the graph should not get past discovery")

    class FakeGraph:
        async def ainvoke(self, _state: object) -> object:
            await asyncio.sleep(3600)
            return {}

    monkeypatch.setattr("app.agent.graph1_runtime.CANDIDATE_SOFT_DEADLINE_SECONDS", 0.05)
    monkeypatch.setattr("app.agent.graph1_runtime.CANDIDATE_HARD_DEADLINE_SECONDS", 1.0)
    monkeypatch.setattr(
        "app.agent.graph1_runtime.build_candidate_graph",
        lambda core, model, progress=None: FakeGraph(),
    )

    async with httpx.AsyncClient(
        base_url="https://core.test", transport=httpx.MockTransport(core_handler)
    ) as core_http:
        core = CoreClient(core_http, RUN_ID, "worker")
        core.lease = Lease("lease-id", "1", "capability")
        await _run_with_heartbeat(core, SlowModel())

    assert calls == [("warnings", "candidate-time-limit")]


@pytest.mark.asyncio
async def test_tool_selection_rejects_unavailable_choice() -> None:
    class FakeModels:
        async def generate_content(self, **kwargs: object) -> SimpleNamespace:
            return SimpleNamespace(text="get_menu")

    client = SimpleNamespace(aio=SimpleNamespace(models=FakeModels()))
    model = GeminiCandidateModel(client, "gemini-test")

    with pytest.raises(GraphFailure, match="provider-unavailable"):
        await model.select_tool({}, ["get_profile", "search_places"])


def test_proposal_schema_scores_up_to_twenty_candidates() -> None:
    planning_data = json.dumps(
        {
            "trip": {"dates": ["2026-12-20"]},
            "members": [{"travelerAlias": "traveler-1", "interests": ["history"]}],
            "places": [{"placeId": "p001"}],
        }
    )

    schema = proposal_schema(planning_data)

    candidates = schema["properties"]["candidates"]
    assert candidates["minItems"] == 8
    assert candidates["maxItems"] == 20


def test_proposal_schema_avoids_non_string_const_for_member_without_interests() -> None:
    planning_data = json.dumps(
        {
            "trip": {"dates": ["2026-12-20"]},
            "members": [{"travelerAlias": "traveler-1", "interests": []}],
            "places": [{"placeId": "p001"}],
        }
    )

    schema = proposal_schema(planning_data)

    scores = schema["properties"]["candidates"]["items"]["properties"]["scores"]["items"]
    score_schema = scores["anyOf"][0]["properties"]["score"]
    assert "const" not in score_schema
    assert score_schema["minimum"] == score_schema["maximum"] == 5


PLANNING_DATA = json.dumps(
    {
        "trip": {
            "dates": ["2026-12-20", "2026-12-21"],
            "dailyWindow": {"startTime": "09:00", "endTime": "21:00"},
        },
        "places": [
            {"placeId": "m1", "category": "museum", "district": "Q1", "indoorOutdoor": "indoor"},
            {"placeId": "m2", "category": "museum", "district": "Q1", "indoorOutdoor": "indoor"},
            {"placeId": "c1", "category": "cafe", "district": "Q3", "indoorOutdoor": "indoor"},
            {"placeId": "l1", "category": "landmark", "district": "Q1", "indoorOutdoor": "outdoor"},
            {
                "placeId": "f1",
                "category": "street_food",
                "district": "Q10",
                "indoorOutdoor": "outdoor",
            },
            {
                "placeId": "p1",
                "category": "park_nature",
                "district": "Q5",
                "indoorOutdoor": "outdoor",
            },
            {
                "placeId": "a1",
                "category": "art_culture",
                "district": "Q3",
                "indoorOutdoor": "indoor",
            },
            {
                "placeId": "s1",
                "category": "shopping_mall",
                "district": "Q7",
                "indoorOutdoor": "indoor",
            },
        ],
    }
)


def _candidate(place_id: str, score: int) -> dict[str, object]:
    return {
        "placeId": place_id,
        "scores": [{"travelerAlias": "traveler-1", "score": score, "reason": "Reasonable."}],
    }


def test_rank_candidates_breaks_equal_scores_by_content_diversity() -> None:
    candidates = [_candidate(f"m{i}", 8) for i in (1, 2)] + [
        _candidate(place_id, 8) for place_id in ("c1", "l1", "f1", "p1", "a1", "s1")
    ]

    ranked = rank_candidates(candidates, read_place_facets(PLANNING_DATA))

    ids = [candidate["placeId"] for candidate in ranked]
    categories = [read_place_facets(PLANNING_DATA)[place_id][0] for place_id in ids]
    # Every distinct category is used before the second museum is accepted.
    assert len(set(categories[:7])) == 7
    assert ids.index("m2") == 7


def test_rank_candidates_never_lets_diversity_beat_a_higher_score() -> None:
    candidates = [_candidate("m1", 10), _candidate("m2", 9), _candidate("c1", 8)]

    ranked = rank_candidates(candidates, read_place_facets(PLANNING_DATA))

    assert [candidate["placeId"] for candidate in ranked] == ["m1", "m2", "c1"]


def test_rank_candidates_fills_the_limit_with_repeats_when_data_is_uniform() -> None:
    data = json.dumps(
        {
            "places": [
                {
                    "placeId": f"x{i}",
                    "category": "museum",
                    "district": "Q1",
                    "indoorOutdoor": "indoor",
                }
                for i in range(1, 15)
            ]
        }
    )
    candidates = [_candidate(f"x{i}", 5) for i in range(1, 15)]

    ranked = rank_candidates(candidates, read_place_facets(data))

    assert len(ranked) == 12


def test_build_day_framework_spreads_places_and_respects_the_daily_window() -> None:
    framework = build_day_framework(
        ["2026-12-20", "2026-12-21"], [f"p{i}" for i in range(1, 7)], "09:00"
    )

    assert [day["date"] for day in framework] == ["2026-12-20", "2026-12-21"]
    assert [day["morning"] + day["afternoon"] + day["evening"] for day in framework] == [
        ["p1", "p2", "p3"],
        ["p4", "p5", "p6"],
    ]


def test_build_day_framework_skips_slots_before_a_late_daily_start() -> None:
    framework = build_day_framework(["2026-12-20"], ["p1", "p2"], "18:00")

    assert framework == [{"date": "2026-12-20", "morning": [], "afternoon": [], "evening": ["p1"]}]


def test_select_final_proposal_keeps_between_eight_and_twelve_candidates() -> None:
    proposal = {
        "candidates": [_candidate(f"m{i}", 8) for i in (1, 2)]
        + [_candidate(place_id, 8) for place_id in ("c1", "l1", "f1", "p1", "a1", "s1")],
        "dayFramework": [],
    }

    final = select_final_proposal(proposal, PLANNING_DATA)

    assert 8 <= len(final["candidates"]) <= 12
    assert final["dayFramework"][0]["date"] == "2026-12-20"
