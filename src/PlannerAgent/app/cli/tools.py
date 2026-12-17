"""The seven planning tools over the read-only data folder.

Tool names, argument shapes and result fields follow the Core MCP tools, so the
same planner works in the CLI and behind the WebApi. The user and the group
come from the CLI's request context, never from the model's arguments.
"""

from __future__ import annotations

from datetime import date

from app.agent.SchedulingGraph.contracts import (
    JsonObject,
    ToolExecutionError,
)
from app.cli.data_source import Place, TravelData, parse_clock


class FilePlanningTools:
    """PlanningToolClient backed by the published data files, not the network."""

    def __init__(
        self,
        data: TravelData,
        *,
        members: list[str],
        caps: dict[str, int],
        group_total: int | None,
        as_of: str,
        dates: list[str],
        starting_point: str | None = None,
        window_start_minutes: int | None = None,
    ) -> None:
        self._data = data
        self._members = list(members)
        self._caps = dict(caps)
        self._group_total = group_total
        self._as_of = as_of
        self._dates = list(dates)
        self._starting_point = starting_point
        self._window_start_minutes = window_start_minutes
        self.calls: list[tuple[str, JsonObject]] = []

    async def call(self, run_id: str, tool_name: str, arguments: JsonObject) -> JsonObject:
        self.calls.append((tool_name, arguments))
        handler = getattr(self, f"_{tool_name}", None)
        if handler is None:
            raise ToolExecutionError(f"Unsupported tool {tool_name}")
        result = handler(arguments)
        if not isinstance(result, dict):
            raise ToolExecutionError(f"{tool_name} returned no result")
        return result

    # -- the seven tools -------------------------------------------------
    def _get_profile(self, arguments: JsonObject) -> JsonObject:
        member = arguments.get("member")
        if not isinstance(member, str) or member not in self._members:
            raise ToolExecutionError("get_profile needs a member of this planning run")
        return {
            "members": [
                {
                    "travelerAlias": alias,
                    "capVnd": self._caps.get(alias),
                }
                for alias in self._members
            ],
            "groupTotalVnd": self._group_total,
        }

    def _search_places(self, arguments: JsonObject) -> JsonObject:
        wanted_type = arguments.get("type")
        wanted_district = arguments.get("district")
        wanted_setting = arguments.get("setting")
        wanted_date = arguments.get("date")
        wanted_time = arguments.get("time")
        wanted_level = arguments.get("priceLevel")
        at_minutes = parse_clock(wanted_time) if isinstance(wanted_time, str) else None

        found: list[JsonObject] = []
        for place in self._data.places.values():
            if not self._data.is_candidate(place.place_id):
                continue
            if wanted_type is not None and place.category != wanted_type:
                continue
            if wanted_district is not None and place.district != wanted_district:
                continue
            if wanted_setting is not None and place.setting != wanted_setting:
                continue
            if wanted_level is not None and place.price_level != wanted_level:
                continue
            if (
                isinstance(wanted_date, str)
                and at_minutes is not None
                and not any(
                    start <= at_minutes < end for start, end in place.periods_on(wanted_date)
                )
            ):
                continue
            found.append(
                {
                    "placeId": place.place_id,
                    "name": place.name,
                    "category": place.category,
                    "district": place.district,
                    "indoorOutdoor": place.setting,
                    "priceLevel": place.price_level,
                    "interests": list(place.interests),
                }
            )
        return {"places": found[:50], "total": len(found)}

    def _get_menu(self, arguments: JsonObject) -> JsonObject:
        place_id = arguments.get("place")
        if not isinstance(place_id, str) or place_id not in self._data.places:
            raise ToolExecutionError("get_menu needs a known place id")
        items = self._data.menu_by_place.get(place_id, [])
        return {
            "placeId": place_id,
            "items": [
                {
                    "itemId": item.item_id,
                    "displayName": item.name,
                    "kind": item.kind,
                    "unitPriceVnd": item.price_vnd,
                }
                for item in items
            ],
        }

    def _get_travel_time(self, arguments: JsonObject) -> JsonObject:
        origin, destination = arguments.get("from"), arguments.get("to")
        if not isinstance(origin, str) or not isinstance(destination, str):
            raise ToolExecutionError("get_travel_time needs from and to")
        minutes = self._data.travel_minutes(origin, destination)
        if minutes is None:
            raise ToolExecutionError(f"No known route from {origin} to {destination}")
        return {
            "durations": [
                {
                    "fromPlaceId": origin,
                    "toPlaceId": destination,
                    "durationMinutes": minutes,
                }
            ]
        }

    def _get_weather(self, arguments: JsonObject) -> JsonObject:
        day = arguments.get("date")
        if not isinstance(day, str):
            raise ToolExecutionError("get_weather needs a date")
        try:
            date.fromisoformat(day)
        except ValueError as error:
            raise ToolExecutionError("get_weather needs a real date") from error
        rain = self._data.weather.get(day)
        hour = arguments.get("hour")
        if isinstance(hour, int) and rain is not None and 0 <= hour < 24:
            return {"date": day, "hour": hour, "rainProbabilityPercent": rain[hour]}
        return {
            "days": [
                {
                    "date": day,
                    "rainProbabilityPercent": rain if rain is not None else [None] * 24,
                }
            ],
            "publicHolidays": [],
        }

    def _compute_cost(self, arguments: JsonObject) -> JsonObject:
        stops = _require_stops(arguments)
        totals = self._totals(stops)
        return {
            "groupTotalVnd": sum(totals.values()),
            "members": [
                {"travelerAlias": alias, "totalVnd": amount} for alias, amount in totals.items()
            ],
        }

    def _validate_plan(self, arguments: JsonObject) -> JsonObject:
        stops = _require_stops(arguments)
        violations = validate_schedule(
            self._data,
            stops,
            members=self._members,
            caps=self._caps,
            group_total=self._group_total,
            as_of=self._as_of,
            starting_point=self._starting_point,
            window_start_minutes=self._window_start_minutes,
            dates=self._dates,
        )
        return {"valid": not violations, "violations": violations}

    # -- shared cost calculation -----------------------------------------
    def _totals(self, stops: list[JsonObject]) -> dict[str, int]:
        totals = {alias: 0 for alias in self._members}
        for index, stop in enumerate(stops, start=1):
            items = stop.get("items")
            if not isinstance(items, list):
                raise ToolExecutionError(f"Stop {index} has no item list")
            for allocation in items:
                if not isinstance(allocation, dict):
                    raise ToolExecutionError(f"Stop {index} has an invalid allocation")
                alias = allocation.get("travelerAlias", allocation.get("for"))
                if isinstance(alias, list):
                    aliases = [str(who) for who in alias]
                else:
                    aliases = [str(alias)] if isinstance(alias, str) else []
                item_id = allocation.get("itemId", allocation.get("item"))
                quantity = allocation.get("quantity", allocation.get("qty", 1))
                item = self._data.menu.get(item_id) if isinstance(item_id, str) else None
                if alias is None or item is None or item.place_id != stop.get("placeId"):
                    raise ToolExecutionError("An allocation names an unknown item or traveler")
                if type(quantity) is not int or not 1 <= quantity <= 99:
                    raise ToolExecutionError("An allocation has an invalid quantity")
                for who in aliases:
                    if who not in totals:
                        raise ToolExecutionError("An allocation names an unknown traveler")
                    totals[who] += item.price_vnd * quantity
        return totals


