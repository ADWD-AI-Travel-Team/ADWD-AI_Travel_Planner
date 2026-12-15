"""Read-only access to the published travel data for the agent CLI.

The CLI never calls live weather or routing services: every value comes from
the data folder the operator passes on the command line.
"""

from __future__ import annotations

import json
from dataclasses import dataclass, field
from datetime import date
from pathlib import Path

WEEKDAYS = ("mon", "tue", "wed", "thu", "fri", "sat", "sun")

PLACES_FILE = "places.json"
MENU_FILE = "menu_items.json"
TRAVEL_FILE = "travel_time_matrix.json"
WEATHER_CANDIDATES = ("weather.json", "weather_forecast.json")


class DataError(Exception):
    """The supplied data folder is missing a file or holds invalid data."""


def parse_clock(value: object) -> int | None:
    """Minutes after midnight, accepting closing times such as 26:00."""
    if not isinstance(value, str):
        return None
    parts = value.split(":")
    if len(parts) != 2 or not all(part.isdigit() for part in parts):
        return None
    hours, minutes = int(parts[0]), int(parts[1])
    if minutes > 59 or hours > 48:
        return None
    return hours * 60 + minutes


def format_clock(minutes: int) -> str:
    return f"{minutes // 60:02d}:{minutes % 60:02d}"


def weekday_key(day: str) -> str:
    return WEEKDAYS[date.fromisoformat(day).weekday()]


@dataclass(frozen=True)
class MenuItem:
    item_id: str
    place_id: str
    name: str
    kind: str
    price_vnd: int


@dataclass(frozen=True)
class Place:
    place_id: str
    name: str
    category: str
    district: str
    setting: str
    price_level: int | None
    hours: dict[str, list[tuple[int, int]]]
    interests: tuple[str, ...] = ()
    typical_duration_min: int = 60

    def periods_on(self, day: str) -> list[tuple[int, int]]:
        """Merged open intervals, in minutes, for one local date.

        A closing time past midnight belongs to the day it opened, and its
        carried-over part is open on the next day. A closed gap is never
        bridged.
        """
        current = date.fromisoformat(day)
        intervals: list[tuple[int, int]] = []
        previous = WEEKDAYS[(current.weekday() - 1) % 7]
        for _start, end in self.hours.get(previous, []):
            if end > 24 * 60:
                intervals.append((0, min(end - 24 * 60, 24 * 60)))
        for start, end in self.hours.get(WEEKDAYS[current.weekday()], []):
            if start < 24 * 60:
                intervals.append((start, min(end, 24 * 60)))
        merged: list[tuple[int, int]] = []
        for start, end in sorted(intervals):
            if merged and start <= merged[-1][1]:
                merged[-1] = (merged[-1][0], max(merged[-1][1], end))
            else:
                merged.append((start, end))
        return merged


@dataclass
class TravelData:
    places: dict[str, Place]
    menu: dict[str, MenuItem]
    menu_by_place: dict[str, list[MenuItem]] = field(default_factory=dict)
    travel: dict[tuple[str, str], int | None] = field(default_factory=dict)
    travel_nodes: set[str] = field(default_factory=set)
    weather: dict[str, list[int | None]] = field(default_factory=dict)
    source_root: Path = Path()

    def is_candidate(self, place_id: str) -> bool:
        place = self.places.get(place_id)
        return (
            place is not None
            and bool(self.menu_by_place.get(place_id))
            and any(period for day in WEEKDAYS for period in place.hours.get(day, []))
        )

    def travel_minutes(self, origin: str, destination: str) -> int | None:
        return self.travel.get((origin, destination))

    def cheapest_item(self, place_id: str) -> MenuItem | None:
        items = self.menu_by_place.get(place_id)
        return min(items, key=lambda item: (item.price_vnd, item.item_id)) if items else None


def _read_json(path: Path) -> object:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError as error:
        raise DataError(f"{path.name} is missing from the data folder") from error
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as error:
        raise DataError(f"{path.name} cannot be read: {error}") from error


def _read_hours(raw: object) -> dict[str, list[tuple[int, int]]]:
    hours: dict[str, list[tuple[int, int]]] = {day: [] for day in WEEKDAYS}
    if not isinstance(raw, dict):
        return hours
    for day in WEEKDAYS:
        periods = raw.get(day)
        if not isinstance(periods, list):
            continue
        for period in periods:
            if not isinstance(period, list) or len(period) != 2:
                continue
            start, end = parse_clock(period[0]), parse_clock(period[1])
            if start is None or end is None or start >= end:
                continue
            hours[day].append((start, end))
    return hours


