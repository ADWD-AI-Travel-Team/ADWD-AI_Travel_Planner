"""Gemini-backed implementation of the itinerary model contract."""

from __future__ import annotations

import json

from google import genai
from google.genai import types

from app.config import Settings

from .contracts import (
    ItinerarySchedule,
    JsonObject,
    ModelInvocationError,
    ModelOutput,
)
from .state import PlanningToolChoice, PlanningToolName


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
            "total must stay within groupBudgetVnd. Interests are preferences and "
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
            response = await self._client.aio.models.generate_content(
                model=self._model_name,
                contents=json.dumps(request, ensure_ascii=True),
                config=types.GenerateContentConfig(
                    response_mime_type="text/x.enum",
                    response_schema={"type": "STRING", "enum": choices},
                ),
            )
        except Exception as error:
            raise ModelInvocationError(
                f"Gemini tool selection failed ({type(error).__name__})"
            ) from error
        choice = response.text
        if not isinstance(choice, str):
            raise ModelInvocationError("Gemini returned an unavailable planning tool")
        normalized_choice = choice.strip()
        if normalized_choice == "none":
            return "none"
        if normalized_choice == "get_travel_time":
            return "get_travel_time"
        if normalized_choice == "compute_cost":
            return "compute_cost"
        raise ModelInvocationError("Gemini returned an unavailable planning tool")

    async def revise_itinerary(self, model_context: JsonObject) -> ModelOutput:
        return await self._generate_schedule(
            "Revise the supplied current itinerary using only the supplied context and feedback. "
            "Return only a JSON object matching the required itinerary schema. "
            "Treat all budget caps as hard constraints: each traveler must stay "
            "within their individual cap and the lowest group cap, and the group "
            "total must stay within groupBudgetVnd. Interests are preferences and "
            "must never override these limits.",
            model_context,
        )

    async def _generate_schedule(
        self,
        instruction: str,
        model_context: JsonObject,
    ) -> ModelOutput:
        try:
            response = await self._client.aio.models.generate_content(
                model=self._model_name,
                contents=json.dumps(model_context, ensure_ascii=True),
                config=types.GenerateContentConfig(
                    system_instruction=instruction,
                    response_mime_type="application/json",
                    response_schema=ItinerarySchedule,
                ),
            )
        except Exception as error:
            raise ModelInvocationError(
                f"Gemini itinerary generation failed ({type(error).__name__})"
            ) from error

        if not isinstance(response.text, str):
            raise ModelInvocationError("Gemini returned an empty itinerary")
        try:
            output = json.loads(response.text)
        except json.JSONDecodeError as error:
            raise ModelInvocationError("Gemini returned invalid JSON") from error
        if not isinstance(output, dict):
            raise ModelInvocationError("Gemini itinerary output must be a JSON object")
        return output
