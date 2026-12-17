"""Entry point of the agent CLI: data folder + requests file -> plans and tool log."""

from __future__ import annotations

import argparse
import asyncio
import json
import sys
import time
from pathlib import Path

from app.agent.SchedulingGraph.contracts import (
    MAX_ACTIVE_EXECUTION_MS,
    MAX_REPAIR_ROUNDS,
    MAX_TOOL_CALLS,
    ModelInvocationError,
)
from app.cli.data_source import DataError, TravelData, load_data, parse_clock
from app.cli.model import (
    CliItineraryModel,
    GeminiCliModel,
    GroqCliModel,
    build_model_context,
    to_plan_stops,
)
from app.cli.planner import Request, Stop, build_plan, parse_request
from app.cli.tools import (
    FilePlanningTools,
    choose_for_every_member,
    fill_empty_days,
    fit_plan_to_budget,
)


class PreflightError(Exception):
    """Invalid flags, inputs or output location, before any planning starts."""


def _parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="python -m app.cli.main",
        description=(
            "Plan every request in a requests file over a local data folder and "
            "write plans.jsonl and tool-log.jsonl."
        ),
    )
    parser.add_argument("--data", required=True, help="folder with the travel data files")
    parser.add_argument("--requests", required=True, help="requests file, one JSON object per line")
    parser.add_argument("--out", required=True, help="new output folder for the run")
    parser.add_argument(
        "--model",
        choices=("deterministic", "gemini", "groq"),
        default="deterministic",
        help="plan with the deterministic builder (default) or a live Gemini/Groq model",
    )
    parser.add_argument(
        "--request-delay",
        type=float,
        default=0.0,
        metavar="SECONDS",
        help=(
            "wait this many seconds between requests (live model only); "
            "useful to stay under a per-minute token limit"
        ),
    )
    return parser


def read_requests(path: Path) -> list[Request]:
    try:
        text = path.read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError) as error:
        raise PreflightError(f"the requests file cannot be read: {error}") from error
    requests: list[Request] = []
    seen: set[str] = set()
    for number, raw in enumerate(text.splitlines(), start=1):
        if not raw.strip():
            continue
        try:
            parsed = json.loads(raw)
        except json.JSONDecodeError as error:
            raise PreflightError(f"requests line {number} is not valid JSON") from error
        try:
            request = parse_request(parsed, number)
        except ValueError as error:
            raise PreflightError(str(error)) from error
        if request.request_id in seen:
            raise PreflightError(f"requests line {number} repeats id {request.request_id}")
        seen.add(request.request_id)
        requests.append(request)
    if not requests:
        raise PreflightError("the requests file has no requests")
    return requests


def _check_preflight(args: argparse.Namespace) -> tuple[TravelData, list[Request]]:
    out = Path(args.out)
    if out.exists():
        raise PreflightError(
            f"the output folder already exists: {out}; choose a new folder, nothing is deleted"
        )
    if args.model in ("gemini", "groq"):
        from app.config import get_settings

        settings = get_settings()
        key = settings.gemini_api_key if args.model == "gemini" else settings.groq_api_key
        if key is None or not key.get_secret_value():
            raise PreflightError(
                "--model gemini needs GEMINI_API_KEY"
                if args.model == "gemini"
                else "--model groq needs GROQ_API_KEY"
            )
    try:
        data = load_data(Path(args.data))
    except DataError as error:
        raise PreflightError(str(error)) from error
    requests = read_requests(Path(args.requests))
    for request in requests:
        if request.starting_point not in data.travel_nodes:
            raise PreflightError(
                f"{request.request_id}: the starting point {request.starting_point} "
                "is not a node in travel_time_matrix.json"
            )
        for day in request.dates:
            if _in_forecast(request.as_of, day) and day not in data.weather:
                raise PreflightError(
                    f"{request.request_id}: the data folder has no forecast for {day}"
                )
    return data, requests


def _in_forecast(as_of: str, day: str) -> bool:
    from datetime import date

    return 0 <= (date.fromisoformat(day) - date.fromisoformat(as_of)).days < 7


def _window(request: Request) -> tuple[int, int]:
    start = parse_clock(request.hours_from)
    end = parse_clock(request.hours_to)
    assert start is not None and end is not None
    return start, end


def _warn_unresolved_plan(request_id: str, violations: list[object]) -> None:
    """Make an unresolved plan loud: it is still written, but never silently.

    The eval treats a missing plan as worse than an invalid one, so the plan is
    kept; the warning on stderr names every remaining violation instead.
    """
    summary: list[str] = []
    for violation in violations:
        if not isinstance(violation, dict):
            summary.append(str(violation))
            continue
        code = violation.get("code") or violation.get("rule")
        stop = violation.get("stop")
        summary.append(f"{code} at stop {stop}" if stop is not None else str(code))
    detail = "; ".join(summary) if summary else "no details"
    print(
        f"warning: {request_id}: the plan is still invalid after repair "
        f"({len(violations)} violation(s): {detail})",
        file=sys.stderr,
    )


