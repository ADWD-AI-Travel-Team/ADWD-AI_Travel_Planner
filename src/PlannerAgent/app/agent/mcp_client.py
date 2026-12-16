"""HTTP client for the Core API MCP tool endpoint."""

from __future__ import annotations

import asyncio
import logging
import time
from collections.abc import Mapping
from urllib.parse import urlsplit
from uuid import UUID

import httpx
from pydantic import SecretStr

from app.agent.SchedulingGraph.contracts import (
    JsonObject,
    PlanningToolClient,
    ToolExecutionError,
)
from app.config import Settings, core_ssl_verify

_MCP_TOOL_NAMES = frozenset(
    {
        "get_profile",
        "search_places",
        "get_menu",
        "get_travel_time",
        "get_weather",
        "compute_cost",
        "validate_plan",
    }
)
_LOCAL_HOSTS = frozenset({"localhost", "127.0.0.1", "::1"})
logger = logging.getLogger(__name__)


class HttpPlanningToolClient(PlanningToolClient):
    def __init__(
        self,
        *,
        base_url: str,
        secret_key: str,
        timeout_seconds: float = 10.0,
        environment: str = "development",
        http_client: httpx.AsyncClient | None = None,
        ca_file: str | None = None,
    ) -> None:
        if not secret_key.strip():
            raise ToolExecutionError("GRAPH1_WORKER_SECRET is required")
        endpoint = _mcp_endpoint(base_url, environment)
        self._endpoint = endpoint
        self._base_url = base_url.rstrip("/")
        self._secret_key = secret_key
        self._run_id: str | None = None
        self._lease_id: str | None = None
        self._fencing_token: str | None = None
        self._capability: str | None = None
        self._heartbeat_task: asyncio.Task[None] | None = None
        self._heartbeat_error: ToolExecutionError | None = None
        self._http_client = (
            http_client
            if http_client is not None
            else httpx.AsyncClient(
                timeout=timeout_seconds,
                follow_redirects=False,
                verify=core_ssl_verify(ca_file),
            )
        )
        self._owns_http_client = http_client is None

    @classmethod
    def from_settings(
        cls,
        settings: Settings,
        *,
        http_client: httpx.AsyncClient | None = None,
    ) -> HttpPlanningToolClient:
        # Core authenticates every worker-facing endpoint (internal operations and
        # /mcp/tools) against Graph1:WorkerSecret, never against MCP:SecretKey.
        secret_key = _secret_value(settings.graph1_worker_secret)
        if not settings.core_api_base_url or secret_key is None:
            raise ToolExecutionError(
                "CORE_API_BASE_URL and GRAPH1_WORKER_SECRET are required for MCP tool calls"
            )
        return cls(
            base_url=settings.core_api_base_url,
            secret_key=secret_key,
            timeout_seconds=settings.mcp_timeout_seconds,
            environment=settings.environment,
            http_client=http_client,
            ca_file=settings.core_ca_file,
        )

    async def call(
        self,
        run_id: str,
        tool_name: str,
        arguments: JsonObject,
    ) -> JsonObject:
        if tool_name not in _MCP_TOOL_NAMES:
            raise ToolExecutionError("Unsupported MCP tool name")
        _validate_run_id(run_id)

        request_body = {
            "runId": run_id,
            "toolName": tool_name,
            "arguments": arguments,
        }
        if self._heartbeat_error is not None:
            raise self._heartbeat_error
        headers = {
            "Accept": "application/json",
            "X-MCP-Secret-Key": self._secret_key,
        }
        if self._run_id is not None:
            if run_id != self._run_id:
                raise ToolExecutionError("MCP lease is bound to a different run")
            headers.update(
                {
                    "X-Worker-Stage": "graph2",
                    "X-Run-Capability": self._capability or "",
                    "X-Lease-Id": self._lease_id or "",
                    "X-Fencing-Token": self._fencing_token or "",
                }
            )
        started = time.monotonic()
        try:
            response = await self._http_client.post(
                self._endpoint,
                json=request_body,
                headers=headers,
                follow_redirects=False,
            )
        except httpx.HTTPError as error:
            logger.error(
                "MCP tool request failed (run_id=%s, tool=%s, error_type=%s).",
                run_id,
                tool_name,
                type(error).__name__,
            )
            raise ToolExecutionError(f"MCP HTTP request failed ({type(error).__name__})") from error

        if response.status_code != 200:
            problem = _problem_error(response)
            logger.warning(
                "MCP tool request rejected (run_id=%s, tool=%s, status=%s, detail=%s).",
                run_id,
                tool_name,
                response.status_code,
                " ".join(str(problem).split())[:300],
            )
            raise problem
        content_type = response.headers.get("content-type", "").split(";", 1)[0].strip().lower()
        if content_type != "application/json":
            raise ToolExecutionError("MCP endpoint returned an unexpected content type")
        try:
            envelope = response.json()
        except ValueError as error:
            raise ToolExecutionError("MCP endpoint returned invalid JSON") from error
        result = envelope.get("result") if isinstance(envelope, Mapping) else None
        if (
            not isinstance(envelope, Mapping)
            or envelope.get("toolName") != tool_name
            or not isinstance(result, Mapping)
        ):
            logger.error(
                "MCP tool returned invalid response envelope (run_id=%s, tool=%s, status=%s).",
                run_id,
                tool_name,
                response.status_code,
            )
            raise ToolExecutionError("MCP endpoint returned an invalid response envelope")
        logger.info(
            "MCP tool request completed (run_id=%s, tool=%s, status=%s, elapsed_ms=%s).",
            run_id,
            tool_name,
            response.status_code,
            int((time.monotonic() - started) * 1000),
        )
        return dict(result)

    async def claim_graph2(self, run_id: str) -> None:
        _validate_run_id(run_id)
        if self._run_id is not None:
            raise ToolExecutionError("A Graph 2 lease has already been claimed")
        url = f"{self._base_url}/internal/agent/runs/{run_id}/graph2-claims"
        try:
            response = await self._http_client.post(
                url,
                json={},
                headers={
                    "Accept": "application/json",
                    "X-MCP-Secret-Key": self._secret_key,
                },
                follow_redirects=False,
            )
        except httpx.HTTPError as error:
            logger.error(
                "Graph 2 lease claim request failed (run_id=%s, error_type=%s).",
                run_id,
                type(error).__name__,
            )
            raise ToolExecutionError(
                f"Graph 2 claim request failed ({type(error).__name__})"
            ) from error
        if response.status_code != 200:
            problem = _problem_error(response)
            logger.warning(
                "Graph 2 lease claim rejected (run_id=%s, status=%s, detail=%s).",
                run_id,
                response.status_code,
                " ".join(str(problem).split())[:300],
            )
            raise problem
        try:
            claim = response.json()
            lease_id = str(UUID(claim["leaseId"]))
            fence = str(claim["fencingToken"])
            capability = claim["capability"]
            if not isinstance(capability, str) or not capability.strip() or int(fence) < 1:
                raise ValueError("invalid claim")
        except (KeyError, TypeError, ValueError) as error:
            raise ToolExecutionError("Core returned an invalid Graph 2 lease") from error
        self._run_id = run_id
        self._lease_id = lease_id
        self._fencing_token = fence
        self._capability = capability
        self._heartbeat_task = asyncio.create_task(self._renew_lease())
        logger.info("Graph 2 lease claimed (run_id=%s).", run_id)

    async def _renew_lease(self) -> None:
        assert self._run_id is not None
        url = f"{self._base_url}/internal/agent/runs/{self._run_id}/lease-renewals"
        headers = {
            "Accept": "application/json",
            "X-MCP-Secret-Key": self._secret_key,
            "X-Worker-Stage": "graph2",
            "X-Run-Capability": self._capability or "",
            "X-Lease-Id": self._lease_id or "",
            "X-Fencing-Token": self._fencing_token or "",
        }
        try:
            while True:
                await asyncio.sleep(10)
                response = await self._http_client.post(
                    url, json={}, headers=headers, follow_redirects=False
                )
                if response.status_code != 200:
                    raise _problem_error(response)
        except asyncio.CancelledError:
            raise
        except (httpx.HTTPError, ToolExecutionError) as error:
            self._heartbeat_error = (
                error
                if isinstance(error, ToolExecutionError)
                else ToolExecutionError(f"Graph 2 lease renewal failed ({type(error).__name__})")
            )
            logger.warning(
                "Graph 2 worker lease renewal failed (run_id=%s, error_type=%s, detail=%s).",
                self._run_id,
                type(error).__name__,
                " ".join(str(error).split())[:300],
            )

    async def aclose(self) -> None:
        if self._heartbeat_task is not None:
            self._heartbeat_task.cancel()
            await asyncio.gather(self._heartbeat_task, return_exceptions=True)
        if self._owns_http_client:
            await self._http_client.aclose()


