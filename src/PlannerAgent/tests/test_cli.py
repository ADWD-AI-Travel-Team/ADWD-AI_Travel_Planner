"""Tests for the agent CLI: preflight, file weather, validator rules and limits."""

from __future__ import annotations

import json
from pathlib import Path

import pytest

from app.agent.SchedulingGraph.contracts import (
    MAX_ACTIVE_EXECUTION_MS,
    MAX_REPAIR_ROUNDS,
    MAX_TOOL_CALLS,
    ModelInvocationError,
)
from app.cli import main as cli
from app.cli.data_source import TravelData, load_data
from app.cli.model import GeminiCliModel
from app.cli.planner import parse_request
from app.cli.tools import validate_schedule
from app.config import get_settings

PLACES = [
    {
        "id": "p1",
        "name": "Museum",
        "category": "museum",
        "district": "Quan 1",
        "indoor_outdoor": "indoor",
        "price_level": 2,
        "interests": ["history"],
        "typical_duration_min": 60,
        "opening_hours": {
            day: [["08:00", "11:00"], ["13:00", "17:00"]]
            for day in ("mon", "tue", "wed", "thu", "fri", "sat", "sun")
        },
    },
    {
        "id": "p2",
        "name": "Park",
        "category": "park_nature",
        "district": "Quan 1",
        "indoor_outdoor": "outdoor",
        "price_level": 1,
        "interests": ["nature"],
        "typical_duration_min": 60,
        "opening_hours": {
            day: [["06:00", "20:00"]] for day in ("mon", "tue", "wed", "thu", "fri", "sat", "sun")
        },
    },
    {
        "id": "p3",
        "name": "Late bar",
        "category": "nightlife",
        "district": "Quan 3",
        "indoor_outdoor": "indoor",
        "price_level": 3,
        "interests": ["nightlife"],
        "typical_duration_min": 60,
        "opening_hours": {
            day: [["18:00", "26:00"]] for day in ("mon", "tue", "wed", "thu", "fri", "sat", "sun")
        },
    },
]
MENU = [
    {"item_id": "p1-m1", "place_id": "p1", "name": "Ticket", "kind": "ticket", "price_vnd": 50_000},
    {"item_id": "p2-m1", "place_id": "p2", "name": "Entry", "kind": "ticket", "price_vnd": 0},
    {"item_id": "p3-m1", "place_id": "p3", "name": "Drink", "kind": "drink", "price_vnd": 70_000},
]
NODES = ["start", "p1", "p2", "p3"]


def _write_data(root: Path, rain: list[int | None] | None = None) -> Path:
    root.mkdir(parents=True, exist_ok=True)
    (root / "places.json").write_text(json.dumps(PLACES), encoding="utf-8")
    (root / "menu_items.json").write_text(json.dumps(MENU), encoding="utf-8")
    matrix = [[0 if a == b else 10 for b in NODES] for a in NODES]
    (root / "travel_time_matrix.json").write_text(
        json.dumps({"place_ids": NODES, "minutes": matrix}), encoding="utf-8"
    )
    hours = rain if rain is not None else [0] * 24
    (root / "weather.json").write_text(
        json.dumps({"days": {"2026-12-14": {"holiday": None, "rain": hours}}}),
        encoding="utf-8",
    )
    return root


REQUEST = {
    "id": "r01",
    "asOf": "2026-12-14",
    "dates": ["2026-12-14"],
    "hours": {"from": "08:00", "to": "20:00"},
    "startingPoint": "start",
    "budget": {
        "kind": "group",
        "total": 1_000_000,
        "members": [{"id": "m1", "cap": 200_000}, {"id": "m2"}],
    },
    "interests": {"m1": ["history"], "m2": ["nature"]},
}


def _write_requests(root: Path, requests: list[dict[str, object]]) -> Path:
    path = root / "requests.jsonl"
    lines = [json.dumps(r, ensure_ascii=False) for r in requests]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    return path


def _run(tmp_path: Path, data: Path, requests: Path, out: Path) -> int:
    args = cli._parser().parse_args(
        ["--data", str(data), "--requests", str(requests), "--out", str(out)]
    )
    return __import__("asyncio").run(cli.run(args))


