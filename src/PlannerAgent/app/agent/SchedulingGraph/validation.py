"""Input and itinerary validation for Graph 2."""

from __future__ import annotations

from collections.abc import Mapping
from datetime import date
from datetime import time as local_time
from typing import cast

from pydantic import ValidationError

from .contracts import (
    ContextLoadError,
    ItinerarySchedule,
    JsonObject,
    RunContext,
)
from .state import AgentState


def _plain_dict(value: object, description: str) -> JsonObject:
    if not isinstance(value, Mapping):
        raise ContextLoadError(f"{description} must be a JSON object")
    return dict(value)


def _validate_run_context(value: object) -> RunContext:
    if not isinstance(value, RunContext):
        raise ContextLoadError("Run-context adapter returned an invalid result")
    if not value.confirmed_context_ref:
        raise ContextLoadError("Run context has no confirmed-context reference")
    if not isinstance(value.trip_request, dict):
        raise ContextLoadError("Run context has no valid trip request")
    if (
        not value.traveler_aliases
        or any(not isinstance(alias, str) or not alias for alias in value.traveler_aliases)
        or len(set(value.traveler_aliases)) != len(value.traveler_aliases)
    ):
        raise ContextLoadError("Run context has invalid traveler aliases")
    if set(value.member_caps) != set(value.traveler_aliases):
        raise ContextLoadError("Run context caps do not match traveler aliases")
    if any(type(cap) is not int or cap < 0 for cap in value.member_caps.values()):
        raise ContextLoadError("Run context has invalid member caps")
    if type(value.group_budget) is not int or value.group_budget < 0:
        raise ContextLoadError("Run context has an invalid group budget")
    counters = (value.tool_calls, value.repair_rounds, value.active_execution_ms)
    if any(type(counter) is not int or counter < 0 for counter in counters):
        raise ContextLoadError("Run context has invalid execution counters")
    return value


def _validate_confirmed_context(
    context: JsonObject,
    run_id: str,
) -> tuple[list[JsonObject], list[str], list[str]]:
    context_run_id = context.get("runId")
    status = context.get("status")
    candidates_value = context.get("candidates")
    confirmation_value = context.get("confirmation")

    if context_run_id != run_id or status != "candidates_confirmed":
        raise ContextLoadError("Confirmed context does not match this run")
    if not isinstance(candidates_value, list) or not isinstance(confirmation_value, dict):
        raise ContextLoadError("Confirmed context is missing candidates or confirmation")

    candidates = [_plain_dict(candidate, "Candidate") for candidate in candidates_value]
    candidate_ids = {
        candidate.get("placeId")
        for candidate in candidates
        if isinstance(candidate.get("placeId"), str)
    }
    if len(candidate_ids) != len(candidates):
        raise ContextLoadError("Confirmed context contains invalid candidate IDs")

    selected_value = confirmation_value.get("selectedPlaceIds")
    pinned_value = confirmation_value.get("pinnedPlaceIds")
    if (
        not isinstance(selected_value, list)
        or not selected_value
        or len(selected_value) > 12
        or any(not isinstance(place_id, str) for place_id in selected_value)
        or len(set(selected_value)) != len(selected_value)
        or not set(selected_value).issubset(candidate_ids)
    ):
        raise ContextLoadError("Confirmed selection is invalid")
    if (
        not isinstance(pinned_value, list)
        or any(not isinstance(place_id, str) for place_id in pinned_value)
        or len(set(pinned_value)) != len(pinned_value)
        or not set(pinned_value).issubset(set(selected_value))
    ):
        raise ContextLoadError("Pinned selection is invalid")

    selected_candidates = [
        candidate for candidate in candidates if candidate.get("placeId") in set(selected_value)
    ]
    return selected_candidates, list(selected_value), list(pinned_value)


def _confirmed_selection(
    state: AgentState,
) -> tuple[list[JsonObject], list[str], list[str]]:
    context = state.get("confirmed_context")
    run_id = state.get("run_id")
    if not isinstance(context, dict) or not isinstance(run_id, str):
        raise ContextLoadError("Validated run context is missing")
    return _validate_confirmed_context(context, run_id)


def _model_safe_places(candidates: list[JsonObject]) -> list[JsonObject]:
    allowed_fields = {
        "placeId",
        "name",
        "category",
        "district",
        "priceLevel",
        "openingHours",
        "indoorOutdoor",
        "items",
    }
    allowed_item_fields = {"itemId", "displayName", "unitPriceVnd"}
    places: list[JsonObject] = []
    for candidate in candidates:
        place = {key: value for key, value in candidate.items() if key in allowed_fields}
        items = candidate.get("items")
        if not isinstance(items, list):
            raise ContextLoadError("Confirmed candidate has no validated menu items")
        place["items"] = [
            {
                key: value
                for key, value in _plain_dict(item, "Menu item").items()
                if key in allowed_item_fields
            }
            for item in items
        ]
        places.append(place)
    return places


