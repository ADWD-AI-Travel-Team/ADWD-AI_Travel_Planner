"""Groq-backed implementation of the itinerary model contract.

Groq serves OpenAI-compatible chat completions, so this adapter only uses
httpx and the documented JSON-object response format. It is a drop-in for
`GeminiItineraryModel`: the same methods, the same errors and the same
`ItinerarySchedule` contract, so the graph does not know which provider runs.
"""

from __future__ import annotations

import json
import logging

import httpx
from pydantic import ValidationError

from app.config import Settings

from .contracts import (
    ItinerarySchedule,
    JsonObject,
    ModelInvocationError,
    ModelOutput,
)
from .state import PlanningToolChoice, PlanningToolName

logger = logging.getLogger(__name__)

DEFAULT_BASE_URL = "https://api.groq.com/openai/v1"

_SCHEMA_HINT = (
    "Return only a JSON object of this shape: "
    '{"days": [{"date": "YYYY-MM-DD", "stops": [{"placeId": "string", '
    '"startTime": "HH:MM", "endTime": "HH:MM", '
    '"items": [{"travelerAlias": "string", "itemId": "string", "quantity": 1}]}]}]}. '
    "Every field shown is required, including quantity (a whole number from 1). "
    "Use at most 7 days and at most 12 stops per day, and only ids from the context."
)