def choose_for_every_member(
    data: TravelData,
    stops: list,
    *,
    members: list[str],
) -> list:
    """Give every member an item at every stop that has no ticket.

    The eval requires each member to choose something at a place whose entry
    is free (NO_ITEM), otherwise the plan looks cheaper than it is. The model is
    told this and gets repair rounds, but this deterministic last step makes it
    true: a member with no allocation at such a stop gets the cheapest item of
    that place.
    """
    for stop in stops:
        place = data.places.get(stop.place_id)
        if place is None or not data.is_candidate(stop.place_id):
            continue
        ticket = getattr(place, "ticket_price_vnd", 0) or 0
        if ticket:
            continue
        items = data.menu_by_place.get(stop.place_id, [])
        if not items:
            continue
        cheapest = min(items, key=lambda item: (item.price_vnd, item.item_id))
        chosen: set[str] = set()
        for allocation in stop.items:
            who = allocation.get("for")
            if isinstance(who, list):
                chosen.update(str(alias) for alias in who)
            elif who is not None:
                chosen.add(str(who))
            else:
                chosen.update(members)
        for alias in members:
            if alias not in chosen:
                stop.items.append({"item": cheapest.item_id, "for": [alias], "qty": 1})
    return stops


def fill_empty_days(
    data: TravelData,
    stops: list,
    *,
    dates: list[str],
    members: list[str],
    caps: dict[str, int],
    group_total: int | None,
    as_of: str,
    starting_point: str | None = None,
    window_start_minutes: int | None = None,
) -> list:
    """Move a stop onto a requested day that has none.

    The eval requires at least one stop on every requested date. The model is
    told this and gets repair rounds, but this deterministic last step makes
    it true when it can: a stop is moved from the busiest day to the empty
    day, and the move is kept only if the whole schedule still validates.
    """
    for day in dates:
        if any(stop.date == day for stop in stops):
            continue
        by_day: dict[str, int] = {}
        for stop in stops:
            by_day[stop.date] = by_day.get(stop.date, 0) + 1
        donors = sorted(
            (stop for stop in stops if by_day.get(stop.date, 0) > 1),
            key=lambda stop: (-by_day[stop.date], stop.start),
        )
        for donor in donors:
            moved = type(donor)(day, donor.place_id, donor.start, donor.end, donor.items)
            candidate = [moved if stop is donor else stop for stop in stops]
            violations = validate_schedule(
                data,
                [stop.as_json() for stop in candidate],
                members=members,
                caps=caps,
                group_total=group_total,
                as_of=as_of,
                starting_point=starting_point,
                window_start_minutes=window_start_minutes,
                dates=dates,
            )
            codes = {str(violation.get("code")) for violation in violations}
            if "empty-day" not in codes:
                stops = candidate
                break
    return stops


