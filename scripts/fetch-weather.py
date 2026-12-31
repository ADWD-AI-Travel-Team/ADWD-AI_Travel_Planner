#!/usr/bin/env python3
"""Extend atp-data-export/weather_forecast.json with real Open-Meteo forecasts.

The original 9 days (2026-12-14 .. 2026-12-22) are a frozen PO snapshot and are
never modified. New dates are fetched hourly from Open-Meteo (CC BY 4.0) in the
same `days` shape used by get_weather, V5 and the PlannerAgent CLI:

    "YYYY-MM-DD": {"holiday": <name or null>, "rain": [24 integers 0..100]}

Usage:
    python scripts/fetch-weather.py [--forecast-days 16]

Requires network access to api.open-meteo.com; stdlib only.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_FILE = REPO_ROOT / "atp-data-export" / "weather_forecast.json"
API_URL = "https://api.open-meteo.com/v1/forecast"
LATITUDE = 10.7769
LONGITUDE = 106.7009
TIMEZONE = "Asia/Ho_Chi_Minh"

# Vietnamese public holidays falling inside the extended forecast window.
# The frozen PO days remain exactly as published.
HOLIDAYS = {
    "2027-01-01": "New Year's Day",
}


def fetch_hourly_rain(forecast_days: int) -> dict[str, list[int]]:
    query = urllib.parse.urlencode(
        {
            "latitude": LATITUDE,
            "longitude": LONGITUDE,
            "hourly": "precipitation_probability",
            "timezone": TIMEZONE,
            "forecast_days": forecast_days,
        }
    )
    url = f"{API_URL}?{query}"
    request = urllib.request.Request(url, headers={"User-Agent": "ADWD-AI-Travel-Planner/1.0"})
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            payload = json.load(response)
    except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
        raise SystemExit(f"Open-Meteo forecast request failed: {error}") from error

    hourly = payload.get("hourly", {})
    times = hourly.get("time")
    probabilities = hourly.get("precipitation_probability")
    if not isinstance(times, list) or not isinstance(probabilities, list) or len(times) != len(probabilities):
        raise SystemExit("Open-Meteo response is missing hourly time/precipitation_probability arrays")

    by_day: dict[str, list[int]] = {}
    for timestamp, probability in zip(times, probabilities):
        if not isinstance(timestamp, str) or "T" not in timestamp:
            raise SystemExit(f"Unexpected hourly timestamp: {timestamp!r}")
        date, hour_text = timestamp.split("T", 1)
        try:
            hour = int(hour_text.split(":", 1)[0])
            value = int(probability)
        except (TypeError, ValueError) as error:
            raise SystemExit(f"Unexpected hourly value for {timestamp}: {probability!r}") from error
        if probability is None or not (0 <= hour < 24) or not (0 <= value <= 100):
            raise SystemExit(f"Invalid hourly value for {timestamp}: {probability!r}")
        by_day.setdefault(date, [0] * 24)[hour] = value

    for date, rain in by_day.items():
        if len(rain) != 24 or any(value < 0 for value in rain):
            raise SystemExit(f"Incomplete hourly coverage for {date}")
    return by_day


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--file", type=Path, default=DEFAULT_FILE)
    parser.add_argument("--forecast-days", type=int, default=16, choices=range(1, 17))
    args = parser.parse_args()

    path = args.file
    document = json.loads(path.read_text(encoding="utf-8"))
    days: dict[str, dict] = document["days"]
    frozen_dates = set(days)
    downloaded_on = dt.date.today().isoformat()
    fetched = fetch_hourly_rain(args.forecast_days)

    added = 0
    for date in sorted(fetched):
        if date in frozen_dates:
            continue
        days[date] = {
            "holiday": HOLIDAYS.get(date),
            "rain": fetched[date],
        }
        added += 1

    document["days"] = dict(sorted(days.items()))
    document["extendedOn"] = downloaded_on
    document["source"] = (
        "Open-Meteo forecast (open-meteo.com, CC BY 4.0), hourly "
        "precipitation_probability for lat 10.7769, lon 106.7009 (central Ho Chi Minh City). "
        "Original 9 days (2026-12-14..2026-12-22) downloaded on 2026-12-09 and frozen; "
        f"extended days downloaded on {downloaded_on} from the Open-Meteo forecast API "
        f"({args.forecast_days}-day horizon, scripts/fetch-weather.py). "
        "Holidays: Vietnamese public holidays as listed in the holiday field; null means none."
    )
    path.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    ordered = sorted(document["days"])
    print(f"Preserved {len(frozen_dates)} frozen days; added {added} days.")
    print(f"Coverage: {ordered[0]} .. {ordered[-1]} ({len(ordered)} days total).")


if __name__ == "__main__":
    main()
