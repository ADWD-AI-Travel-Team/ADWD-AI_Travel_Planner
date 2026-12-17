"""Live-model support for the agent CLI.

The CLI keeps its own context builder so only safe place fields and the
request's own budget limits reach the model. The model is injected, so every
test can use a fake one without a network call or an API key.
"""

from __future__ import annotations

import asyncio
import re
from collections.abc import Awaitable, Callable
from typing import Protocol

from app.agent.SchedulingGraph.contracts import JsonObject, ModelInvocationError
from app.cli.data_source import TravelData, weekday_key
from app.cli.planner import Request, Stop


class CliItineraryModel(Protocol):
    context_limit: int | None
    include_weather: bool

    async def plan(self, model_context: JsonObject) -> JsonObject: ...

    async def repair(self, model_context: JsonObject) -> JsonObject: ...

    async def aclose(self) -> None: ...


class GeminiCliModel:
    """Thin adapter over the shared Gemini itinerary model.

    Transient provider failures (a 5xx such as the 503 "high demand" answer)
    and timeouts are retried with exponential backoff; the retries happen
    inside the model call, so they do not consume the plan's tool-call or
    repair limits.
    """

    # What the context builder may send: Gemini has a large window, so every
    # candidate place goes in, weather included.
    context_limit: int | None = None
    include_weather: bool = True

    def __init__(
        self,
        inner: object,
        *,
        attempts: int = 3,
        backoff_seconds: float = 2.0,
        max_backoff_seconds: float | None = None,
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
    ) -> None:
        self._inner = inner
        self._attempts = max(1, attempts)
        self._backoff_seconds = max(0.0, backoff_seconds)
        self._max_backoff_seconds = max_backoff_seconds
        self._sleep = sleep

    @classmethod
    def from_settings(cls) -> GeminiCliModel:
        from app.agent.SchedulingGraph.gemini_provider import GeminiItineraryModel
        from app.config import get_settings

        return cls(GeminiItineraryModel.from_settings(get_settings()))

    async def plan(self, model_context: JsonObject) -> JsonObject:
        return await self._with_retry(lambda: self._inner.generate_itinerary(model_context))

    async def repair(self, model_context: JsonObject) -> JsonObject:
        return await self._with_retry(lambda: self._inner.revise_itinerary(model_context))

    async def _with_retry(self, call: Callable[[], Awaitable[object]]) -> JsonObject:
        for attempt in range(1, self._attempts + 1):
            try:
                return _as_object(await call())
            except (ModelInvocationError, TimeoutError) as error:
                if attempt == self._attempts or not _is_transient(error):
                    raise
                pause = self._backoff_seconds * 2 ** (attempt - 1)
                if self._max_backoff_seconds is not None:
                    pause = min(pause, self._max_backoff_seconds)
                await self._sleep(pause)
        raise AssertionError("unreachable")

    async def aclose(self) -> None:
        close = getattr(self._inner, "aclose", None)
        if close is not None:
            await close()


class GroqCliModel(GeminiCliModel):
    """The same retry wrapper over the Groq itinerary model."""

    # A provider's context budget is the whole request plus the answer, so a
    # big place list is cut down to fit instead of being sent whole.
    context_limit: int | None = 6
    include_weather: bool = False

    @classmethod
    def from_settings(cls) -> GroqCliModel:
        from app.agent.SchedulingGraph.groq_provider import GroqItineraryModel
        from app.config import get_settings

        # Groq's free tier is per minute, so a 429 asks to wait tens of seconds:
        # a longer backoff rides out the window instead of giving up, and the
        # cap keeps one request from spending minutes inside a 90-second limit.
        return cls(
            GroqItineraryModel.from_settings(get_settings()),
            attempts=3,
            backoff_seconds=25.0,
            max_backoff_seconds=15.0,
        )


_TRANSIENT_STATUS = re.compile(
    r"HTTP (?:429|5\d\d)|RESOURCE_EXHAUSTED|rate limit|timeout|timed out|unavailable"
    r"|json_validate_failed",
    re.IGNORECASE,
)


def _is_transient(error: Exception) -> bool:
    """A provider 429 or 5xx, an unreachable service or a timeout is worth retrying.

    A 429 is a rate or quota limit: retrying with backoff rides out a
    per-minute limit, and simply gives up (after the attempts) on a
    per-day one instead of dropping the request on the first answer. A 400
    ``json_validate_failed`` is the model failing to produce valid JSON at all,
    which another attempt often fixes.
    """
    return isinstance(error, TimeoutError) or bool(_TRANSIENT_STATUS.search(str(error)))


def _as_object(output: object) -> JsonObject:
    if not isinstance(output, dict):
        raise ModelInvocationError("The model output must be a JSON object")
    return output