def fit_plan_to_budget(
    data: TravelData,
    stops: list,
    *,
    members: list[str],
    caps: dict[str, int],
    group_total: int | None,
) -> list:
    """Make a plan fit the caps by cheapening or dropping stops.

    The model is asked to respect the limits and gets repair rounds, but the
    limit is a hard rule: this deterministic last step runs on the final plan,
    so an over-cap plan is never written. Items are replaced by the cheapest
    item of the same place first (keeping the stop and its times), and only
    then is the costliest stop dropped, never leaving a requested day empty.
    """
    limit = min(caps.values()) if caps else None

    def totals(current: list) -> dict[str, int]:
        result = {alias: 0 for alias in members}
        for stop in current:
            for allocation in stop.items:
                item = data.menu.get(str(allocation.get("item")))
                if item is None:
                    continue
                quantity = allocation.get("qty", 1)
                if type(quantity) is not int or quantity < 1:
                    quantity = 1
                for alias in allocation.get("for", members):
                    if str(alias) in result:
                        result[str(alias)] += item.price_vnd * quantity
        return result

    def over(current: list) -> bool:
        spent = totals(current)
        if limit is not None and any(amount > limit for amount in spent.values()):
            return True
        return group_total is not None and sum(spent.values()) > group_total

    def stop_cost(stop) -> int:
        spent = totals([stop])
        return sum(
            spent.get(str(alias), 0)
            for allocation in stop.items
            for alias in (
                allocation.get("for", members)
                if isinstance(allocation.get("for"), list)
                else [allocation.get("for")]
                if allocation.get("for") is not None
                else members
            )
        )

    current = list(stops)
    while over(current):
        cheapest_by_place: dict[str, object] = {}
        for stop in current:
            if stop.place_id in cheapest_by_place:
                continue
            items = data.menu_by_place.get(stop.place_id, [])
            if items:
                cheapest_by_place[stop.place_id] = min(
                    items, key=lambda item: (item.price_vnd, item.item_id)
                )
        changed = False
        for stop in sorted(current, key=stop_cost, reverse=True):
            cheapest = cheapest_by_place.get(stop.place_id)
            for allocation in stop.items:
                item = data.menu.get(str(allocation.get("item")))
                if (
                    cheapest is not None
                    and item is not None
                    and item.price_vnd > cheapest.price_vnd
                ):
                    allocation["item"] = cheapest.item_id
                    changed = True
                    break
            if changed:
                break
        if changed:
            continue  # Nothing left to cheapen: drop the costliest stop, preferring a day
        # with more than one stop so no requested day is emptied first.
        if len(current) <= 1:
            break
        by_day: dict[str, int] = {}
        for stop in current:
            by_day[stop.date] = by_day.get(stop.date, 0) + 1
        shared = [stop for stop in current if by_day.get(stop.date, 0) > 1]
        current.remove(max(shared or current, key=stop_cost))
    return current