def _menu_items_by_place(candidates: list[JsonObject]) -> dict[str, set[str]]:
    items_by_place: dict[str, set[str]] = {}
    for candidate in candidates:
        place_id = candidate.get("placeId")
        items = candidate.get("items")
        if not isinstance(place_id, str) or not isinstance(items, list):
            continue
        place_item_ids: set[str] = set()
        for item_value in items:
            if not isinstance(item_value, Mapping):
                continue
            item_id = item_value.get("itemId")
            if isinstance(item_id, str):
                place_item_ids.add(item_id)
        items_by_place[place_id] = place_item_ids
    return items_by_place


def _requested_dates(trip_request: JsonObject) -> list[str]:
    dates_value = trip_request.get("dates")
    if (
        isinstance(dates_value, list)
        and dates_value
        and all(isinstance(item, str) for item in dates_value)
    ):
        dates = cast(list[str], dates_value)
    else:
        start = trip_request.get("startDate")
        end = trip_request.get("endDate")
        if not isinstance(start, str) or not isinstance(end, str):
            raise ContextLoadError("Trip request is missing its dates")
        try:
            first = date.fromisoformat(start)
            last = date.fromisoformat(end)
        except ValueError as error:
            raise ContextLoadError("Trip request contains invalid dates") from error
        day_count = (last - first).days
        if day_count < 0 or day_count > 6:
            raise ContextLoadError("Trip request date range must contain 1 to 7 days")
        dates = [
            date.fromordinal(first.toordinal() + offset).isoformat()
            for offset in range(day_count + 1)
        ]

    try:
        parsed_dates = [date.fromisoformat(item) for item in dates]
    except ValueError as error:
        raise ContextLoadError("Trip request contains invalid dates") from error
    if (
        len(dates) > 7
        or len(set(dates)) != len(dates)
        or any(
            (parsed_dates[index] - parsed_dates[index - 1]).days != 1
            for index in range(1, len(dates))
        )
    ):
        raise ContextLoadError("Trip request dates must be contiguous and limited to 7")
    return dates


def _validate_schedule(
    output: object,
    state: AgentState,
) -> tuple[JsonObject | None, list[str]]:
    try:
        if isinstance(output, str):
            schedule = ItinerarySchedule.model_validate_json(output)
        else:
            schedule = ItinerarySchedule.model_validate(output)
    except ValidationError as error:
        details = error.errors(include_input=False, include_context=False)
        return None, [
            f"{'.'.join(str(part) for part in item.get('loc', ())) or 'response'}: "
            f"{item.get('type', 'validation_error')} ({item.get('msg', 'invalid value')})"
            for item in details[:12]
        ]

    trip_request = state.get("trip_request")
    if not isinstance(trip_request, dict):
        return None, ["Validated run context is missing"]

    candidates, selected_ids, pinned_ids = _confirmed_selection(state)
    requested_dates = _requested_dates(trip_request)
    schedule_data = schedule.model_dump(mode="json", by_alias=True)
    schedule_dates = [day["date"] for day in schedule_data["days"]]
    if schedule_dates != requested_dates:
        return None, ["Schedule dates must match all requested trip dates in order"]

    selected_ids = set(selected_ids)
    pinned_ids = set(pinned_ids)
    aliases = set(state.get("traveler_aliases", []))
    items_by_place = _menu_items_by_place(candidates)
    scheduled_place_ids: set[str] = set()

    for day in schedule.days:
        previous_end: local_time | None = None
        for stop in day.stops:
            scheduled_place_ids.add(stop.place_id)
            try:
                start = local_time.fromisoformat(stop.start_time)
                end = local_time.fromisoformat(stop.end_time)
            except ValueError:
                return None, ["Stop times must be valid local HH:mm values"]
            if start >= end or (previous_end is not None and start < previous_end):
                return None, ["Stops must have positive duration and be ordered without overlap"]
            previous_end = end
            allocations: set[tuple[str, str]] = set()
            for item in stop.items:
                if item.traveler_alias not in aliases:
                    return None, ["Schedule contains an unknown traveler alias"]
                if item.item_id not in items_by_place.get(stop.place_id, set()):
                    return None, ["Schedule contains a menu item not belonging to its place"]
                allocation = (item.traveler_alias, item.item_id)
                if allocation in allocations:
                    return None, ["Schedule repeats an item allocation for the same traveler"]
                allocations.add(allocation)

    if not scheduled_place_ids.issubset(selected_ids):
        return None, ["Schedule contains a place outside the confirmed selection"]
    if not pinned_ids.issubset(scheduled_place_ids):
        missing_pinned_ids = sorted(pinned_ids - scheduled_place_ids)
        return None, [
            "Schedule must include every pinned place; missing IDs: "
            + ", ".join(missing_pinned_ids)
        ]
    return schedule_data, []


def _terminal_update(
    state: AgentState,
    code: str,
    message: str,
) -> AgentState:
    limit_codes = {"REPAIR_LIMIT", "TIME_LIMIT", "TOOL_CALL_LIMIT"}
    if state.get("best_draft") and code in limit_codes:
        return {
            "status": "limit_reached",
            "warning": code,
            "failure": {"code": code, "message": message},
        }
    return {
        "status": "failed",
        "failure": {"code": code, "message": message},
    }
