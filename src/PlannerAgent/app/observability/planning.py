"""Content-free planner telemetry. IDs belong on traces/logs, never metric labels."""

import asyncio
import logging
import math
import time
from contextlib import contextmanager
from contextvars import ContextVar
from functools import wraps
from uuid import UUID

from opentelemetry import metrics, trace
from opentelemetry.trace import Status, StatusCode

run_id_context = ContextVar("planning_run_id", default="")
environment_context = ContextVar("planning_environment", default="development")
run_context = ContextVar("planning_run", default=None)
logger = logging.getLogger(__name__)


def attributes(**values):
    return {"environment": environment_context.get(), **values}


def counter(name, **labels):
    return metrics.get_meter("planner.planning").create_counter(name), attributes(**labels)


def increment(name, **labels):
    instrument, labels = counter(name, **labels)
    instrument.add(1, labels)


def safe_run_id(value):
    try:
        return str(UUID(str(value)))
    except (ValueError, TypeError, AttributeError):
        return ""


@contextmanager
def operation(name, **labels):
    with trace.get_tracer("planner.planning").start_as_current_span(
        name,
        attributes={**attributes(**labels), "runId": run_id_context.get()},
        record_exception=False,
        set_status_on_exception=False,
    ) as span:
        try:
            yield span
        except BaseException:
            span.set_status(Status(StatusCode.ERROR))
            raise


class Run:
    outcome = "error"
    active_seconds = None


@contextmanager
def planning_run(run_id, graph, environment):
    run = Run()
    tokens = [
        (run_id_context, run_id_context.set(safe_run_id(run_id))),
        (environment_context, environment_context.set(environment)),
        (run_context, run_context.set(run)),
    ]
    started = time.monotonic()
    try:
        with operation("planning.run", graph=graph) as span:
            try:
                yield run
            except TimeoutError:
                run.outcome = "timeout"
                raise
            finally:
                span.set_attribute("outcome", run.outcome)
                if run.outcome != "success":
                    span.set_status(Status(StatusCode.ERROR))
    finally:
        increment("planning_runs_total", outcome=run.outcome)
        seconds = run.active_seconds
        if seconds is None:
            seconds = time.monotonic() - started
        metrics.get_meter("planner.planning").create_histogram(
            "planning_run_active_seconds", unit="s"
        ).record(max(0, seconds), attributes())
        logger.info(
            "planning.run.finished",
            extra={
                "safe_event": "planning.run.finished",
                "outcome": run.outcome,
                "runId": run_id_context.get(),
                "graph": graph,
            },
        )
        for variable, token in reversed(tokens):
            variable.reset(token)


def failure_outcome(code):
    if code in {"TOOL_CALL_LIMIT", "candidate-tool-limit"}:
        return "tool-call-limit"
    if code in {"TIME_LIMIT", "candidate-time-limit"}:
        return "active-time-limit"
    return "error"


def finish_graph2(result):
    run = run_context.get()
    if run is not None:
        failure = result.get("failure") or {}
        run.outcome = (
            "success"
            if result.get("status") == "draft_ready"
            else failure_outcome(failure.get("code"))
        )
        run.active_seconds = result.get("active_execution_ms", 0) / 1000


async def model_request(call, model, **kwargs):
    """Wrap each actual provider attempt, not logical generation or retry loops."""
    outcome = "error"
    response = None
    with operation("planning.model", model=model) as span:
        try:
            response = await call(**kwargs)
            outcome = "success"
            return response
        except (TimeoutError, asyncio.CancelledError):
            outcome = "timeout" if not isinstance(asyncio.current_task(), type(None)) else "error"
            raise
        finally:
            increment("planning_model_calls_total", outcome=outcome, model=model)
            span.set_attribute("outcome", outcome)
            usage = getattr(response, "usage_metadata", None)
            if isinstance(response, dict):
                usage = response.get("usage")
            for label, gemini, compatible in (
                ("input", "prompt_token_count", "prompt_tokens"),
                ("output", "candidates_token_count", "completion_tokens"),
                ("total", "total_token_count", "total_tokens"),
            ):
                value = (
                    usage.get(compatible)
                    if isinstance(usage, dict)
                    else getattr(usage, gemini, None)
                )
                known = isinstance(value, int) and not isinstance(value, bool) and value >= 0
                if known:
                    span.set_attribute(f"gen_ai.usage.{label}_tokens", value)
                else:
                    increment("planning_model_usage_unknown_total", model=model, reason=label)
            # No trusted price schedule exists here. Missing cost is never recorded as zero.
            spend = response.get("cost_usd") if isinstance(response, dict) else None
            if (
                isinstance(spend, (float, int))
                and not isinstance(spend, bool)
                and math.isfinite(spend)
                and spend >= 0
            ):
                instrument, labels = counter("planning_model_spend_usd_total", model=model)
                instrument.add(spend, labels)
            else:
                metrics.get_meter("planner.planning").create_counter(
                    "planning_model_spend_usd_total"
                )
                increment("planning_model_usage_unknown_total", model=model, reason="cost")
                span.set_attribute("gen_ai.usage.cost_unknown", True)


@contextmanager
def tool_attempt(tool):
    # Local request/envelope checks are not the Core tool-structure validator.
    # Without an explicit validator verdict, use not-evaluated, never infer validity.
    with operation("planning.tool", tool=tool):
        try:
            yield
        finally:
            increment("planning_tool_attempts_total", tool=tool, structure="not-evaluated")


def observed_tool(function):
    @wraps(function)
    async def wrapped(self, *args, **kwargs):
        tool = kwargs.get("tool_name") or (args[1] if function.__name__ == "call" else args[0])
        allowed = {
            "get_profile",
            "search_places",
            "get_menu",
            "get_weather",
            "get_travel_time",
            "compute_cost",
            "validate_plan",
        }
        with tool_attempt(tool if tool in allowed else "unsupported"):
            return await function(self, *args, **kwargs)

    return wrapped


@contextmanager
def repair_round():
    increment("planning_repairs_total")
    with operation("planning.repair"):
        yield
