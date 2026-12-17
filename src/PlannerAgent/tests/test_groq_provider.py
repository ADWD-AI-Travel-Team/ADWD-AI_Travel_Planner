"""Tests for the Groq adapter: no network, a fake httpx client."""

from __future__ import annotations

import json
from typing import cast

import httpx
import pytest

from app.agent.SchedulingGraph.contracts import ModelInvocationError
from app.agent.SchedulingGraph.groq_provider import GroqItineraryModel


class FakeResponse:
    def __init__(self, status: int, body: object, text: str = "") -> None:
        self.status_code = status
        self._body = body
        self.text = text or json.dumps(body)
        self.request = httpx.Request("POST", "https://api.groq.com/openai/v1/chat/completions")

    def raise_for_status(self) -> None:
        if self.status_code >= 400:
            raise httpx.HTTPStatusError("bad status", request=self.request, response=self)  # type: ignore[arg-type]

    def json(self) -> object:
        return self._body


class FakeClient:
    def __init__(self, responses: list[FakeResponse]) -> None:
        self._responses = iter(responses)
        self.payloads: list[dict[str, object]] = []
        self.closed = False

    async def post(self, path: str, json: dict[str, object]) -> FakeResponse:
        assert path == "/chat/completions"
        self.payloads.append(json)
        return next(self._responses)

    async def aclose(self) -> None:
        self.closed = True


def _completion(content: str) -> FakeResponse:
    return FakeResponse(200, {"choices": [{"message": {"content": content}}]})


def _model(responses: list[FakeResponse]) -> tuple[GroqItineraryModel, FakeClient]:
    client = FakeClient(responses)
    return GroqItineraryModel(cast(httpx.AsyncClient, client), "openai/gpt-oss-120b"), client


VALID = json.dumps(
    {
        "days": [
            {
                "date": "2026-12-14",
                "stops": [
                    {
                        "placeId": "p1",
                        "startTime": "09:00",
                        "endTime": "10:00",
                        "items": [{"travelerAlias": "m1", "itemId": "p1-m1", "quantity": 1}],
                    }
                ],
            }
        ]
    }
)


@pytest.mark.asyncio
async def test_groq_generates_a_validated_itinerary() -> None:
    model, client = _model([_completion(VALID)])

    output = await model.generate_itinerary({"places": [{"placeId": "p1"}]})

    assert output["days"][0]["stops"][0]["placeId"] == "p1"
    payload = client.payloads[0]
    assert payload["model"] == "openai/gpt-oss-120b"
    assert payload["response_format"] == {"type": "json_object"}
    assert "individual cap and the lowest group cap" in payload["messages"][0]["content"]  # type: ignore[index]


@pytest.mark.asyncio
async def test_groq_rejects_output_that_fails_the_schema() -> None:
    bad = json.dumps({"days": [{"date": "2026-12-14", "stops": [{"placeId": "p1"}]}]})
    model, _ = _model([_completion(bad)])

    with pytest.raises(ModelInvocationError, match="response validation failed"):
        await model.generate_itinerary({})


@pytest.mark.asyncio
async def test_groq_rejects_non_json_output() -> None:
    model, _ = _model([_completion("not json")])

    with pytest.raises(ModelInvocationError, match="invalid JSON"):
        await model.generate_itinerary({})


@pytest.mark.asyncio
async def test_groq_reports_a_rate_limit_as_an_http_error() -> None:
    body = {"error": {"message": "rate limit exceeded"}}
    model, _ = _model([FakeResponse(429, body)])

    with pytest.raises(ModelInvocationError, match="HTTP 429"):
        await model.generate_itinerary({})


@pytest.mark.asyncio
async def test_groq_selects_only_available_tools() -> None:
    model, _ = _model([_completion('{"tool": "compute_cost"}'), _completion('{"tool": "none"}')])

    assert await model.select_planning_tool({}, ["compute_cost"]) == "compute_cost"
    assert await model.select_planning_tool({}, ["compute_cost"]) == "none"


@pytest.mark.asyncio
async def test_groq_rejects_an_unavailable_tool() -> None:
    model, _ = _model([_completion('{"tool": "transfer_money"}')])

    with pytest.raises(ModelInvocationError, match="unavailable planning tool"):
        await model.select_planning_tool({}, ["compute_cost"])


@pytest.mark.asyncio
async def test_groq_revision_also_treats_caps_as_hard_constraints() -> None:
    model, client = _model([_completion(VALID)])

    await model.revise_itinerary({})

    instruction = client.payloads[0]["messages"][0]["content"]  # type: ignore[index]
    assert "Interests are preferences" in instruction


@pytest.mark.asyncio
async def test_groq_close_closes_the_client() -> None:
    model, client = _model([])

    await model.aclose()

    assert client.closed


@pytest.mark.asyncio
async def test_groq_fills_a_missing_quantity_with_one() -> None:
    no_qty = json.loads(VALID)
    del no_qty["days"][0]["stops"][0]["items"][0]["quantity"]
    model, _ = _model([_completion(json.dumps(no_qty))])

    output = await model.generate_itinerary({})

    assert output["days"][0]["stops"][0]["items"][0]["quantity"] == 1
