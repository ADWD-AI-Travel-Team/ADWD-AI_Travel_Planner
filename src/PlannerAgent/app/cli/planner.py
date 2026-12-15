"""Deterministic itinerary builder used by the agent CLI.

The builder plays the part of the model's proposal: it chooses places and
times, while every cost and every rule check stays in the tool layer
(compute_cost and validate_plan). All inputs come from the data folder and the
requests file, so the same request always gives the same plan.
"""

from __future__ import annotations

import unicodedata
from dataclasses import dataclass

from app.cli.data_source import Place, TravelData, format_clock, parse_clock, weekday_key

MAX_STOPS_PER_DAY = 12
DEFAULT_DURATION_MIN = 60
TRAVEL_BUFFER_MIN = 0


@dataclass(frozen=True)
class Request:
    request_id: str
    as_of: str
    dates: list[str]
    hours_from: str
    hours_to: str
    starting_point: str
    members: list[str]
    caps: dict[str, int]
    group_total: int | None
    individual_amount: int | None
    interests: dict[str, list[str]]


def normalize(text: str) -> str:
    decomposed = unicodedata.normalize("NFD", text.casefold())
    return "".join(char for char in decomposed if unicodedata.category(char) != "Mn")


def parse_request(line: object, line_number: int) -> Request:
    if not isinstance(line, dict):
        raise ValueError(f"request line {line_number} is not a JSON object")
    request_id = line.get("id")
    as_of = line.get("asOf")
    dates = line.get("dates")
    hours = line.get("hours")
    starting_point = line.get("startingPoint")
    budget = line.get("budget")
    interests = line.get("interests", {})
    if not isinstance(request_id, str) or not request_id:
        raise ValueError(f"request line {line_number} has no id")
    if not isinstance(as_of, str):
        raise ValueError(f"{request_id}: asOf must be a date")
    if not isinstance(dates, list) or not dates or not all(isinstance(day, str) for day in dates):
        raise ValueError(f"{request_id}: dates must be a non-empty list")
    if (
        not isinstance(hours, dict)
        or parse_clock(hours.get("from")) is None
        or parse_clock(hours.get("to")) is None
        or parse_clock(hours["from"]) >= parse_clock(hours["to"])
    ):
        raise ValueError(f"{request_id}: hours must have from before to")
    if not isinstance(starting_point, str):
        raise ValueError(f"{request_id}: startingPoint must be a place id")
    if not isinstance(budget, dict):
        raise ValueError(f"{request_id}: budget must be an object")

    members: list[str]
    caps: dict[str, int] = {}
    group_total: int | None = None
    individual_amount: int | None = None
    if budget.get("kind") == "individual":
        amount = budget.get("amount")
        if type(amount) is not int or amount < 0:
            raise ValueError(f"{request_id}: an individual budget needs an amount")
        individual_amount = amount
        members = ["me"]
    elif budget.get("kind") == "group":
        total = budget.get("total")
        raw_members = budget.get("members")
        if type(total) is not int or total < 0 or not isinstance(raw_members, list):
            raise ValueError(f"{request_id}: a group budget needs a total and members")
        group_total = total
        members = []
        for member in raw_members:
            if not isinstance(member, dict) or not isinstance(member.get("id"), str):
                raise ValueError(f"{request_id}: each member needs an id")
            members.append(member["id"])
            if type(member.get("cap")) is int:
                caps[member["id"]] = member["cap"]
        if len(set(members)) != len(members):
            raise ValueError(f"{request_id}: member ids must differ")
    else:
        raise ValueError(f"{request_id}: budget kind must be individual or group")
    if not isinstance(interests, dict):
        raise ValueError(f"{request_id}: interests must be an object")

    return Request(
        request_id=request_id,
        as_of=as_of,
        dates=list(dates),
        hours_from=hours["from"],
        hours_to=hours["to"],
        starting_point=starting_point,
        members=members,
        caps=caps,
        group_total=group_total,
        individual_amount=individual_amount,
        interests={
            str(alias): [str(item) for item in values]
            for alias, values in interests.items()
            if isinstance(values, list)
        },
    )


def monthly_limit(request: Request) -> int | None:
    """The tightest amount one member may spend, as the eval reads it."""
    if request.individual_amount is not None:
        return request.individual_amount
    caps = [value for value in request.caps.values()]
    return min(caps) if caps else None


