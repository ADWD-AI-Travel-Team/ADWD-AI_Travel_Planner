"""Gemini-backed implementation of the itinerary model contract."""

from __future__ import annotations

import json
import logging

from google import genai
from google.genai import errors as genai_errors
from google.genai import types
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


class GeminiItineraryModel:
    def __init__(self, client: genai.Client, model_name: str) -> None:
        if not model_name:
            raise ValueError("A Gemini model name is required")
        self._client = client
        self._model_name = model_name

    @classmethod
    def from_settings(cls, settings: Settings) -> GeminiItineraryModel:
        api_key = settings.gemini_api_key
        if api_key is None or not api_key.get_secret_value():
            raise ModelInvocationError("GEMINI_API_KEY is required for itinerary generation")
        return cls(
            genai.Client(api_key=api_key.get_secret_value()),
            settings.gemini_model_name,
        )

    async def aclose(self) -> None:
        await self._client.aio.aclose()
        self._client.close()

    async def generate_itinerary(self, model_context: JsonObject) -> ModelOutput:
        return await self._generate_schedule(
            "Create an itinerary schedule using only the supplied context. "
            "Return only a JSON object matching the required itinerary schema. "
            "Treat all budget caps as hard constraints: each traveler must stay "
            "within their individual cap and the lowest group cap, and the group "
            "total must stay within groupBudgetVnd. Include every place ID listed "
            "in pinnedPlaceIds at least once in the itinerary. Interests are preferences and "
            "must never override these limits.",
            model_context,
        )

    async def select_planning_tool(
        self,
        model_context: JsonObject,
        available_tools: list[PlanningToolName],
    ) -> PlanningToolChoice:
        if not available_tools:
            raise ModelInvocationError("No planning tools are available for selection")
        request = {
            "task": (
                "Select the most useful available planning tool for the current stage. "
                "Return none if no additional tool data is needed."
            ),
            "availableTools": available_tools,
            "context": model_context,
        }
        choices = [*available_tools, "none"]
        try:
            logger.info(
                "Gemini tool selection started (model=%s, available_tools=%s).",
                self._model_name,
                ",".join(available_tools),
            )
            response = await self._client.aio.models.generate_content(
                model=self._model_name,
                contents=json.dumps(request, ensure_ascii=True),
                config=types.GenerateContentConfig(
                    response_mime_type="text/x.enum",
                    response_schema={"type": "STRING", "enum": choices},
                ),
            )
        except Exception as error:
            logger.exception(
                "Gemini tool selection failed (model=%s, error_type=%s).",
                self._model_name,
                type(error).__name__,
            )
            raise ModelInvocationError(
                f"Gemini tool selection failed ({type(error).__name__})"
            ) from error
        choice = response.text
        if not isinstance(choice, str):
            raise ModelInvocationError("Gemini returned an unavailable planning tool")
        normalized_choice = choice.strip()
        if normalized_choice == "none":
            logger.info("Gemini selected no further planning tool (model=%s).", self._model_name)
            return "none"
        if normalized_choice == "get_travel_time":
            logger.info(
                "Gemini selected planning tool (model=%s, tool=get_travel_time).",
                self._model_name,
            )
            return "get_travel_time"
        if normalized_choice == "compute_cost":
            logger.info(
                "Gemini selected planning tool (model=%s, tool=compute_cost).",
                self._model_name,
            )
            return "compute_cost"
        raise ModelInvocationError("Gemini returned an unavailable planning tool")

    async def revise_itinerary(self, model_context: JsonObject) -> ModelOutput:
        return await self._generate_schedule(
            "Revise the supplied current itinerary using only the supplied context and feedback. "
            "Return only a JSON object matching the required itinerary schema. "
            "Treat all budget caps as hard constraints: each traveler must stay "
            "within their individual cap and the lowest group cap, and the group "
            "total must stay within groupBudgetVnd. Include every place ID listed "
            "in pinnedPlaceIds at least once in the revised itinerary. "
            "Interests are preferences and "
            "must never override these limits.",
            model_context,
        )

    async def _generate_schedule(
        self,
        instruction: str,
        model_context: JsonObject,
    ) -> ModelOutput:
        try:
            logger.info("Gemini itinerary generation started (model=%s).", self._model_name)
            response = await self._client.aio.models.generate_content(
                model=self._model_name,
                contents=json.dumps(model_context, ensure_ascii=True),
                config=types.GenerateContentConfig(
                    system_instruction=instruction,
                    response_mime_type="application/json",
                    response_schema=_gemini_itinerary_schema(),
                ),
            )
        except ValidationError as error:
            details = error.errors(include_input=False, include_context=False)
            summary = "; ".join(
                f"{'.'.join(str(part) for part in item.get('loc', ())) or 'response'}: "
                f"{item.get('type', 'validation_error')} ({item.get('msg', 'invalid value')})"
                for item in details[:4]
            )
            logger.error(
                "Gemini response schema validation failed (model=%s, detail=%s).",
                self._model_name,
                summary[:300] or "unavailable",
            )
            raise ModelInvocationError(
                "Gemini itinerary generation response validation failed"
                + (f" ({summary[:240]})" if summary else "")
            ) from error
        except genai_errors.APIError as error:
            message = " ".join(str(error.message).split())[:240]
            logger.warning(
                "Gemini itinerary request failed (model=%s, status=%s, detail=%s).",
                self._model_name,
                error.code,
                message or "unavailable",
            )
            detail = f": {message}" if message else ""
            raise ModelInvocationError(
                f"Gemini itinerary generation failed (HTTP {error.code}{detail})"
            ) from error
        except Exception as error:
            logger.exception(
                "Gemini itinerary generation failed (model=%s, error_type=%s).",
                self._model_name,
                type(error).__name__,
            )
            raise ModelInvocationError(
                f"Gemini itinerary generation failed ({type(error).__name__})"
            ) from error

        if not isinstance(response.text, str):
            logger.error("Gemini returned an empty itinerary (model=%s).", self._model_name)
            raise ModelInvocationError("Gemini returned an empty itinerary")
        try:
            output = json.loads(response.text)
        except json.JSONDecodeError as error:
            logger.error(
                "Gemini returned invalid itinerary JSON (model=%s, error=%s).",
                self._model_name,
                error.msg,
            )
            raise ModelInvocationError("Gemini returned invalid JSON") from error
        if not isinstance(output, dict):
            logger.error("Gemini itinerary output was not an object (model=%s).", self._model_name)
            raise ModelInvocationError("Gemini itinerary output must be a JSON object")
        logger.info(
            "Gemini itinerary response received (model=%s, response_chars=%s).",
            self._model_name,
            len(response.text),
        )
        return output


def _gemini_itinerary_schema() -> dict[str, object]:
    supported_keys = {
        "$defs",
        "$id",
        "$ref",
        "$anchor",
        "type",
        "title",
        "description",
        "items",
        "properties",
        "required",
    }

    def normalize_schema(node: object) -> dict[str, object]:
        if not isinstance(node, dict):
            return {}
        normalized = {key: value for key, value in node.items() if key in supported_keys}
        for definition_key in ("$defs", "properties"):
            definitions = normalized.get(definition_key)
            if isinstance(definitions, dict):
                normalized[definition_key] = {
                    name: normalize_schema(definition) for name, definition in definitions.items()
                }
        items = normalized.get("items")
        if isinstance(items, dict):
            normalized["items"] = normalize_schema(items)
        return normalized

    return normalize_schema(ItinerarySchedule.model_json_schema(by_alias=True))