def _load(root: Path, rain: list[int | None] | None = None) -> TravelData:
    return load_data(_write_data(root, rain))


def _stop(
    place: str,
    start: str,
    end: str,
    items: list[dict[str, object]],
    date: str = "2026-12-14",
) -> dict[str, object]:
    return {"date": date, "placeId": place, "startTime": start, "endTime": end, "items": items}


def _item(item_id: str, alias: str = "m1", quantity: int = 1) -> dict[str, object]:
    return {"itemId": item_id, "travelerAlias": alias, "quantity": quantity}


# ---------------------------------------------------------------- limits
def test_shared_limits_are_the_contract_limits() -> None:
    assert (MAX_REPAIR_ROUNDS, MAX_TOOL_CALLS, MAX_ACTIVE_EXECUTION_MS) == (2, 12, 90_000)


# --------------------------------------------------------------- preflight
def test_existing_output_folder_is_refused_and_left_intact(tmp_path: Path) -> None:
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [REQUEST])
    out = tmp_path / "out"
    out.mkdir()
    (out / "plans.jsonl").write_text("old\n", encoding="utf-8")

    assert _run(tmp_path, data, requests, out) == 2
    assert (out / "plans.jsonl").read_text(encoding="utf-8") == "old\n"
    assert [p.name for p in out.iterdir()] == ["plans.jsonl"]


def test_missing_weather_file_fails_before_planning(tmp_path: Path) -> None:
    data = _write_data(tmp_path / "data")
    (data / "weather.json").unlink()
    requests = _write_requests(tmp_path, [REQUEST])
    out = tmp_path / "out"

    assert _run(tmp_path, data, requests, out) == 2
    assert not out.exists()


def test_invalid_request_line_fails_before_planning(tmp_path: Path) -> None:
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [{**REQUEST, "hours": {"from": "20:00", "to": "08:00"}}])
    out = tmp_path / "out"

    assert _run(tmp_path, data, requests, out) == 2
    assert not out.exists()


def test_unknown_starting_point_fails_before_planning(tmp_path: Path) -> None:
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [{**REQUEST, "startingPoint": "p999"}])
    out = tmp_path / "out"

    assert _run(tmp_path, data, requests, out) == 2
    assert not out.exists()


# ----------------------------------------------------------- file weather
def test_outdoor_place_is_skipped_when_the_file_forecast_is_rainy(tmp_path: Path) -> None:
    rain = [0] * 8 + [80] * 12 + [0] * 4
    data = _load(tmp_path / "data", rain)
    requests = _write_requests(tmp_path, [REQUEST])
    out = tmp_path / "out"

    assert _run(tmp_path, data.source_root, requests, out) == 0
    plan = json.loads((out / "plans.jsonl").read_text(encoding="utf-8").splitlines()[0])
    assert plan["stops"], "at least one stop is expected"
    assert all(stop["place"] != "p2" for stop in plan["stops"])


def test_indoor_place_is_kept_during_the_same_rainy_hours(tmp_path: Path) -> None:
    rain = [0] * 8 + [80] * 12 + [0] * 4
    data = _load(tmp_path / "data", rain)
    stops = [
        _stop("p1", "09:00", "10:00", [_item("p1-m1", "m1"), _item("p1-m1", "m2")]),
    ]

    assert (
        validate_schedule(
            data,
            stops,
            members=["m1", "m2"],
            caps={"m1": 200_000},
            group_total=1_000_000,
            as_of="2026-12-14",
        )
        == []
    )