def interest_score(place: Place, request: Request) -> int:
    wanted = {normalize(item) for values in request.interests.values() for item in values}
    facets = {normalize(place.category), *(normalize(item) for item in place.interests)}
    return len(wanted & facets)


@dataclass
class Stop:
    date: str
    place_id: str
    start: int
    end: int
    items: list[dict[str, object]]

    def as_json(self) -> dict[str, object]:
        return {
            "date": self.date,
            "place": self.place_id,
            "start": format_clock(self.start),
            "end": format_clock(self.end),
            "items": self.items,
        }


def build_plan(
    data: TravelData,
    request: Request,
    *,
    window_start: int,
    window_end: int,
    day_start: int,
    day_end: int,
    avoid: set[str] | frozenset[str] = frozenset(),
) -> list[Stop]:
    """Choose stops day by day, never over the member limit or the group total.

    ``avoid`` holds the places of a rejected earlier attempt: they are kept
    only when nothing else fits, so a repair round actually changes the plan.
    """
    member_limit = monthly_limit(request)
    remaining_total = request.group_total
    stops: list[Stop] = []
    per_member_spend = 0
    used_places: set[str] = set()
    for day in request.dates:
        cursor = max(day_start, window_start)
        previous_place = request.starting_point
        for _ in range(MAX_STOPS_PER_DAY):
            choice = _next_stop(
                data,
                request,
                day=day,
                cursor=cursor,
                previous_place=previous_place,
                member_limit=member_limit,
                per_member_spend=per_member_spend,
                remaining_total=remaining_total,
                day_end=day_end,
                excluded=used_places,
                avoid=avoid,
            )
            if choice is None:
                break
            place, start, end, items, cost = choice
            stops.append(Stop(day, place.place_id, start, end, items))
            used_places.add(place.place_id)
            per_member_spend += cost
            if remaining_total is not None:
                remaining_total -= cost * len(request.members)
            cursor = end
            previous_place = place.place_id
    return stops


def _next_stop(
    data: TravelData,
    request: Request,
    *,
    day: str,
    cursor: int,
    previous_place: str,
    member_limit: int | None,
    per_member_spend: int,
    remaining_total: int | None,
    day_end: int,
    excluded: set[str],
    avoid: set[str] | frozenset[str] = frozenset(),
) -> tuple[Place, int, int, list[dict[str, object]], int] | None:
    best: tuple[Place, int, int, list[dict[str, object]], int] | None = None
    best_key: tuple[int, int, int] | None = None
    for place in data.places.values():
        if place.place_id in excluded:
            continue
        if not data.is_candidate(place.place_id):
            continue
        items = data.menu_by_place.get(place.place_id, [])
        cheapest = min(items, key=lambda item: (item.price_vnd, item.item_id))
        cost = cheapest.price_vnd * len(request.members)
        if member_limit is not None and per_member_spend + cheapest.price_vnd > member_limit:
            continue
        if remaining_total is not None and cost > remaining_total:
            continue
        duration = place.typical_duration_min or DEFAULT_DURATION_MIN
        travel = data.travel_minutes(previous_place, place.place_id)
        if travel is None:
            continue
        start = cursor + travel
        for open_start, open_end in place.periods_on(day):
            candidate_start = max(start, open_start)
            candidate_end = candidate_start + duration
            if candidate_end > open_end or candidate_end > day_end:
                continue
            if _rain_risk(data, request, day, place, candidate_start, candidate_end):
                continue
            score = interest_score(place, request) - (100 if place.place_id in avoid else 0)
            key = (score, -travel, -candidate_start)
            if best_key is None or key > best_key:
                best_key = key
                best = (
                    place,
                    candidate_start,
                    candidate_end,
                    [{"item": cheapest.item_id, "for": list(request.members)}],
                    cost,
                )
            break
    return best


def _rain_risk(
    data: TravelData,
    request: Request,
    day: str,
    place: Place,
    start: int,
    end: int,
) -> bool:
    if place.setting != "outdoor":
        return False
    from datetime import date

    if not 0 <= (date.fromisoformat(day) - date.fromisoformat(request.as_of)).days < 7:
        return False
    rain = data.weather.get(day)
    if rain is None:
        return True
    return any(
        rain[hour] is None or rain[hour] > 60
        for hour in range(start // 60, (end + 59) // 60)
        if hour < 24
    )


__all__ = [
    "Request",
    "Stop",
    "build_plan",
    "interest_score",
    "monthly_limit",
    "normalize",
    "parse_request",
    "weekday_key",
]