def load_data(directory: Path) -> TravelData:
    """Read places, menu, travel times and the frozen weather file."""
    root = directory.resolve()
    if not root.is_dir():
        raise DataError(f"the data folder does not exist: {root}")

    raw_places = _read_json(root / PLACES_FILE)
    if not isinstance(raw_places, list):
        raise DataError(f"{PLACES_FILE} must be a list of places")
    places: dict[str, Place] = {}
    for entry in raw_places:
        if not isinstance(entry, dict) or not isinstance(entry.get("id"), str):
            raise DataError(f"{PLACES_FILE} contains an entry without an id")
        place_id = entry["id"]
        if place_id in places:
            raise DataError(f"{PLACES_FILE} repeats the id {place_id}")
        setting = entry.get("indoor_outdoor")
        interests = entry.get("interests")
        price_level = entry.get("price_level")
        duration = entry.get("typical_duration_min")
        places[place_id] = Place(
            place_id=place_id,
            name=str(entry.get("name", place_id)),
            category=str(entry.get("category", "unknown")),
            district=str(entry.get("district", "unknown")),
            setting=setting if setting in {"indoor", "outdoor"} else "",
            price_level=price_level if isinstance(price_level, int) else None,
            hours=_read_hours(entry.get("opening_hours")),
            interests=tuple(interests) if isinstance(interests, list) else (),
            typical_duration_min=(min(max(duration, 15), 180) if isinstance(duration, int) else 60),
        )

    raw_menu = _read_json(root / MENU_FILE)
    if not isinstance(raw_menu, list):
        raise DataError(f"{MENU_FILE} must be a list of menu items")
    menu: dict[str, MenuItem] = {}
    menu_by_place: dict[str, list[MenuItem]] = {}
    for entry in raw_menu:
        if (
            not isinstance(entry, dict)
            or not isinstance(entry.get("item_id"), str)
            or not isinstance(entry.get("place_id"), str)
            or type(entry.get("price_vnd")) is not int
            or entry["price_vnd"] < 0
        ):
            raise DataError(f"{MENU_FILE} contains an invalid menu item")
        item = MenuItem(
            item_id=entry["item_id"],
            place_id=entry["place_id"],
            name=str(entry.get("name", entry["item_id"])),
            kind=str(entry.get("kind", "item")),
            price_vnd=entry["price_vnd"],
        )
        if item.item_id in menu:
            raise DataError(f"{MENU_FILE} repeats the id {item.item_id}")
        menu[item.item_id] = item
        menu_by_place.setdefault(item.place_id, []).append(item)

    raw_travel = _read_json(root / TRAVEL_FILE)
    if not isinstance(raw_travel, dict):
        raise DataError(f"{TRAVEL_FILE} must be an object")
    nodes = raw_travel.get("place_ids")
    table = raw_travel.get("minutes")
    if not isinstance(nodes, list) or not isinstance(table, list) or len(nodes) != len(table):
        raise DataError(f"{TRAVEL_FILE} needs place_ids and a minutes table")
    travel: dict[tuple[str, str], int | None] = {}
    for row_index, origin in enumerate(nodes):
        row = table[row_index]
        if not isinstance(origin, str) or not isinstance(row, list) or len(row) != len(nodes):
            raise DataError(f"{TRAVEL_FILE} has an invalid minutes row")
        for column_index, destination in enumerate(nodes):
            value = row[column_index]
            valid = isinstance(value, int) and not isinstance(value, bool) and value >= 0
            travel[(origin, destination)] = value if valid else None

    weather: dict[str, list[int | None]] = {}
    weather_path = next(
        (root / name for name in WEATHER_CANDIDATES if (root / name).is_file()), None
    )
    if weather_path is None:
        raise DataError(
            "the data folder has no weather.json (or weather_forecast.json); "
            "copy the frozen weather file into it"
        )
    raw_weather = _read_json(weather_path)
    days = raw_weather.get("days") if isinstance(raw_weather, dict) else None
    if isinstance(days, dict):
        for day, entry in days.items():
            rain = entry.get("rain") if isinstance(entry, dict) else None
            if isinstance(rain, list) and len(rain) == 24:
                weather[day] = [
                    value if isinstance(value, int) and 0 <= value <= 100 else None
                    for value in rain
                ]

    return TravelData(
        places=places,
        menu=menu,
        menu_by_place=menu_by_place,
        travel=travel,
        travel_nodes={node for node in nodes if isinstance(node, str)},
        weather=weather,
        source_root=root,
    )