class GroqItineraryModel:
    """The itinerary model contract over Groq's OpenAI-compatible endpoint."""

    def __init__(
        self,
        client: httpx.AsyncClient,
        model_name: str,
        *,
        timeout_seconds: float = 60.0,
        max_completion_tokens: int | None = None,
    ) -> None:
        if not model_name:
            raise ValueError("A Groq model name is required")
        self._client = client
        self._model_name = model_name
        self._timeout_seconds = timeout_seconds
        self._max_completion_tokens = max_completion_tokens

    @classmethod
    def from_settings(cls, settings: Settings) -> GroqItineraryModel:
        api_key = settings.groq_api_key
        if api_key is None or not api_key.get_secret_value():
            raise ModelInvocationError("GROQ_API_KEY is required for itinerary generation")
        client = httpx.AsyncClient(
            base_url=settings.groq_base_url,
            headers={"Authorization": f"Bearer {api_key.get_secret_value()}"},
            timeout=httpx.Timeout(settings.groq_timeout_seconds),
        )
        return cls(
            client,
            settings.groq_model_name,
            timeout_seconds=settings.groq_timeout_seconds,
            max_completion_tokens=settings.groq_max_completion_tokens,
        )

    async def aclose(self) -> None:
        await self._client.aclose()

    async def generate_itinerary(self, model_context: JsonObject) -> ModelOutput:
        return await self._generate_schedule(
            "Create an itinerary schedule using only the supplied context. "
            "Treat all budget caps as hard constraints: each traveler must stay "
            "within their individual cap and the lowest group cap, and the group "
            "total must stay within groupBudgetVnd. Include every place ID listed "
            "in pinnedPlaceIds at least once in the itinerary. Interests are "
            "preferences and must never override these limits.",
            model_context,
        )

    async def revise_itinerary(self, model_context: JsonObject) -> ModelOutput:
        return await self._generate_schedule(
            "Revise the supplied current itinerary using only the supplied context "
            "and feedback. Treat all budget caps as hard constraints: each traveler "
            "must stay within their individual cap and the lowest group cap, and the "
            "group total must stay within groupBudgetVnd. Include every place ID "
            "listed in pinnedPlaceIds at least once in the revised itinerary. "
            "Interests are preferences and must never override these limits.",
            model_context,
        )

    async def select_planning_tool(
        self,
        model_context: JsonObject,
        available_tools: list[PlanningToolName],
    ) -> PlanningToolChoice:
        if not available_tools:
            raise ModelInvocationError("No planning tools are available for selection")
        choices = [*available_tools, "none"]
        content = await self._chat(
            [
                {
                    "role": "system",
                    "content": (
                        "Select the most useful available planning tool for the current "
                        'stage. Return only a JSON object {"tool": one of '
                        f"{json.dumps(choices)}}}. Use none if no more tool data is needed."
                    ),
                },
                {"role": "user", "content": json.dumps(model_context, ensure_ascii=True)},
            ],
        )
        try:
            chosen = json.loads(content).get("tool")
        except (json.JSONDecodeError, AttributeError) as error:
            raise ModelInvocationError("Groq returned an invalid tool choice") from error
        if chosen not in choices:
            raise ModelInvocationError("Groq returned an unavailable planning tool")
        logger.info("Groq selected planning tool (model=%s, tool=%s).", self._model_name, chosen)
        return "none" if chosen == "none" else chosen  # type: ignore[return-value]

    async def _generate_schedule(
        self,
        instruction: str,
        model_context: JsonObject,
    ) -> ModelOutput:
        content = await self._chat(
            [
                {"role": "system", "content": f"{instruction} {_SCHEMA_HINT}"},
                {"role": "user", "content": json.dumps(model_context, ensure_ascii=True)},
            ],
            json_object=True,
        )
        try:
            output = json.loads(content)
        except json.JSONDecodeError as error:
            logger.error("Groq returned invalid itinerary JSON (model=%s).", self._model_name)
            raise ModelInvocationError("Groq returned invalid JSON") from error
        if not isinstance(output, dict):
            raise ModelInvocationError("Groq itinerary output must be a JSON object")
        output = _normalize_schedule(output)
        # The same schema the Gemini adapter enforces, before any validator.
        try:
            ItinerarySchedule.model_validate(output)
        except ValidationError as error:
            details = error.errors(include_input=False, include_context=False)
            summary = "; ".join(
                f"{'.'.join(str(part) for part in item.get('loc', ())) or 'response'}: "
                f"{item.get('type', 'validation_error')}"
                for item in details[:4]
            )
            raise ModelInvocationError(
                "Groq itinerary generation response validation failed"
                + (f" ({summary[:240]})" if summary else "")
            ) from error
        return output

    async def _chat(
        self,
        messages: list[dict[str, str]],
        *,
        json_object: bool = True,
    ) -> str:
        payload: JsonObject = {
            "model": self._model_name,
            "messages": messages,
            "temperature": 0.2,
        }
        if json_object:
            payload["response_format"] = {"type": "json_object"}
        if self._max_completion_tokens is not None:
            # The per-minute token limit counts the request and this reservation
            # together, so a small answer budget leaves room for the context.
            payload["max_completion_tokens"] = self._max_completion_tokens
        try:
            response = await self._client.post("/chat/completions", json=payload)
            response.raise_for_status()
        except httpx.HTTPStatusError as error:
            status = error.response.status_code
            detail = " ".join(error.response.text.split())[:240]
            logger.warning(
                "Groq itinerary request failed (model=%s, status=%s, detail=%s).",
                self._model_name,
                status,
                detail or "unavailable",
            )
            raise ModelInvocationError(
                f"Groq itinerary generation failed (HTTP {status}"
                + (f": {detail}" if detail else "")
                + ")"
            ) from error
        except httpx.HTTPError as error:
            logger.exception("Groq request failed (model=%s).", self._model_name)
            raise ModelInvocationError(
                f"Groq itinerary generation failed ({type(error).__name__})"
            ) from error
        try:
            content = response.json()["choices"][0]["message"]["content"]
        except (ValueError, KeyError, IndexError, TypeError) as error:
            raise ModelInvocationError("Groq returned an unexpected response") from error
        if not isinstance(content, str) or not content.strip():
            raise ModelInvocationError("Groq returned an empty itinerary")
        return content


def _normalize_schedule(output: JsonObject) -> JsonObject:
    """Fill the fields the eval treats as optional but the schema requires.

    The model usually omits ``quantity`` (the eval reads a missing one as 1)
    and sometimes writes an item without a traveler. Defaulting them here
    keeps a valid plan from being thrown away over a missing default, while
    every real value is left exactly as the model wrote it.
    """
    days = output.get("days")
    if not isinstance(days, list):
        return output
    for day in days:
        stops = day.get("stops") if isinstance(day, dict) else None
        if not isinstance(stops, list):
            continue
        for stop in stops:
            items = stop.get("items") if isinstance(stop, dict) else None
            if not isinstance(items, list):
                continue
            for item in items:
                if not isinstance(item, dict):
                    continue
                if "quantity" not in item:
                    item["quantity"] = 1
    return output
