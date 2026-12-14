import json
from uuid import UUID

import httpx
import pytest

from app.agent.graph1_runtime import (
    CoreClient,
    GraphFailure,
    Lease,
    LocalOllama,
    build_candidate_graph,
    project_model_input,
)
from app.config import Settings


def planning_sources() -> tuple[dict, list, list]:
    context = {
        "dates": ["2026-12-20"],
        "dailyWindow": {"startTime": "09:00", "endTime": "21:00"},
        "startingPlaceId": "excluded-start",
    }
    members = [
        {
            "travelerAlias": "traveler-1",
            "interests": ["history"],
            "visitedPlaceIds": ["excluded-visited"],
        }
    ]
    places = [
        {
            "placeId": f"p{i:03}",
            "name": f"Place {i}",
            "category": "museum",
            "district": "District 1",
            "interests": ["history"],
            "indoorOutdoor": "indoor",
            "description": "excluded-description",
            "ticketPriceVnd": 1234567,
            "openingHours": {"mon": []},
            "priceLevel": 2,
        }
        for i in range(1, 9)
    ]
    return context, members, places


def test_projection_excludes_unapproved_data_and_enforces_utf8_limit() -> None:
    context, members, places = planning_sources()
    result = project_model_input(context, members, places)
    data = json.loads(result)
    assert data["members"] == [{"travelerAlias": "traveler-1", "interests": ["history"]}]
    assert set(data["places"][0]) == {
        "placeId",
        "name",
        "category",
        "district",
        "interests",
        "indoorOutdoor",
    }
    assert all(
        value not in result for value in ("excluded", "1234567", "priceLevel", "openingHours")
    )

    places[0]["name"] = "é" * 131073
    with pytest.raises(GraphFailure, match="model-input-too-large"):
        project_model_input(context, members, places)


@pytest.mark.asyncio
async def test_local_graph_proposes_repairs_and_completes_with_real_shaped_data() -> None:
    context, members, places = planning_sources()
    calls = []
    model_requests = []

    def core_handler(request: httpx.Request) -> httpx.Response:
        path = request.url.path
        if path.endswith("/context"):
            calls.append("context")
            return httpx.Response(200, json=context)
        if path == "/mcp/tools":
            tool = json.loads(request.content)["toolName"]
            calls.append(tool)
            if tool == "get_profile":
                return httpx.Response(200, json={"result": {"members": members}})
            if tool == "search_places":
                return httpx.Response(200, json={"result": {"items": places}})
            return httpx.Response(200, json={"result": {}})
        if path.endswith("/proposal"):
            calls.append("proposal")
            if calls.count("proposal") == 1:
                return httpx.Response(422, json={"code": "invalid-candidate-proposal"})
            return httpx.Response(200, json={"proposalVersion": str(UUID(int=2))})
        if path.endswith("/repair-reservations"):
            calls.append("repair")
            return httpx.Response(200, json={"repairRound": 1})
        if path.endswith("/candidate-completions"):
            calls.append("complete")
            return httpx.Response(200, json={"status": "awaiting_candidate_confirmation"})
        raise AssertionError(path)

    def model_handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/version":
            return httpx.Response(200, json={"version": "0.40.22"})
        if request.url.path == "/api/show":
            return httpx.Response(
                200,
                json={
                    "details": {"format": "gguf"},
                    "model_info": {"general.architecture": "qwen2"},
                },
            )
        assert str(request.url) == "http://127.0.0.1:11434/api/chat"
        body = json.loads(request.content)
        model_requests.append(body)
        return httpx.Response(
            200,
            json={"done": True, "message": {"content": '{"candidates":[],"dayFramework":[]}'}},
        )

    settings = Settings(_env_file=None)
    async with (
        httpx.AsyncClient(
            base_url="https://core.test", transport=httpx.MockTransport(core_handler)
        ) as core_http,
        httpx.AsyncClient(transport=httpx.MockTransport(model_handler)) as model_http,
    ):
        core = CoreClient(core_http, UUID(int=1), "worker")
        core.lease = Lease("lease-id", "1", "capability")
        await build_candidate_graph(core, LocalOllama(model_http, settings)).ainvoke({})

    assert calls == [
        "context",
        "get_profile",
        "search_places",
        "proposal",
        "repair",
        "proposal",
        "get_menu",
        "complete",
    ]
    assert len(model_requests) == 2
    assert model_requests[0]["truncate"] is False
    assert "excluded" not in json.dumps(model_requests)
    assert json.loads(model_requests[0]["messages"][1]["content"])["places"][0]["name"] == "Place 1"


@pytest.mark.asyncio
async def test_local_model_fails_closed_for_cloud_names_and_provider_errors() -> None:
    def provider_handler(request: httpx.Request) -> httpx.Response:
        return httpx.Response(503)

    async with httpx.AsyncClient(transport=httpx.MockTransport(provider_handler)) as http:
        for name in ("model:cloud", "model:3b"):
            model = LocalOllama(http, Settings(graph1_local_model_name=name, _env_file=None))
            with pytest.raises(GraphFailure, match="provider-unavailable"):
                await model.propose("{}", repair=False)


@pytest.mark.asyncio
async def test_local_model_rejects_remote_model_metadata_before_sending_prompt() -> None:
    def provider_handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/version":
            return httpx.Response(200, json={"version": "0.40.22"})
        assert request.url.path == "/api/show"
        return httpx.Response(
            200,
            json={
                "remote_host": "https://example.test",
                "details": {"format": "gguf"},
                "model_info": {"general.architecture": "qwen2"},
            },
        )

    async with httpx.AsyncClient(transport=httpx.MockTransport(provider_handler)) as http:
        model = LocalOllama(http, Settings(_env_file=None))
        with pytest.raises(GraphFailure, match="provider-unavailable"):
            await model.propose('{"private":"not sent"}', repair=False)


@pytest.mark.asyncio
async def test_local_schema_requires_neutral_score_for_empty_interests() -> None:
    context, members, places = planning_sources()
    members.append({"travelerAlias": "traveler-2", "interests": []})

    def provider_handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/version":
            return httpx.Response(200, json={"version": "0.40.22"})
        if request.url.path == "/api/show":
            return httpx.Response(
                200,
                json={
                    "details": {"format": "gguf"},
                    "model_info": {"general.architecture": "qwen2"},
                },
            )
        body = json.loads(request.content)
        choices = body["format"]["properties"]["candidates"]["items"]["properties"]["scores"][
            "items"
        ]["anyOf"]
        neutral = next(
            item for item in choices if item["properties"]["travelerAlias"]["const"] == "traveler-2"
        )
        assert neutral["properties"]["score"]["const"] == 5
        return httpx.Response(200, json={"done": True, "message": {"content": "{}"}})

    async with httpx.AsyncClient(transport=httpx.MockTransport(provider_handler)) as http:
        model = LocalOllama(http, Settings(_env_file=None))
        await model.propose(project_model_input(context, members, places), repair=False)