def build_model_context(
    data: TravelData,
    request: Request,
    *,
    limit: int | None = None,
    current: list[Stop] | None = None,
    violations: list[JsonObject] | None = None,
    include_weather: bool = True,
) -> JsonObject:
    """The safe context for one request: no names, emails, ids or keys.

    Places are the cheapest-first candidates that match the request's
    interests, each carrying only the fields the model needs, with its opening
    hours for the requested weekdays. ``limit`` caps the number of places when
    a provider has a small token budget; by default every candidate is listed.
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
    place_ids: list[str] = []
    for place in ranked:
        if limit is not None and len(places) >= limit:
            break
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
        place_ids.append(place.place_id)
    caps = dict(request.caps)
    context: JsonObject = {
        "travelMinutesLegend": (
            "travelMinutes is {nodes, minutes}: minutes[i][j] is the motorbike "
            "time from nodes[i] to nodes[j], and null means the route is unknown."
        ),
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
        **({"weather": {day: data.weather.get(day) for day in days}} if include_weather else {}),
        "travelMinutes": _travel_minutes(data, request, place_ids),
        "hardConstraints": [
            "Budget caps are mandatory. Interests and preferences must never "
            "override an individual cap, the lowest group cap, or the group budget.",
            (
                "Before choosing an item, add up each traveler's spending so far (a "
                "stop's cost is the price of each item times its quantity, for every "
                "traveler in its 'for' list). travelerCaps holds the caps when set, and "
                "lowestGroupCapVnd applies to every traveler, including one with no cap "
                "of their own. If an item would cross a cap, choose a cheaper item at "
                "the same place or drop the stop."
            ),
            "Use only place and item ids from places.",
            "Leave at least the travel minutes between a stop's end and the next "
            "stop's start (the starting point counts as the first location), and "
            "keep every stop inside its opening hours and the requested hours.",
            "Add a safety margin: leave at least 5 extra minutes after each travel "
            "leg, so a small estimate error cannot make two stops overlap.",
            "Fewer valid stops are better than more invalid ones: drop a stop "
            "rather than break a cap, a travel gap or an opening hour.",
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
        context["repairInstructions"] = [
            "Each violation names the rule and the stop it applies to. Fix every one.",
            "For a travel-gap violation, move the later stop's start to at least "
            "the previous stop's end plus the travel minutes (plus the 5-minute "
            "margin), or move the stop later or drop it.",
            "For a cap or amount violation, replace expensive items with cheaper "
            "ones or drop stops until every member is under their cap.",
            "For an empty-day violation, add at least one stop on that date "
            "(within its opening hours and the requested hours), or move a stop "
            "from another day to it.",
            "Return the complete corrected itinerary (days and stops), not only the "
            "changed stop, and keep the stops you did not need to change.",
        ]
    return context


def _travel_minutes(data: TravelData, request: Request, place_ids: list[str]) -> JsonObject:
    """Motorbike minutes for the starting point and the offered places.

    Only pairs the matrix knows are listed, so the model never guesses a route
    it cannot rely on. The table is compressed as a node order plus a numeric
    matrix: a missing cell is an unknown route, which keeps the same meaning as
    an omitted pair while using far fewer tokens than nested objects.
    """
    nodes = [request.starting_point]
    nodes += [place_id for place_id in place_ids if place_id not in nodes]
    matrix: list[list[int | None]] = []
    for origin in nodes:
        matrix.append(
            [
                None if origin == destination else data.travel_minutes(origin, destination)
                for destination in nodes
            ]
        )
    return {"nodes": nodes, "minutes": matrix}


def to_plan_stops(output: JsonObject, *, drop_invalid: bool = False) -> list[Stop]:
    """Convert the model's days/stops JSON into the CLI's plan stops.

    With ``drop_invalid`` a malformed stop is skipped instead of failing the
    whole output, so a repair round can still fix the rest of the plan; the
    validator then reports whatever is missing (an empty day, a missing stop).
    """
    from app.cli.data_source import parse_clock

    stops: list[Stop] = []
    days = output.get("days")
    if not isinstance(days, list) or not days:
        if drop_invalid and isinstance(days, list):
            return stops
        raise ModelInvocationError("The model output has no days")
    for day in days:
        if not isinstance(day, dict):
            if drop_invalid:
                continue
            raise ModelInvocationError("The model output has an invalid day")
        date = day.get("date")
        raw_stops = day.get("stops")
        if not isinstance(date, str) or not isinstance(raw_stops, list):
            if drop_invalid:
                continue
            raise ModelInvocationError("The model output has an invalid day")
        for raw in raw_stops:
            if not isinstance(raw, dict):
                if drop_invalid:
                    continue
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
                if drop_invalid:
                    continue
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
                                if isinstance(item.get("travelerAlias"), str)
                                and item.get("travelerAlias")
                                else {}
                            ),
                            "qty": _quantity(item.get("quantity")),
                        }
                        for item in items
                        if isinstance(item, dict)
                        and isinstance(item.get("itemId"), str)
                        and item.get("itemId")
                    ],
                )
            )
    return stops


def _quantity(value: object) -> int:
    """A whole quantity in 1..99, as the eval requires; a bad value becomes 1."""
    if type(value) is int and 1 <= value <= 99:
        return value
    return 1