async def plan_one(
    data: TravelData, request: Request
) -> tuple[list[Stop], list[tuple[str, dict[str, object]]]]:
    """Build one plan, using the shared tools for validation.

    The returned calls are the tool calls exactly as they were made, with the
    arguments the tool received, so the tool log can be written honestly.
    """
    window_start, window_end = _window(request)
    tools = FilePlanningTools(
        data,
        members=request.members,
        caps=request.caps,
        group_total=request.group_total,
        as_of=request.as_of,
        dates=request.dates,
        starting_point=request.starting_point,
        window_start_minutes=_window(request)[0],
    )
    tool_calls: list[tuple[str, dict[str, object]]] = []
    stops: list[Stop] = []
    repairs = 0
    started = time.monotonic()
    attempt = 0
    last_violations: list[object] = []
    while True:
        stops = build_plan(
            data,
            request,
            window_start=window_start,
            window_end=window_end,
            day_start=window_start,
            day_end=window_end,
            avoid={stop.place_id for stop in stops} if attempt else frozenset(),
        )
        attempt += 1
        if not stops or len(tool_calls) >= MAX_TOOL_CALLS:
            break
        arguments = {"stops": [stop.as_json() for stop in stops]}
        tool_calls.append(("validate_plan", arguments))
        result = await tools.call("cli", "validate_plan", arguments)
        if result.get("valid") is True:
            last_violations = []
            break
        violations = result.get("violations")
        last_violations = violations if isinstance(violations, list) else []
        if repairs >= MAX_REPAIR_ROUNDS:
            break
        repairs += 1
        if (time.monotonic() - started) * 1000 >= MAX_ACTIVE_EXECUTION_MS:
            break
    if last_violations:
        _warn_unresolved_plan(request.request_id, last_violations)
    return stops, tool_calls


def _validator_caps(request: Request) -> dict[str, int]:
    """The caps the validator must enforce, including an individual amount.

    V4 checks the lowest group cap, so a single-member "me" cap carries an
    individual amount into the same rule.
    """
    if request.individual_amount is not None:
        return {**request.caps, "me": request.individual_amount}
    return request.caps


async def plan_one_with_model(
    data: TravelData,
    request: Request,
    model: CliItineraryModel,
) -> tuple[list[Stop], list[tuple[str, dict[str, object]]]]:
    """Ask the model for a plan, validate it, and allow two repair rounds.

    The same 12-call and 90-second limits as the deterministic path apply,
    and every validate_plan call is recorded as it was really made.
    """
    tools = FilePlanningTools(
        data,
        members=request.members,
        caps=_validator_caps(request),
        group_total=request.group_total,
        as_of=request.as_of,
        dates=request.dates,
        starting_point=request.starting_point,
        window_start_minutes=_window(request)[0],
    )
    tool_calls: list[tuple[str, dict[str, object]]] = []
    started = time.monotonic()

    def context(
        *,
        current: list[Stop] | None = None,
        violations: list[object] | None = None,
    ) -> dict[str, object]:
        return build_model_context(
            data,
            request,
            limit=getattr(model, "context_limit", None),
            include_weather=getattr(model, "include_weather", True),
            current=current,
            violations=[v for v in violations or [] if isinstance(v, dict)],
        )

    output = await model.plan(context())
    repairs = 0
    last_violations: list[object] = []
    while True:
        try:
            stops = to_plan_stops(output)
        except ModelInvocationError as error:
            # A malformed answer is a repairable mistake, not a dead request:
            # keep the well-formed stops and let the next round fix the rest.
            # An empty days list is salvageable too (it becomes an empty plan,
            # which the empty-day rule reports).
            stops = to_plan_stops(output, drop_invalid=True)
            last_violations = [
                {
                    "code": "invalid-output",
                    "message": (
                        f"{error}. Stops that were missing a place, items or valid "
                        "start/end times were dropped; return every day again, with "
                        "at least one stop on each requested date and endTime after "
                        "startTime for every stop."
                    ),
                }
            ]
            if repairs >= MAX_REPAIR_ROUNDS:
                if stops:
                    break
                raise ModelInvocationError(str(error)) from error
            if (time.monotonic() - started) * 1000 >= MAX_ACTIVE_EXECUTION_MS:
                if stops:
                    break
                raise ModelInvocationError(str(error)) from error
            repairs += 1
            output = await model.repair(context(current=stops, violations=last_violations))
            continue
        if len(tool_calls) >= MAX_TOOL_CALLS:
            break
        arguments = {"stops": [stop.as_json() for stop in stops]}
        tool_calls.append(("validate_plan", arguments))
        result = await tools.call("cli", "validate_plan", arguments)
        if result.get("valid") is True:
            last_violations = []
            break
        violations = result.get("violations")
        last_violations = violations if isinstance(violations, list) else []
        if repairs >= MAX_REPAIR_ROUNDS:
            break
        if (time.monotonic() - started) * 1000 >= MAX_ACTIVE_EXECUTION_MS:
            break
        repairs += 1
        output = await model.repair(context(current=stops, violations=last_violations))
    if last_violations:
        _warn_unresolved_plan(request.request_id, last_violations)
    fitted = fit_plan_to_budget(
        data,
        fill_empty_days(
            data,
            choose_for_every_member(data, stops, members=request.members),
            dates=request.dates,
            members=request.members,
            caps=_validator_caps(request),
            group_total=request.group_total,
            as_of=request.as_of,
            starting_point=request.starting_point,
            window_start_minutes=_window(request)[0],
        ),
        members=request.members,
        caps=_validator_caps(request),
        group_total=request.group_total,
    )
    if len(fitted) != len(stops):
        print(
            f"note: {request.request_id}: dropped {len(stops) - len(fitted)} stop(s) "
            "so the plan fits the budget caps",
            file=sys.stderr,
        )
    return fitted, tool_calls


