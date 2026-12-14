from __future__ import annotations

import json

import httpx
import pytest

from app.agent.mcp_client import HttpPlanningToolClient
from app.agent.SchedulingGraph.contracts import ToolExecutionError

RUN_ID = "11111111-1111-1111-1111-111111111111"
MCP_SECRET = "test-mcp-secret"


@pytest.mark.asyncio
async def test_http_client_posts_mcp_envelope_and_returns_tool_result() -> None:
    requests: list[httpx.Request] = []

    def handle_request(request: httpx.Request) -> httpx.Response:
        requests.append(request)
        return httpx.Response(
            200,
            headers={"content-type": "application/json"},
            json={
                "toolName": "get_weather",
                "result": {"days": [], "publicHolidays": []},
            },
        )

    http_client = httpx.AsyncClient(transport=httpx.MockTransport(handle_request))
    client = HttpPlanningToolClient(
        base_url="https://core.example/api/",
        secret_key=MCP_SECRET,
        http_client=http_client,
    )

    result = await client.call(
        RUN_ID,
        "get_weather",
        {"startDate": "2026-12-20", "endDate": "2026-12-20"},
    )

    request = requests[0]
    request_body = json.loads(request.content)
    assert str(request.url) == "https://core.example/api/mcp/tools"
    assert request.headers["X-MCP-Secret-Key"] == MCP_SECRET
    assert request.headers["Accept"] == "application/json"
    assert request_body == {
        "runId": RUN_ID,
        "toolName": "get_weather",
        "arguments": {"startDate": "2026-12-20", "endDate": "2026-12-20"},
    }
    assert MCP_SECRET not in request.url.query.decode()
    assert result == {"days": [], "publicHolidays": []}
    await http_client.aclose()


@pytest.mark.asyncio
async def test_http_client_surfaces_core_problem_details() -> None:
    async def handle_request(request: httpx.Request) -> httpx.Response:
        return httpx.Response(
            503,
            headers={"content-type": "application/problem+json"},
            json={
                "code": "tool-data-unavailable",
                "detail": "The requested weather data is unavailable.",
            },
        )

    http_client = httpx.AsyncClient(transport=httpx.MockTransport(handle_request))
    client = HttpPlanningToolClient(
        base_url="https://core.example",
        secret_key=MCP_SECRET,
        http_client=http_client,
    )

    with pytest.raises(ToolExecutionError, match="503 \\(tool-data-unavailable\\)"):
        await client.call(RUN_ID, "get_weather", {"startDate": "2026-12-20"})
    await http_client.aclose()


@pytest.mark.asyncio
async def test_http_client_rejects_noncanonical_run_ids_and_unsupported_tools() -> None:
    http_client = httpx.AsyncClient(transport=httpx.MockTransport(lambda _: httpx.Response(200)))
    client = HttpPlanningToolClient(
        base_url="https://core.example",
        secret_key=MCP_SECRET,
        http_client=http_client,
    )

    with pytest.raises(ToolExecutionError, match="canonical UUID"):
        await client.call("run-001", "get_weather", {})
    with pytest.raises(ToolExecutionError, match="Unsupported MCP tool"):
        await client.call(RUN_ID, "execute_arbitrary_code", {})
    await http_client.aclose()


def test_http_client_rejects_insecure_nonlocal_mcp_endpoint() -> None:
    with pytest.raises(ToolExecutionError, match="require HTTPS"):
        HttpPlanningToolClient(
            base_url="http://core.example",
            secret_key=MCP_SECRET,
        )
