import json
from types import SimpleNamespace

import pytest
from google.genai.errors import APIError

from app.agent.graph1_runtime import GeminiCandidateModel, GraphFailure, project_model_input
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


class FakeModels:
    def __init__(self, text: str) -> None:
        self.text = text
        self.requests: list[dict[str, object]] = []

    async def generate_content(self, **kwargs: object) -> SimpleNamespace:
        self.requests.append(kwargs)
        return SimpleNamespace(text=self.text)


def gemini_model(text: str) -> tuple[GeminiCandidateModel, FakeModels]:
    models = FakeModels(text)
    client = SimpleNamespace(aio=SimpleNamespace(models=models))
    return GeminiCandidateModel(client, "gemini-test"), models


@pytest.mark.asyncio
async def test_gemini_propose_schema_avoids_unsupported_keywords() -> None:
    context, members, places = planning_sources()
    planning_data = project_model_input(context, members, places)
    model, models = gemini_model('{"candidates": [], "dayFramework": []}')

    await model.propose(planning_data, repair=False)

    schema = models.requests[0]["config"].response_schema
    serialized = json.dumps(schema)
    assert "additionalProperties" not in serialized
    assert "additional_properties" not in serialized


@pytest.mark.asyncio
async def test_gemini_propose_sends_projected_data_and_schema() -> None:
    context, members, places = planning_sources()
    planning_data = project_model_input(context, members, places)
    proposal = {"candidates": [], "dayFramework": []}
    model, models = gemini_model(json.dumps(proposal))

    result = await model.propose(planning_data, repair=False)

    assert result == proposal
    request = models.requests[0]
    assert request["model"] == "gemini-test"
    assert request["contents"] == planning_data
    config = request["config"]
    assert config.response_mime_type == "application/json"
    assert config.response_schema["properties"]["candidates"]["minItems"] == 8
    assert "excluded" not in json.dumps({"contents": request["contents"]})


@pytest.mark.asyncio
async def test_gemini_propose_fails_closed_on_provider_error_and_invalid_json() -> None:
    context, members, places = planning_sources()
    planning_data = project_model_input(context, members, places)

    class FailingModels:
        async def generate_content(self, **kwargs: object) -> SimpleNamespace:
            raise RuntimeError("boom")

    failing = GeminiCandidateModel(
        SimpleNamespace(aio=SimpleNamespace(models=FailingModels())), "gemini-test"
    )
    with pytest.raises(GraphFailure, match="provider-unavailable"):
        await failing.propose(planning_data, repair=False)

    invalid, _ = gemini_model("not-json")
    with pytest.raises(GraphFailure, match="invalid-candidate-proposal"):
        await invalid.propose(planning_data, repair=False)


def test_gemini_model_requires_an_api_key() -> None:
    with pytest.raises(GraphFailure, match="provider-unavailable"):
        GeminiCandidateModel.from_settings(Settings(gemini_api_key=None, _env_file=None))


@pytest.mark.asyncio
async def test_gemini_propose_retries_transient_provider_errors(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    context, members, places = planning_sources()
    planning_data = project_model_input(context, members, places)

    class FlakyModels:
        def __init__(self) -> None:
            self.calls = 0

        async def generate_content(self, **kwargs: object) -> SimpleNamespace:
            self.calls += 1
            if self.calls == 1:
                raise APIError(503, {"error": {"code": 503, "status": "UNAVAILABLE"}})
            return SimpleNamespace(text='{"candidates": [], "dayFramework": []}')

    models = FlakyModels()
    model = GeminiCandidateModel(
        SimpleNamespace(aio=SimpleNamespace(models=models)), "gemini-test"
    )
    monkeypatch.setattr("app.agent.graph1_runtime.asyncio.sleep", _no_sleep)

    result = await model.propose(planning_data, repair=False)

    assert result == {"candidates": [], "dayFramework": []}
    assert models.calls == 2


@pytest.mark.asyncio
async def test_gemini_propose_does_not_retry_permanent_provider_errors() -> None:
    context, members, places = planning_sources()
    planning_data = project_model_input(context, members, places)

    class RejectedModels:
        def __init__(self) -> None:
            self.calls = 0

        async def generate_content(self, **kwargs: object) -> SimpleNamespace:
            self.calls += 1
            raise APIError(400, {"error": {"code": 400, "status": "INVALID_ARGUMENT"}})

    models = RejectedModels()
    model = GeminiCandidateModel(
        SimpleNamespace(aio=SimpleNamespace(models=models)), "gemini-test"
    )

    with pytest.raises(GraphFailure, match="provider-unavailable"):
        await model.propose(planning_data, repair=False)

    assert models.calls == 1


async def _no_sleep(seconds: float) -> None:
    return None