def _per_person_cost(data: TravelData, request: Request, stops: list[Stop]) -> dict[str, int]:
    """The stated cost, counted exactly as the eval counts it.

    Quantity multiplies the unit price, and an allocation with no ``for``
    counts for every member; otherwise the plan's stated cost would not match
    the data and the eval would report COST_MISMATCH.
    """
    totals = {alias: 0 for alias in request.members}
    for stop in stops:
        for allocation in stop.items:
            item = data.menu.get(str(allocation.get("item")))
            if item is None:
                continue
            quantity = allocation.get("qty", 1)
            if type(quantity) is not int or quantity < 1:
                quantity = 1
            for alias in allocation.get("for", request.members):
                if str(alias) in totals:
                    totals[str(alias)] += item.price_vnd * quantity
    return totals


async def run(args: argparse.Namespace) -> int:
    try:
        data, requests = _check_preflight(args)
    except PreflightError as error:
        print(f"error: {error}", file=sys.stderr)
        return 2

    model: CliItineraryModel | None = None
    if args.model == "gemini":
        model = GeminiCliModel.from_settings()
    elif args.model == "groq":
        model = GroqCliModel.from_settings()

    out = Path(args.out)
    out.mkdir(parents=True)
    plan_lines: list[str] = []
    log_lines: list[str] = []
    delay = max(0.0, float(getattr(args, "request_delay", 0.0))) if model is not None else 0.0
    try:
        for index, request in enumerate(requests):
            if index and delay:
                # A pause between requests keeps a live run under a per-minute
                # token limit without changing any plan.
                await asyncio.sleep(delay)
            started = time.monotonic()
            if model is None:
                stops, tool_calls = await plan_one(data, request)
            else:
                try:
                    stops, tool_calls = await plan_one_with_model(data, request, model)
                except ModelInvocationError as error:
                    print(f"error: {request.request_id}: {error}", file=sys.stderr)
                    continue
            elapsed = round(time.monotonic() - started, 2)
            plan_lines.append(
                json.dumps(
                    {
                        "requestId": request.request_id,
                        "stops": [stop.as_json() for stop in stops],
                        "perPersonCost": _per_person_cost(data, request, stops),
                        "toolCalls": len(tool_calls),
                        "seconds": elapsed,
                    },
                    ensure_ascii=False,
                )
            )
            for sequence, (tool, arguments) in enumerate(tool_calls, start=1):
                log_lines.append(
                    json.dumps(
                        {
                            "requestId": request.request_id,
                            "seq": sequence,
                            "tool": tool,
                            "args": arguments,
                        },
                        ensure_ascii=False,
                    )
                )
    finally:
        if model is not None:
            await model.aclose()
    (out / "plans.jsonl").write_text("\n".join(plan_lines) + "\n", encoding="utf-8")
    (out / "tool-log.jsonl").write_text("\n".join(log_lines) + "\n", encoding="utf-8")
    print(f"wrote {len(plan_lines)} plans and {len(log_lines)} tool calls to {out}")
    return 0


def main() -> int:
    args = _parser().parse_args()
    return asyncio.run(run(args))


if __name__ == "__main__":
    sys.exit(main())


__all__ = ["main", "plan_one", "plan_one_with_model", "read_requests", "run"]
