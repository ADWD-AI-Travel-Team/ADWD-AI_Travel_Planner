from __future__ import annotations

from types import SimpleNamespace
from typing import cast

import pytest
from google import genai

import app.agent.SchedulingGraph.cloudinary_storage as cloudinary_storage
from app.agent.SchedulingGraph.cloudinary_storage import (
    CloudinaryConfirmedContextStore,
    CloudinaryJsonClient,
    CloudinaryRunContextLoader,
)
from app.agent.SchedulingGraph.contracts import (
    ContextLoadError,
    JsonObject,
    ModelInvocationError,
)
from app.agent.SchedulingGraph.gemini_provider import GeminiItineraryModel


class FakeModels:
    def __init__(self, responses: list[str]) -> None:
        self.responses = iter(responses)
        self.requests: list[dict[str, object]] = []

    async def generate_content(
        self,
        *,
        model: str,
        contents: str,
        config: object,
    ) -> SimpleNamespace:
        self.requests.append({"model": model, "contents": contents, "config": config})
        return SimpleNamespace(text=next(self.responses))


def _gemini_model(responses: list[str]) -> tuple[GeminiItineraryModel, FakeModels]:
    models = FakeModels(responses)
    client = SimpleNamespace(aio=SimpleNamespace(models=models))
    return GeminiItineraryModel(cast(genai.Client, client), "gemini-test"), models


@pytest.mark.asyncio
async def test_gemini_model_returns_json_itinerary_and_selects_only_available_tools() -> None:
    model, fake_models = _gemini_model(
        ['{"days": []}', "compute_cost"],
    )

    itinerary = await model.generate_itinerary({"places": []})
    choice = await model.select_planning_tool(
        {"places": []},
        ["compute_cost"],
    )

    assert itinerary == {"days": []}
    assert choice == "compute_cost"
    itinerary_config = fake_models.requests[0]["config"]
    assert itinerary_config.response_mime_type == "application/json"
    selection_config = fake_models.requests[1]["config"]
    assert selection_config.response_schema == {
        "type": "STRING",
        "enum": ["compute_cost", "none"],
    }


@pytest.mark.asyncio
async def test_gemini_model_can_choose_no_planning_tool() -> None:
    model, _ = _gemini_model(["none"])

    choice = await model.select_planning_tool(
        {"places": []},
        ["get_travel_time", "compute_cost"],
    )

    assert choice == "none"


@pytest.mark.asyncio
async def test_gemini_model_rejects_non_json_itinerary_output() -> None:
    model, _ = _gemini_model(["not-json"])

    with pytest.raises(ModelInvocationError, match="invalid JSON"):
        await model.generate_itinerary({"places": []})


@pytest.mark.asyncio
async def test_gemini_generation_and_revision_treat_budget_caps_as_hard_constraints() -> None:
    model, fake_models = _gemini_model(['{"days": []}', '{"days": []}'])

    await model.generate_itinerary({})
    await model.revise_itinerary({})

    for request in fake_models.requests:
        instruction = request["config"].system_instruction
        assert "individual cap and the lowest group cap" in instruction
        assert "Interests are preferences" in instruction


class FakeCloudinaryStorage:
    def __init__(self, assets: dict[str, JsonObject]) -> None:
        self.assets = assets
        self.requested_public_ids: list[str] = []

    async def load_json(self, public_id: str) -> JsonObject:
        self.requested_public_ids.append(public_id)
        return self.assets[public_id]


@pytest.mark.asyncio
async def test_cloudinary_adapters_load_run_context_and_exact_confirmed_asset_name() -> None:
    group_context: JsonObject = {
        "runId": "run-123",
        "tripRequest": {"dates": ["2026-12-20"]},
        "travelerAliases": ["traveler-1"],
        "travelerInterests": [{"travelerAlias": "traveler-1", "interests": ["history"]}],
        "memberCaps": {"traveler-1": 50000},
        "groupBudgetVnd": 50000,
        "toolCalls": 2,
    }
    confirmed_places: JsonObject = {"runId": "run-123", "status": "candidates_confirmed"}
    storage = FakeCloudinaryStorage(
        {
            "run-123_group_context.json": group_context,
            "run-123_confirmed_places.json": confirmed_places,
        },
    )
    run_loader = CloudinaryRunContextLoader(cast(CloudinaryJsonClient, storage))
    confirmed_store = CloudinaryConfirmedContextStore(cast(CloudinaryJsonClient, storage))

    run_context = await run_loader.load_run_context("run-123")
    loaded_confirmed = await confirmed_store.load_json(run_context.confirmed_context_ref)

    assert storage.requested_public_ids == [
        "run-123_group_context.json",
        "run-123_confirmed_places.json",
    ]
    assert run_context.group_budget == 50000
    assert run_context.tool_calls == 2
    assert loaded_confirmed == confirmed_places


@pytest.mark.asyncio
async def test_cloudinary_adapters_reject_mismatched_run_and_untrusted_reference() -> None:
    storage = FakeCloudinaryStorage(
        {
            "run-123_group_context.json": {
                "runId": "another-run",
                "tripRequest": {},
                "travelerAliases": [],
                "travelerInterests": [],
                "memberCaps": {},
                "groupBudgetVnd": 0,
            },
        },
    )
    run_loader = CloudinaryRunContextLoader(cast(CloudinaryJsonClient, storage))
    confirmed_store = CloudinaryConfirmedContextStore(cast(CloudinaryJsonClient, storage))

    with pytest.raises(ContextLoadError, match="does not match"):
        await run_loader.load_run_context("run-123")
    with pytest.raises(ContextLoadError, match="reference is invalid"):
        await confirmed_store.load_json("https://example.invalid/run-123_confirmed_places")


@pytest.mark.asyncio
async def test_cloudinary_json_client_signs_and_downloads_private_raw_json(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    signed_urls: list[tuple[str, str, dict[str, object]]] = []
    requests: list[tuple[str, float]] = []

    def create_signed_url(public_id: str, file_format: str, **options: object) -> str:
        signed_urls.append((public_id, file_format, options))
        return "https://cloudinary.invalid/signed-asset"

    class FakeResponse:
        def raise_for_status(self) -> None:
            return None

        def json(self) -> JsonObject:
            return {"runId": "run-123"}

    class FakeAsyncClient:
        def __init__(self, *, timeout: float) -> None:
            self.timeout = timeout

        async def __aenter__(self) -> FakeAsyncClient:
            return self

        async def __aexit__(self, *_args: object) -> None:
            return None

        async def get(self, url: str) -> FakeResponse:
            requests.append((url, self.timeout))
            return FakeResponse()

    monkeypatch.setattr(
        cloudinary_storage.cloudinary.utils,
        "private_download_url",
        create_signed_url,
    )
    monkeypatch.setattr(cloudinary_storage.httpx, "AsyncClient", FakeAsyncClient)
    client = CloudinaryJsonClient(
        cloud_name="demo-cloud",
        api_key="test-key",
        api_secret="test-secret",
    )

    result = await client.load_json("run-123_group_context.json")

    assert result == {"runId": "run-123"}
    assert signed_urls[0][0:2] == ("run-123_group_context.json", "json")
    assert signed_urls[0][2]["resource_type"] == "raw"
    assert signed_urls[0][2]["type"] == "authenticated"
    assert requests == [("https://cloudinary.invalid/signed-asset", 10.0)]
