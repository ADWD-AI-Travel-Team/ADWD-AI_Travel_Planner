import json
from uuid import UUID

import httpx
import pytest
from pydantic import SecretStr

from app.agent.graph1_runtime import (
    CoreClient,
    GraphAlreadyHandled,
    GraphFailure,
    Lease,
    SyntheticGemini,
    build_candidate_graph,
    execute_command,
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


@pytest.mark.asyncio
async def test_graph_uses_only_synthetic_prompt_and_persists_before_menu() -> None:
    calls: list[str] = []
    provider_prompts: list[str] = []
    invalid_first = True

    def core_handler(request: httpx.Request) -> httpx.Response:
        nonlocal invalid_first
        path = request.url.path
        body = json.loads(request.content) if request.content else {}
        if path.endswith("/context"):
            calls.append("context")
            return httpx.Response(200, json={"dates": ["2026-12-20"]})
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
                                    "name": f"Synthetic museum {i}",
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

    def provider_handler(request: httpx.Request) -> httpx.Response:
        prompt = json.loads(request.content)["contents"][0]["parts"][0]["text"]
        provider_prompts.append(prompt)
        return httpx.Response(
            200, json={"candidates": [{"content": {"parts": [{"text": json.dumps(proposal())}]}}]}
        )

    uuid_value = UUID("22222222-2222-4222-8222-222222222222")
    settings = Settings(
        llm_provider_api_key=SecretStr("synthetic-key"),
        llm_model_name="synthetic-model",
        _env_file=None,
    )
    async with (
        httpx.AsyncClient(
            base_url="https://core.test", transport=httpx.MockTransport(core_handler)
        ) as core_http,
        httpx.AsyncClient(transport=httpx.MockTransport(provider_handler)) as model_http,
    ):
        core = CoreClient(core_http, RUN_ID, "synthetic-worker")
        core.lease = Lease("lease-id", "1", "synthetic-capability")
        await build_candidate_graph(core, SyntheticGemini(model_http, settings)).ainvoke({})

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
    assert len(provider_prompts) == 2
    assert all("private-marker" not in text and "123" not in text for text in provider_prompts)


@pytest.mark.asyncio
async def test_real_or_nonfixture_data_is_rejected_before_provider_call() -> None:
    provider_called = False

    def core_handler(request: httpx.Request) -> httpx.Response:
        if request.url.path.endswith("/context"):
            return httpx.Response(200, json={"dates": ["2026-12-20"]})
        body = json.loads(request.content)
        if body["toolName"] == "get_profile":
            return httpx.Response(
                200,
                json={
                    "result": {
                        "members": [
                            {
                                "travelerAlias": "traveler-1",
                                "interests": ["private"],
                                "visitedPlaceIds": [],
                            }
                        ]
                    }
                },
            )
        return httpx.Response(
            200,
            json={
                "result": {
                    "items": [
                        {"placeId": f"p{i:03}", "name": f"Synthetic museum {i}"}
                        for i in range(1, 9)
                    ]
                }
            },
        )

    def provider_handler(request: httpx.Request) -> httpx.Response:
        nonlocal provider_called
        provider_called = True
        return httpx.Response(500)

    settings = Settings(
        llm_provider_api_key=SecretStr("synthetic-key"), llm_model_name="test", _env_file=None
    )
    async with (
        httpx.AsyncClient(
            base_url="https://core.test", transport=httpx.MockTransport(core_handler)
        ) as core_http,
        httpx.AsyncClient(transport=httpx.MockTransport(provider_handler)) as model_http,
    ):
        core = CoreClient(core_http, RUN_ID, "synthetic-worker")
        core.lease = Lease("lease-id", "1", "synthetic-capability")
        with pytest.raises(GraphFailure, match="synthetic-fixture-required"):
            await build_candidate_graph(core, SyntheticGemini(model_http, settings)).ainvoke({})
    assert not provider_called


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

    monkeypatch.setattr("app.agent.graph1_runtime.httpx.AsyncClient", client_factory)
    settings = Settings(
        graph1_synthetic_demo=True,
        graph1_worker_secret=SecretStr("synthetic-worker"),
        graph1_core_url="https://core.test",
        _env_file=None,
    )
    await execute_command(settings, RUN_ID, UUID("22222222-2222-4222-8222-222222222222"))
    assert calls == [f"/internal/agent/runs/{RUN_ID}/claims"]