def _mcp_endpoint(base_url: str, environment: str) -> str:
    parsed = urlsplit(base_url)
    if (
        parsed.scheme not in {"http", "https"}
        or not parsed.hostname
        or parsed.username is not None
        or parsed.password is not None
        or parsed.query
        or parsed.fragment
    ):
        raise ToolExecutionError("CORE_API_BASE_URL must be an absolute HTTP(S) URL")
    if parsed.scheme != "https" and (
        environment.lower() != "development" or parsed.hostname not in _LOCAL_HOSTS
    ):
        raise ToolExecutionError("MCP requests require HTTPS outside localhost development")
    return f"{base_url.rstrip('/')}/mcp/tools"


def _validate_run_id(run_id: str) -> None:
    try:
        canonical_uuid = str(UUID(run_id))
    except ValueError as error:
        raise ToolExecutionError("MCP run ID must be a canonical UUID") from error
    if canonical_uuid != run_id.lower():
        raise ToolExecutionError("MCP run ID must be a canonical UUID")


def _problem_error(response: httpx.Response) -> ToolExecutionError:
    code = "unknown-error"
    detail = ""
    try:
        problem = response.json()
    except ValueError:
        problem = None
    if isinstance(problem, Mapping):
        response_code = problem.get("code")
        response_detail = problem.get("detail")
        if isinstance(response_code, str) and response_code:
            code = response_code
        if isinstance(response_detail, str) and response_detail:
            detail = response_detail[:300]
    message = f"MCP tool call failed with HTTP {response.status_code} ({code})"
    if detail:
        message = f"{message}: {detail}"
    return ToolExecutionError(message)


def _secret_value(value: SecretStr | None) -> str | None:
    if value is None:
        return None
    return value.get_secret_value()