# ------------------------------------------------------- validator rules
def test_first_stop_must_leave_travel_time_from_the_starting_point(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    kwargs = {
        "members": ["m1"],
        "caps": {},
        "group_total": None,
        "as_of": "2026-12-14",
        "starting_point": "start",
        "window_start_minutes": 9 * 60,
    }

    too_early = [_stop("p1", "09:00", "10:00", [_item("p1-m1")])]
    violations = validate_schedule(data, too_early, **kwargs)
    assert [violation["code"] for violation in violations] == ["travel-gap-too-short"]
    assert violations[0]["stop"] == 1

    late_enough = [_stop("p1", "09:10", "10:10", [_item("p1-m1")])]
    assert validate_schedule(data, late_enough, **kwargs) == []


def test_rain_rule_passes_at_60_and_fails_above_and_when_missing(tmp_path: Path) -> None:
    rain: list[int | None] = [0] * 9 + [60] + [61] + [None] * 13
    data = _load(tmp_path / "data", rain)
    kwargs = {"members": ["m1"], "caps": {}, "group_total": None, "as_of": "2026-12-14"}

    at_60 = [_stop("p2", "09:00", "10:00", [_item("p2-m1")])]
    assert validate_schedule(data, at_60, **kwargs) == []
    above_60 = [_stop("p2", "10:00", "11:00", [_item("p2-m1")])]
    violations = validate_schedule(data, above_60, **kwargs)
    assert [v["rule"] for v in violations] == ["V5"]

    missing = [_stop("p2", "11:00", "12:00", [_item("p2-m1")])]
    violations = validate_schedule(data, missing, **kwargs)
    assert [v["code"] for v in violations] == ["rain-risk-too-high"]


def test_member_without_a_chosen_item_is_a_no_item_violation(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    kwargs = {"members": ["m1", "m2"], "caps": {}, "group_total": None, "as_of": "2026-12-14"}

    both_chose = [_stop("p2", "09:00", "10:00", [_item("p2-m1", "m1"), _item("p2-m1", "m2")])]
    assert validate_schedule(data, both_chose, **kwargs) == []

    only_m1 = [_stop("p2", "09:00", "10:00", [_item("p2-m1", "m1")])]
    violations = validate_schedule(data, only_m1, **kwargs)
    assert [v["code"] for v in violations] == ["no-item"]
    assert violations[0]["stop"] == 1
    assert "m2" in str(violations[0]["message"])

    # An allocation with no explicit traveler counts for every member.
    shared = [_stop("p2", "09:00", "10:00", [{"itemId": "p2-m1", "quantity": 1}])]
    assert validate_schedule(data, shared, **kwargs) == []


def test_stop_inside_a_midday_break_is_outside_opening_hours(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [_stop("p1", "10:30", "13:30", [_item("p1-m1")])]

    violations = validate_schedule(
        data, stops, members=["m1"], caps={}, group_total=None, as_of="2026-12-14"
    )
    assert [v["rule"] for v in violations] == ["V2"]


def test_carry_over_hours_cover_the_next_morning(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [_stop("p3", "00:30", "01:00", [_item("p3-m1")], date="2026-12-15")]

    assert (
        validate_schedule(
            data, stops, members=["m1"], caps={}, group_total=None, as_of="2026-12-14"
        )
        == []
    )


def test_member_over_the_lowest_cap_is_a_v4_violation(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [
        _stop("p3", "18:30", "19:30", [_item("p3-m1", "m1", quantity=2), _item("p3-m1", "m2")])
    ]

    violations = validate_schedule(
        data,
        stops,
        members=["m1", "m2"],
        caps={"m1": 100_000, "m2": 500_000},
        group_total=1_000_000,
        as_of="2026-12-14",
    )
    assert [v["rule"] for v in violations] == ["V4"]


def test_travel_gap_shorter_than_the_matrix_is_a_v3_violation(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [
        _stop("p1", "08:00", "09:00", [_item("p1-m1")]),
        _stop("p3", "09:05", "10:05", [_item("p3-m1")]),
    ]

    violations = validate_schedule(
        data, stops, members=["m1"], caps={}, group_total=None, as_of="2026-12-14"
    )
    assert "V3" in [v["rule"] for v in violations]


# -------------------------------------------------------------- plan shape
def test_parse_request_keeps_group_caps_and_member_ids() -> None:
    request = parse_request(REQUEST, 1)

    assert request.members == ["m1", "m2"]
    assert request.caps == {"m1": 200_000}
    assert request.group_total == 1_000_000


@pytest.mark.parametrize("budget_kind", ["individual", "group"])
def test_every_plan_states_costs_for_all_members(tmp_path: Path, budget_kind: str) -> None:
    data = _write_data(tmp_path / "data")
    request = dict(REQUEST)
    if budget_kind == "individual":
        request["budget"] = {"kind": "individual", "amount": 500_000}
        request["interests"] = {"me": ["history"]}
    requests = _write_requests(tmp_path, [request])
    out = tmp_path / "out"

    assert _run(tmp_path, data, requests, out) == 0
    plan = json.loads((out / "plans.jsonl").read_text(encoding="utf-8").splitlines()[0])
    expected = ["m1", "m2"] if budget_kind == "group" else ["me"]
    assert sorted(plan["perPersonCost"]) == sorted(expected)


def test_stated_cost_multiplies_quantity_like_the_eval(tmp_path: Path) -> None:
    """The stated cost is what the eval recomputes, so qty must multiply."""
    data = _write_data(tmp_path / "data")
    request = dict(REQUEST)
    request["budget"] = {"kind": "individual", "amount": 1_000_000}
    request["interests"] = {"me": ["history"]}
    requests = _write_requests(tmp_path, [request])
    out = tmp_path / "out"

    assert _run(tmp_path, data, requests, out) == 0
    plan = json.loads((out / "plans.jsonl").read_text(encoding="utf-8").splitlines()[0])
    loaded = load_data(data)
    expected = 0
    for stop in plan["stops"]:
        for allocation in stop["items"]:
            item = loaded.menu[allocation["item"]]
            expected += item.price_vnd * allocation.get("qty", 1)
    assert plan["perPersonCost"]["me"] == expected


# ------------------------------------------------------------- live model
class _FakeModel:
    """A stand-in for the Gemini adapter: records calls, returns scripted JSON."""

    def __init__(self, outputs: list[dict[str, object]]) -> None:
        self._outputs = list(outputs)
        self.calls: list[dict[str, object]] = []
        self.closed = False

    async def plan(self, model_context: dict[str, object]) -> dict[str, object]:
        self.calls.append(model_context)
        return self._outputs.pop(0)

    async def repair(self, model_context: dict[str, object]) -> dict[str, object]:
        self.calls.append(model_context)
        return self._outputs.pop(0)

    async def aclose(self) -> None:
        self.closed = True


def _model_output(place: str = "p1", item: str = "p1-m1") -> dict[str, object]:
    return {
        "days": [
            {
                "date": "2026-12-14",
                "stops": [
                    {
                        "placeId": place,
                        "startTime": "09:00",
                        "endTime": "10:00",
                        "items": [
                            {"travelerAlias": "m1", "itemId": item, "quantity": 1},
                            {"travelerAlias": "m2", "itemId": item, "quantity": 1},
                        ],
                    }
                ],
            }
        ]
    }


def test_gemini_model_without_a_key_fails_before_planning(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.delenv("GEMINI_API_KEY", raising=False)
    monkeypatch.chdir(tmp_path)
    get_settings.cache_clear()
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [REQUEST])
    out = tmp_path / "out"
    args = cli._parser().parse_args(
        ["--data", str(data), "--requests", str(requests), "--out", str(out), "--model", "gemini"]
    )

    assert __import__("asyncio").run(cli.run(args)) == 2
    assert not out.exists()
    get_settings.cache_clear()


def test_gemini_model_with_a_key_reaches_planning(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("GEMINI_API_KEY", "test-key")
    monkeypatch.chdir(tmp_path)
    get_settings.cache_clear()
    model = _FakeModel([_model_output()])
    monkeypatch.setattr(cli.GeminiCliModel, "from_settings", classmethod(lambda cls: model))
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [REQUEST])
    out = tmp_path / "out"
    args = cli._parser().parse_args(
        ["--data", str(data), "--requests", str(requests), "--out", str(out), "--model", "gemini"]
    )

    assert __import__("asyncio").run(cli.run(args)) == 0
    assert out.exists()
    assert model.closed
    assert len(model.calls) == 1
    get_settings.cache_clear()


def test_request_delay_waits_between_requests_only(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("GEMINI_API_KEY", "test-key")
    monkeypatch.chdir(tmp_path)
    get_settings.cache_clear()
    sleeps: list[float] = []

    async def fake_sleep(seconds: float) -> None:
        sleeps.append(seconds)

    monkeypatch.setattr(cli.asyncio, "sleep", fake_sleep)
    second = dict(REQUEST)
    second["id"] = "r02"
    model = _FakeModel([_model_output(), _model_output()])
    monkeypatch.setattr(cli.GeminiCliModel, "from_settings", classmethod(lambda cls: model))
    data = _write_data(tmp_path / "data")
    requests = _write_requests(tmp_path, [REQUEST, second])
    out = tmp_path / "out"
    args = cli._parser().parse_args(
        [
            "--data",
            str(data),
            "--requests",
            str(requests),
            "--out",
            str(out),
            "--model",
            "gemini",
            "--request-delay",
            "20",
        ]
    )

    assert __import__("asyncio").run(cli.run(args)) == 0
    assert sleeps == [20]
    get_settings.cache_clear()


def test_model_plan_is_validated_and_written(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    request = parse_request(REQUEST, 1)
    model = _FakeModel([_model_output()])

    stops, calls = __import__("asyncio").run(cli.plan_one_with_model(data, request, model))

    assert [stop.place_id for stop in stops] == ["p1"]
    assert calls == [("validate_plan", {"stops": [stop.as_json() for stop in stops]})]
    assert len(model.calls) == 1
    assert "places" in model.calls[0]
    place = model.calls[0]["places"][0]
    assert set(place) == {
        "placeId",
        "name",
        "category",
        "district",
        "indoorOutdoor",
        "openingHours",
        "items",
    }
    assert set(place["items"][0]) == {"itemId", "displayName", "unitPriceVnd"}
    travel = model.calls[0]["travelMinutes"]
    assert travel["nodes"][0] == "start"
    assert travel["minutes"][travel["nodes"].index("start")][travel["nodes"].index("p1")] == 10


def test_model_repairs_twice_then_stops(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    request = parse_request(REQUEST, 1)
    # p2-m1 is a p2 item, so a stop at p1 with it is a V1 item-place mismatch.
    invalid = _model_output(place="p1", item="p2-m1")
    model = _FakeModel([invalid, invalid, invalid, invalid])

    stops, calls = __import__("asyncio").run(cli.plan_one_with_model(data, request, model))

    assert len(model.calls) == 1 + MAX_REPAIR_ROUNDS
    assert len(calls) == 1 + MAX_REPAIR_ROUNDS
    assert stops
    assert "violations" in model.calls[-1]


def test_unresolved_plan_is_written_but_warned(
    tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    data = _load(tmp_path / "data")
    request = parse_request(REQUEST, 1)
    invalid = _model_output(place="p1", item="p2-m1")
    model = _FakeModel([invalid, invalid, invalid, invalid])

    stops, _calls = __import__("asyncio").run(cli.plan_one_with_model(data, request, model))

    assert stops, "the plan is still returned so the eval sees a plan"
    err = capsys.readouterr().err
    assert "warning: r01" in err
    assert "item-place-mismatch" in err
    assert "still invalid" in err


def test_model_output_without_days_is_rejected(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    request = parse_request(REQUEST, 1)
    # An empty days list is repairable, so the model is asked again for each
    # repair round; with nothing usable the request is then rejected.
    model = _FakeModel([{"days": []}, {"days": []}, {"days": []}])

    with pytest.raises(ModelInvocationError):
        __import__("asyncio").run(cli.plan_one_with_model(data, request, model))
    assert len(model.calls) == 1 + MAX_REPAIR_ROUNDS


class _FlakyInner:
    """An inner model that fails a number of times with a provider error."""

    def __init__(
        self, failures: int, message: str = "Gemini itinerary generation failed (HTTP 503: busy)"
    ) -> None:
        self._failures = failures
        self._message = message
        self.calls = 0

    async def generate_itinerary(self, model_context: dict[str, object]) -> dict[str, object]:
        self.calls += 1
        if self.calls <= self._failures:
            raise ModelInvocationError(self._message)
        return _model_output()

    async def revise_itinerary(self, model_context: dict[str, object]) -> dict[str, object]:
        return await self.generate_itinerary(model_context)


async def _no_sleep(_seconds: float) -> None:
    return None


def test_transient_provider_error_is_retried() -> None:
    inner = _FlakyInner(failures=2)
    model = GeminiCliModel(inner, attempts=3, sleep=_no_sleep)

    output = __import__("asyncio").run(model.plan({}))

    assert inner.calls == 3
    assert output["days"]


def test_retry_gives_up_after_the_attempts() -> None:
    inner = _FlakyInner(failures=5)
    model = GeminiCliModel(inner, attempts=3, sleep=_no_sleep)

    with pytest.raises(ModelInvocationError):
        __import__("asyncio").run(model.plan({}))
    assert inner.calls == 3


def test_a_rate_limit_is_retried() -> None:
    inner = _FlakyInner(failures=1, message="Gemini itinerary request failed (HTTP 429: quota)")
    model = GeminiCliModel(inner, attempts=3, sleep=_no_sleep)

    output = __import__("asyncio").run(model.plan({}))

    assert inner.calls == 2
    assert output["days"]


def test_a_non_transient_error_is_not_retried() -> None:
    inner = _FlakyInner(
        failures=1, message="Gemini itinerary generation response validation failed"
    )
    model = GeminiCliModel(inner, attempts=3, sleep=_no_sleep)

    with pytest.raises(ModelInvocationError):
        __import__("asyncio").run(model.plan({}))
    assert inner.calls == 1


def test_individual_amount_is_a_validator_cap(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    request = parse_request(
        {
            **REQUEST,
            "budget": {"kind": "individual", "amount": 60_000},
            "interests": {"me": ["history"]},
        },
        1,
    )
    # The p1 ticket costs 50,000 once per chosen traveler; two travelers at
    # the same stop would already be 100,000, over the 60,000 amount.
    over = _model_output(place="p1", item="p1-m1")
    over["days"][0]["stops"][0]["items"] = [
        {"travelerAlias": "me", "itemId": "p1-m1", "quantity": 2}
    ]
    repaired = _model_output(place="p2", item="p2-m1")
    repaired["days"][0]["stops"][0]["items"] = [
        {"travelerAlias": "me", "itemId": "p2-m1", "quantity": 1}
    ]
    model = _FakeModel([over, repaired])

    _, calls = __import__("asyncio").run(cli.plan_one_with_model(data, request, model))

    assert len(calls) == 1 + 1
    assert len(model.calls) == 2


def _budget_data(root: Path) -> TravelData:
    """The fixture data plus a cheaper second item at p1 (50,000 and 10,000)."""
    _write_data(root, rain=[0] * 24)
    menu = [
        *MENU,
        {"item_id": "p1-m2", "place_id": "p1", "name": "Tea", "kind": "drink", "price_vnd": 10_000},
    ]
    (root / "menu_items.json").write_text(json.dumps(menu), encoding="utf-8")
    return load_data(root)


def test_fit_plan_to_budget_cheapens_before_dropping(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import fit_plan_to_budget

    data = _budget_data(tmp_path / "data")
    stops = [Stop("2026-12-14", "p1", 540, 600, [{"item": "p1-m1", "for": ["m1"]}] * 2)]
    fitted = fit_plan_to_budget(data, stops, members=["m1"], caps={"m1": 60_000}, group_total=None)
    # 100,000 is over the 60,000 cap; each round cheapens one item,
    # so both end up as the cheapest item at that place.
    assert len(fitted) == 1
    assert [a["item"] for a in fitted[0].items] == ["p1-m2", "p1-m2"]


def test_fit_plan_to_budget_drops_stops_but_keeps_every_day(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import fit_plan_to_budget

    data = _budget_data(tmp_path / "data")
    stops = [
        Stop("2026-12-14", "p1", 540, 600, [{"item": "p1-m1", "for": ["m1"]}]),
        Stop("2026-12-14", "p1", 610, 670, [{"item": "p1-m1", "for": ["m1"]}]),
    ]
    fitted = fit_plan_to_budget(data, stops, members=["m1"], caps={"m1": 60_000}, group_total=None)
    # Two 50,000 stops are over the cap and no item is cheaper than 10,000...
    # after cheapening both, 2 x 10,000 still fits, so both stops stay.
    assert len(fitted) == 2
    alone = fit_plan_to_budget(
        data,
        [stops[0], Stop("2026-12-15", "p3", 540, 600, [{"item": "p3-m1", "for": ["m1"]}])],
        members=["m1"],
        caps={"m1": 60_000},
        group_total=None,
    )
    # 10,000 + 70,000 is over the cap: the bar stop is dropped, each day keeps one.
    assert [stop.place_id for stop in alone] == ["p1"]


def test_a_requested_date_with_no_stop_is_an_empty_day_violation(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [
        _stop("p2", "09:00", "10:00", [_item("p2-m1")], date="2026-12-14"),
    ]

    violations = validate_schedule(
        data,
        stops,
        members=["m1"],
        caps={"m1": 200_000},
        group_total=None,
        as_of="2026-12-14",
        dates=["2026-12-14", "2026-12-15"],
    )

    assert [v["code"] for v in violations] == ["empty-day"]
    assert violations[0]["rule"] == "V6"
    assert "2026-12-15" in violations[0]["message"]


def test_a_date_with_a_stop_is_not_an_empty_day(tmp_path: Path) -> None:
    data = _load(tmp_path / "data")
    stops = [_stop("p2", "09:00", "10:00", [_item("p2-m1")])]

    violations = validate_schedule(
        data,
        stops,
        members=["m1"],
        caps={"m1": 200_000},
        group_total=None,
        as_of="2026-12-14",
        dates=["2026-12-14"],
    )

    assert violations == []


def test_choose_for_every_member_gives_a_missing_member_the_cheapest_item(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import choose_for_every_member

    data = _load(tmp_path / "data")
    # p2 has a free entry item, and only m1 chose something there.
    stops = [Stop("2026-12-14", "p2", 540, 600, [{"item": "p2-m1", "for": ["m1"]}])]

    choose_for_every_member(data, stops, members=["m1", "m2"])

    assert stops[0].items == [
        {"item": "p2-m1", "for": ["m1"]},
        {"item": "p2-m1", "for": ["m2"], "qty": 1},
    ]


def test_choose_for_every_member_keeps_a_stop_where_all_chose(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import choose_for_every_member

    data = _load(tmp_path / "data")
    stops = [Stop("2026-12-14", "p2", 540, 600, [{"item": "p2-m1", "for": ["m1", "m2"]}])]

    choose_for_every_member(data, stops, members=["m1", "m2"])

    assert len(stops[0].items) == 1


def test_the_backoff_is_capped_so_one_request_stays_inside_the_time_limit() -> None:
    from app.cli.model import GeminiCliModel, ModelInvocationError

    class _Always429:
        calls = 0

        async def generate_itinerary(self, model_context):
            _Always429.calls += 1
            raise ModelInvocationError("HTTP 429: rate limit")

        async def aclose(self) -> None:
            pass

    waits: list[float] = []

    async def record(pause: float) -> None:
        waits.append(pause)

    model = GeminiCliModel(
        _Always429(),
        attempts=3,
        backoff_seconds=25.0,
        max_backoff_seconds=15.0,
        sleep=record,
    )
    with pytest.raises(ModelInvocationError):
        __import__("asyncio").run(model.plan({}))

    assert _Always429.calls == 3
    assert waits == [15.0, 15.0]


def test_fill_empty_days_moves_a_stop_onto_a_requested_day(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import fill_empty_days

    data = _load(tmp_path / "data")
    stops = [
        Stop("2026-12-14", "p1", 540, 600, []),
        Stop("2026-12-14", "p2", 660, 720, []),
    ]

    filled = fill_empty_days(
        data,
        stops,
        dates=["2026-12-14", "2026-12-15"],
        members=["m1"],
        caps={"m1": 1_000_000},
        group_total=None,
        as_of="2026-12-14",
    )

    assert sorted(stop.date for stop in filled) == ["2026-12-14", "2026-12-15"]


def test_fill_empty_days_keeps_a_stop_when_no_move_validates(tmp_path: Path) -> None:
    from app.cli.planner import Stop
    from app.cli.tools import fill_empty_days

    data = _load(tmp_path / "data")
    stops = [Stop("2026-12-14", "p1", 540, 600, [])]

    filled = fill_empty_days(
        data,
        stops,
        dates=["2026-12-14", "2026-12-15"],
        members=["m1"],
        caps={"m1": 1_000_000},
        group_total=None,
        as_of="2026-12-14",
    )

    assert [stop.date for stop in filled] == ["2026-12-14"]
