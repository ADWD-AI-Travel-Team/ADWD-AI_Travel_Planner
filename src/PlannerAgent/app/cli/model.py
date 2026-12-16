"""Live-model support for the agent CLI.

The CLI keeps its own context builder so only safe place fields and the
request's own budget limits reach the model. The model is injected, so every
test can use a fake one without a network call or an API key.
"""

from __future__ import annotations

from typing import Protocol

from app.agent.SchedulingGraph.contracts import JsonObject, ModelInvocationError
from app.cli.data_source import TravelData, weekday_key
from app.cli.planner import Request, Stop


class CliItineraryModel(Protocol):
    async def plan(self, model_context: JsonObject) -> JsonObject: ...

    async def repair(self, model_context: JsonObject) -> JsonObject: ...

    async def aclose(self) -> None: ...


class GeminiCliModel:
    """Thin adapter over the shared Gemini itinerary model."""

    def __init__(self, inner: object) -> None:
        self._inner = inner

    @classmethod
    def from_settings(cls) -> GeminiCliModel:
        from app.agent.SchedulingGraph.gemini_provider import GeminiItineraryModel
        from app.config import get_settings

        return cls(GeminiItineraryModel.from_settings(get_settings()))

    async def plan(self, model_context: JsonObject) -> JsonObject:
        return _as_object(await self._inner.generate_itinerary(model_context))

    async def repair(self, model_context: JsonObject) -> JsonObject:
        return _as_object(await self._inner.revise_itinerary(model_context))

    async def aclose(self) -> None:
        close = getattr(self._inner, "aclose", None)
        if close is not None:
            await close()


def _as_object(output: object) -> JsonObject:
    if not isinstance(output, dict):
        raise ModelInvocationError("The model output must be a JSON object")
    return output


def build_model_context(
    data: TravelData,
    request: Request,
    *,
    limit: int = 40,
    current: list[Stop] | None = None,
    violations: list[JsonObject] | None = None,
) -> JsonObject:
    """The safe context for one request: no names, emails, ids or keys.

    Places are the cheapest-first candidates that match the request's
    interests, capped at ``limit``; each carries only the fields the model
    needs, with its opening hours for the requested weekdays.
    """
    interests = {word.lower() for words in request.interests.values() for word in words}
    days = sorted(set(request.dates))
    ranked = [place for place in data.places.values() if data.is_candidate(place.place_id)]
    ranked.sort(
        key=lambda place: (
            -len(interests & {word.lower() for word in place.interests}),
            data.cheapest_item(place.place_id).price_vnd
            if data.cheapest_item(place.place_id)
            else 0,
            place.place_id,
        )
    )
    places: list[JsonObject] = []
    for place in ranked[:limit]:
        items = data.menu_by_place.get(place.place_id, [])
        places.append(
            {
                "placeId": place.place_id,
                "name": place.name,
                "category": place.category,
                "district": place.district,
                "indoorOutdoor": place.setting,
                "openingHours": {
                    weekday_key(day): [
                        [f"{start // 60:02d}:{start % 60:02d}", f"{end // 60:02d}:{end % 60:02d}"]
                        for start, end in place.hours.get(weekday_key(day), [])
                    ]
                    for day in days
                },
                "items": [
                    {
                        "itemId": item.item_id,
                        "displayName": item.name,
                        "unitPriceVnd": item.price_vnd,
                    }
                    for item in items
                ],
            }
        )
    caps = dict(request.caps)
    context: JsonObject = {
        "tripRequest": {
            "dates": request.dates,
            "hours": {"from": request.hours_from, "to": request.hours_to},
            "startingPoint": request.starting_point,
            "members": request.members,
        },
        "places": places,
        "travelerCaps": caps,
        "lowestGroupCapVnd": min(caps.values()) if caps else None,
        "groupBudgetVnd": request.group_total,
        "travelerInterests": request.interests,
        "weather": {day: data.weather.get(day) for day in days},
        "travelMinutes": _travel_minutes(data, request, places),
        "hardConstraints": [
            "Budget caps are mandatory. Interests and preferences must never "
            "override an individual cap, the lowest group cap, or the group budget.",
            "Use only place and item ids from places.",
            "Leave at least the travel minutes between a stop's end and the next "
            "stop's start (the starting point counts as the first location), and "
            "keep every stop inside its opening hours and the requested hours.",
        ],
    }
    if current is not None:
        context["currentItinerary"] = {
            "days": [
                {
                    "date": day,
                    "stops": [
                        {
                            "placeId": stop.place_id,
                            "startTime": f"{stop.start // 60:02d}:{stop.start % 60:02d}",
                            "endTime": f"{stop.end // 60:02d}:{stop.end % 60:02d}",
                            "items": stop.items,
                        }
                        for stop in current
                        if stop.date == day
                    ],
                }
                for day in days
            ]
        }
    if violations:
        context["violations"] = violations
    return context


def _travel_minutes(data: TravelData, request: Request, places: list[JsonObject]) -> JsonObject:
    """Motorbike minutes for the starting point and the offered places.

    Only pairs the matrix knows are listed, so the model never guesses a route
    it cannot rely on.
    """
    nodes = [request.starting_point]
    nodes += [str(place["placeId"]) for place in places if place.get("placeId") not in nodes]
    table: JsonObject = {}
    for origin in nodes:
        row = {
            destination: minutes
            for destination in nodes
            if origin != destination
            and (minutes := data.travel_minutes(origin, destination)) is not None
        }
        if row:
            table[origin] = row
    return table


def to_plan_stops(output: JsonObject) -> list[Stop]:
    """Convert the model's days/stops JSON into the CLI's plan stops."""
    from app.cli.data_source import parse_clock

    days = output.get("days")
    if not isinstance(days, list) or not days:
        raise ModelInvocationError("The model output has no days")
    stops: list[Stop] = []
    for day in days:
        if not isinstance(day, dict):
            raise ModelInvocationError("The model output has an invalid day")
        date = day.get("date")
        raw_stops = day.get("stops")
        if not isinstance(date, str) or not isinstance(raw_stops, list):
            raise ModelInvocationError("The model output has an invalid day")
        for raw in raw_stops:
            if not isinstance(raw, dict):
                raise ModelInvocationError("The model output has an invalid stop")
            place_id = raw.get("placeId")
            start = parse_clock(raw.get("startTime"))
            end = parse_clock(raw.get("endTime"))
            items = raw.get("items")
            if (
                not isinstance(place_id, str)
                or start is None
                or end is None
                or end <= start
                or not isinstance(items, list)
                or not items
            ):
                raise ModelInvocationError("The model output has an invalid stop")
            stops.append(
                Stop(
                    date=date,
                    place_id=place_id,
                    start=start,
                    end=end,
                    items=[
                        {
                            "item": str(item.get("itemId")),
                            **(
                                {"for": [str(item.get("travelerAlias"))]}
                                if item.get("travelerAlias")
                                else {}
                            ),
                            "qty": int(item.get("quantity", 1)),
                        }
                        for item in items
                        if isinstance(item, dict)
                    ],
                )
            )
    return stops