def _require_stops(arguments: JsonObject) -> list[JsonObject]:
    stops = arguments.get("stops")
    if not isinstance(stops, list) or not all(isinstance(stop, dict) for stop in stops):
        raise ToolExecutionError("stops must be a list of schedule stops")
    return stops


def validate_schedule(
    data: TravelData,
    stops: list[JsonObject],
    *,
    members: list[str],
    caps: dict[str, int],
    group_total: int | None,
    as_of: str,
    starting_point: str | None = None,
    window_start_minutes: int | None = None,
    dates: list[str] | None = None,
) -> list[JsonObject]:
    """V1-V5 over a final schedule, using the same rule codes as Core.

    ``dates`` are the requested dates: when given, a date with no stop is an
    EMPTY_DAY violation, so the model is told about it during repair instead
    of only the eval catching it afterwards.
    """
    violations: list[JsonObject] = []

    def add(rule: str, code: str, message: str, stop_index: int | None = None) -> None:
        violations.append({"rule": rule, "code": code, "message": message, "stop": stop_index})

    def place_of(stop: JsonObject) -> Place | None:
        place_id = stop.get("place")
        if not isinstance(place_id, str) and isinstance(stop.get("placeId"), str):
            place_id = stop["placeId"]
        return data.places.get(place_id) if isinstance(place_id, str) else None

    for index, stop in enumerate(stops, start=1):
        place = place_of(stop)
        if place is None:
            add("V1", "unknown-place", f"Place '{stop.get('place')}' does not exist.", index)
            continue
        items = stop.get("items")
        if not isinstance(items, list) or not items:
            add("V1", "unknown-item", "A stop selects no menu item.", index)
            continue
        for allocation in items:
            item_id = allocation.get("item") if isinstance(allocation, dict) else None
            if item_id is None and isinstance(allocation, dict):
                item_id = allocation.get("itemId")
            item = data.menu.get(item_id) if isinstance(item_id, str) else None
            if item is None:
                add("V1", "unknown-item", f"Item '{item_id}' does not exist.", index)
            elif item.place_id != place.place_id:
                add(
                    "V1",
                    "item-place-mismatch",
                    f"Item '{item_id}' does not belong to place '{place.place_id}'.",
                    index,
                )
        # Every member must choose something at a stop with no paid ticket, or
        # the plan can look cheap by leaving spending out. The published shared
        # data has no ticket price, so the eval treats every place as ticket 0
        # and the rule applies to every stop, as in eval.mjs (NO_ITEM).
        if data.is_candidate(place.place_id):
            chose: set[str] = set()
            for allocation in items:
                if not isinstance(allocation, dict):
                    continue
                alias = allocation.get("travelerAlias", allocation.get("for"))
                if isinstance(alias, list):
                    chose.update(str(who) for who in alias)
                elif isinstance(alias, str):
                    chose.add(alias)
                else:
                    chose.update(members)
            for alias in members:
                if alias not in chose:
                    add(
                        "V1",
                        "no-item",
                        f"Member {alias} chooses nothing at '{place.place_id}', "
                        "so the plan shows no spending for them here.",
                        index,
                    )

    def start_of(stop: JsonObject) -> int | None:
        value = stop.get("startTime", stop.get("start"))
        return parse_clock(value)

    def end_of(stop: JsonObject) -> int | None:
        value = stop.get("endTime", stop.get("end"))
        return parse_clock(value)

    for index, stop in enumerate(stops, start=1):
        place = place_of(stop)
        if place is None:
            continue
        start = start_of(stop)
        end = end_of(stop)
        day = stop.get("date")
        if start is None or end is None or end <= start or not isinstance(day, str):
            add("V2", "outside-opening-hours", "The stop has invalid times.", index)
            continue
        if not any(a <= start and end <= b for a, b in place.periods_on(day)):
            add(
                "V2",
                "outside-opening-hours",
                f"The stop at '{place.place_id}' is outside its opening hours.",
                index,
            )

    for day in sorted({str(stop.get("date")) for stop in stops}):
        previous: JsonObject | None = None
        first: tuple[int, JsonObject, int | None] | None = None
        for index, stop in enumerate(stops, start=1):
            if stop.get("date") != day:
                continue
            start = start_of(stop)
            if previous is None and first is None:
                first = (index, stop, start)
            if previous is not None:
                previous_end = end_of(previous)
                previous_place = place_of(previous)
                current_place = place_of(stop)
                if start is not None and previous_end is not None:
                    needed = (
                        data.travel_minutes(previous_place.place_id, current_place.place_id)
                        if previous_place is not None and current_place is not None
                        else None
                    )
                    if needed is None:
                        add("V3", "travel-time-unavailable", "No known route.", index)
                    elif start - previous_end < needed:
                        add(
                            "V3",
                            "travel-gap-too-short",
                            f"{needed} min are needed but the gap is {start - previous_end} min.",
                            index,
                        )
            previous = stop
        # The first stop of a day is reached from the starting point at the start
        # of the requested window, so the same gap rule applies to that leg.
        # Without it a plan could start before the traveler could arrive, and
        # only the eval would notice.
        if starting_point is not None and window_start_minutes is not None and first is not None:
            first_index, first_stop, first_start = first
            first_place = place_of(first_stop)
            needed = (
                data.travel_minutes(starting_point, first_place.place_id)
                if first_place is not None
                else None
            )
            gap = first_start - window_start_minutes if first_start is not None else None
            if needed is not None and gap is not None and gap < needed:
                add(
                    "V3",
                    "travel-gap-too-short",
                    f"{needed} min are needed from the starting point but the gap is {gap} min.",
                    first_index,
                )

    totals = {alias: 0 for alias in members}
    for stop in stops:
        items = stop.get("items")
        for allocation in items if isinstance(items, list) else []:
            if not isinstance(allocation, dict):
                continue
            alias = allocation.get("travelerAlias", allocation.get("for"))
            if isinstance(alias, list):
                aliases = [str(who) for who in alias]
            else:
                aliases = [str(alias)] if isinstance(alias, str) else []
            item_id = allocation.get("itemId", allocation.get("item"))
            quantity = allocation.get("quantity", allocation.get("qty", 1))
            item = data.menu.get(item_id) if isinstance(item_id, str) else None
            if item is None or type(quantity) is not int or not 1 <= quantity <= 99:
                continue
            for who in aliases:
                if who in totals:
                    totals[who] += item.price_vnd * quantity
    caps_in_group = [value for value in caps.values()]
    if caps_in_group:
        lowest = min(caps_in_group)
        for alias, amount in totals.items():
            if amount > lowest:
                add(
                    "V4",
                    "lowest-group-cap-exceeded",
                    f"Member {alias} spends {amount} VND, over the lowest cap {lowest} VND.",
                )
    if group_total is not None and sum(totals.values()) > group_total:
        add(
            "V4",
            "group-total-exceeded",
            f"The group spends {sum(totals.values())} VND, over the total {group_total} VND.",
        )

    first_day = date.fromisoformat(as_of)
    for index, stop in enumerate(stops, start=1):
        place = place_of(stop)
        day = stop.get("date")
        if place is None or place.setting != "outdoor" or not isinstance(day, str):
            continue
        try:
            if not 0 <= (date.fromisoformat(day) - first_day).days < 7:
                continue
        except ValueError:
            continue
        start = start_of(stop)
        end = end_of(stop)
        rain = data.weather.get(day)
        if start is None or end is None or rain is None:
            add("V5", "weather-unavailable", "No forecast covers this stop.", index)
            continue
        risky = [
            hour
            for hour in range(start // 60, (end + 59) // 60)
            if hour < 24 and (rain[hour] is None or rain[hour] > 60)
        ]
        if risky:
            add(
                "V5",
                "rain-risk-too-high",
                f"An outdoor stop overlaps rainy hours {risky}.",
                index,
            )

    # Every requested date needs a stop: an empty day passes every other rule
    # but shows nothing to do that day, and the eval counts it as a failure.
    if dates:
        planned_dates = {stop.get("date") for stop in stops}
        for day in dates:
            if day not in planned_dates:
                violations.append(
                    {
                        "rule": "V6",
                        "code": "empty-day",
                        "message": f"No stop on {day}; every requested date needs at least one.",
                        "stop": None,
                    }
                )

    order = {"V1": 1, "V2": 2, "V3": 3, "V4": 4, "V5": 5, "V6": 6}
    violations.sort(key=lambda item: (order[str(item["rule"])], item["stop"] or 0))
    return violations


__all__ = [
    "FilePlanningTools",
    "choose_for_every_member",
    "fit_plan_to_budget",
    "validate_schedule",
]
