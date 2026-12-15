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
    build_candidate_graph,
    execute_command,
    proposal_schema,
)
from app.config import Settings

RUN_ID = UUID("11111111-1111-4111-8111-111111111111")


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
async def test_tool_selection_rejects_unavailable_choice() -> None:
    class FakeModels:
        async def generate_content(self, **kwargs: object) -> SimpleNamespace:
            return SimpleNamespace(text="get_menu")

    client = SimpleNamespace(aio=SimpleNamespace(models=FakeModels()))
    model = GeminiCandidateModel(client, "gemini-test")

    with pytest.raises(GraphFailure, match="provider-unavailable"):
        await model.select_tool({}, ["get_profile", "search_places"])


def test_proposal_schema_accepts_between_eight_and_twelve_candidates() -> None:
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
    assert candidates["maxItems"] == 12
