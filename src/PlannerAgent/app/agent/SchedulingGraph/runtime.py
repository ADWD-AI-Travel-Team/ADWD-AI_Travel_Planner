"""Shared execution limits and bounded external-call helpers."""

from __future__ import annotations

import asyncio
import logging
import time
from collections.abc import Awaitable, Callable, Mapping

from .contracts import (
    MAX_ACTIVE_EXECUTION_MS,
    MAX_TOOL_CALLS,
    ContextLoadError,
    ExternalCallResult,
    JsonObject,
    ModelInvocationError,
    ToolExecutionError,
)
from .state import AgentState
from .validation import _terminal_update

logger = logging.getLogger(__name__)


async def _call_external(
    state: AgentState,
    call: Callable[[], Awaitable[object]],
    *,
    operation: str,
    counts_as_tool: bool = False,
) -> ExternalCallResult:
    current_calls = state.get("tool_calls", 0)
    current_repairs = state.get("repair_rounds", 0)
    current_elapsed = state.get("active_execution_ms", 0)

    if counts_as_tool and current_calls >= MAX_TOOL_CALLS:
        update = _terminal_update(state, "TOOL_CALL_LIMIT", "The run reached 12 tool calls.")
        return ExternalCallResult(None, update)
    remaining_ms = MAX_ACTIVE_EXECUTION_MS - current_elapsed
    if remaining_ms <= 0:
        update = _terminal_update(
            state, "TIME_LIMIT", "The run reached 90 seconds of active execution."
        )
        return ExternalCallResult(None, update)

    started = time.monotonic()
    tool_calls = current_calls + int(counts_as_tool)
    try:
        result = await asyncio.wait_for(call(), timeout=remaining_ms / 1000)
    except TimeoutError:
        elapsed = int((time.monotonic() - started) * 1000)
        logger.error(
            "Graph 2 external operation timed out (run_id=%s, operation=%s, elapsed_ms=%s).",
            state.get("run_id", "unknown"),
            operation,
            elapsed,
        )
        update = _terminal_update(
            state, "TIME_LIMIT", f"{operation} exceeded the active-time limit."
        )
        update.update(
            tool_calls=tool_calls,
            repair_rounds=current_repairs,
            active_execution_ms=current_elapsed + elapsed,
        )
        return ExternalCallResult(None, update)
    except (ContextLoadError, ToolExecutionError, ModelInvocationError) as error:
        elapsed = int((time.monotonic() - started) * 1000)
        logger.error(
            "Graph 2 external operation failed (run_id=%s, operation=%s, error_type=%s, "
            "detail=%s, elapsed_ms=%s).",
            state.get("run_id", "unknown"),
            operation,
            type(error).__name__,
            " ".join(str(error).split())[:500],
            elapsed,
        )
        update = _terminal_update(state, f"{operation.upper()}_FAILED", str(error))
        update.update(
            tool_calls=tool_calls,
            repair_rounds=current_repairs,
            active_execution_ms=current_elapsed + elapsed,
        )
        return ExternalCallResult(None, update)

    elapsed = int((time.monotonic() - started) * 1000)
    return ExternalCallResult(
        result,
        {
            "tool_calls": tool_calls,
            "repair_rounds": current_repairs,
            "active_execution_ms": current_elapsed + elapsed,
        },
    )


def _result_object(value: object, operation: str) -> JsonObject:
    if not isinstance(value, Mapping):
        raise ToolExecutionError(f"{operation} returned a non-object result")
    return dict(value)


def _is_terminal(state: AgentState) -> bool:
    return state.get("status") in {"draft_ready", "limit_reached", "failed"}


def _time_node(
    node: Callable[[AgentState], Awaitable[AgentState]],
) -> Callable[[AgentState], Awaitable[AgentState]]:
    async def timed_node(state: AgentState) -> AgentState:
        started = time.monotonic()
        update = await node(state)
        node_elapsed_ms = int((time.monotonic() - started) * 1000)
        recorded_active_ms = update.get("active_execution_ms")
        if not isinstance(recorded_active_ms, int):
            recorded_active_ms = state.get("active_execution_ms", 0)
        active_ms = max(
            recorded_active_ms,
            state.get("active_execution_ms", 0) + node_elapsed_ms,
        )
        update["active_execution_ms"] = active_ms
        if active_ms >= MAX_ACTIVE_EXECUTION_MS and update.get("status") not in {
            "failed",
            "limit_reached",
        }:
            return {
                **update,
                **_terminal_update(
                    {**state, **update},
                    "TIME_LIMIT",
                    "The run reached 90 seconds of active execution.",
                ),
                "active_execution_ms": active_ms,
            }
        return update

    return timed_node
