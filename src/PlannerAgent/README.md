# PlannerAgent

Python agent with RabbitMQ integration and an experimental Graph 1 candidate
workflow. The current model adapter is restricted to synthetic demonstration
data and is not suitable for real traveler data.

## Structure

```text
app/
  api/health.py                 Liveness and RabbitMQ readiness endpoints
  agent/graph1_runtime.py       Synthetic-only Graph 1 workflow and Core client
  integrations/core_client.py   Configuration-only Core API placeholder
  messaging/                    aio-pika connection, publisher protocol/implementation, consumer, routes
  observability/                Logging, OpenTelemetry metrics and tracing
  config.py                     Pydantic Settings
  main.py                       FastAPI app and lifecycle management
tests/                           Unit and opt-in RabbitMQ integration tests
Dockerfile
docker-compose.yml
pyproject.toml
```

## Stack

Python 3.12+, FastAPI, Pydantic v2, LangChain, LangGraph, aio-pika,
RabbitMQ, OpenTelemetry, pytest, and Ruff.

## Configuration

Copy `.env.example` to `.env` and replace the local RabbitMQ password:

```powershell
Copy-Item .env.example .env
```

The Compose file supplies RabbitMQ's container DNS name (`rabbitmq`) to the
Agent. The OTLP exporter is disabled unless
`OTEL_EXPORTER_OTLP_ENDPOINT` is set.

| Variable | Purpose |
| --- | --- |
| `RABBITMQ_DEFAULT_USER`, `RABBITMQ_DEFAULT_PASS` | Local RabbitMQ credentials |
| `RABBITMQ_URL` | AMQP URL; Compose overrides it to use `rabbitmq` service DNS |
| `RABBITMQ_EXCHANGE` | Direct exchange shared with Core API; defaults to `ai-travel-events` |
| `LLM_PROVIDER_API_KEY`, `LLM_MODEL_NAME` | Gemini credentials and model for the synthetic demo; set the key through a secret store, not chat or source control |
| `GRAPH1_CORE_URL` | HTTPS URL of Core as reachable from the agent; `localhost` inside a container means the agent container itself |
| `GRAPH1_WORKER_SECRET` | Dedicated Core worker secret, matching Core's `Graph1__WorkerSecret` and distinct from its MCP secret |
| `GRAPH1_SYNTHETIC_DEMO` | Opt in to the synthetic-only worker; defaults to `false` |
| `OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT` | OpenTelemetry resource and optional OTLP endpoint |

The `ai-travel-events` direct exchange matches the Core API publisher.
The durable `planner-agent.events` queue binds to the
`PlanningRequestedIntegrationEvent`,
`PlanningChangedToAwaitingConfirmationIntegrationEvent`, and
`PlanningCompletedIntegrationEvent` routing keys. Routing keys must match the
.NET event type names. The Graph 1 handler validates the run ID, correlation ID and schema version.
The exchange has a durable
`planner-agent.dead` dead-letter queue. The consumer manually
acknowledges handled messages, retries handler failures with bounded exponential
delay, and rejects exhausted deliveries so RabbitMQ routes them to the
dead-letter queue.

## Docker Compose

From this directory, after creating `.env`:

```sh
docker compose up --build
```

The Agent listens at `http://localhost:8000`; `/health` is liveness and
`/health/ready` reports readiness after RabbitMQ connects and topology is
declared. RabbitMQ's management UI is at `http://localhost:15672`, using the
credentials from `.env`. AMQP and management ports bind to localhost. The
`rabbitmq-data` volume preserves broker data. Stop the services with
`docker compose down`.

The Compose network is named with `PLANNER_AGENT_NETWORK_NAME` (default
`planner-agent-network`). It can be attached to a future Core System
Compose deployment by configuring that deployment to use the same external
network.

To run the RabbitMQ round-trip integration test in the running Agent container:

```sh
docker compose exec -e RUN_RABBITMQ_INTEGRATION=1 agent \
  pytest -q tests/test_rabbitmq_integration.py
```

## Local development

Create and activate a Python 3.12+ virtual environment, then install the
project and development dependencies:

```sh
python -m venv .venv
# Windows PowerShell:
.\.venv\Scripts\Activate.ps1
pip install -e ".[dev]"
```

Start RabbitMQ with Compose, then run FastAPI locally:

```sh
uvicorn app.main:app --reload
```

For a host-run Agent, set `RABBITMQ_URL` to use `localhost` instead of Docker's
`rabbitmq` service name, for example
`amqp://project_planner:your-local-password@localhost:5672/`.

Run unit tests and Ruff:

```sh
pytest -q
ruff check .
ruff format --check .
```

The live RabbitMQ integration test is skipped unless
`RUN_RABBITMQ_INTEGRATION=1` is set. Run it with a reachable broker after
setting that variable.

## Graph 1 synthetic demo limitations

The worker calls Gemini only with a constant synthetic prompt. It requires a
test database containing one `traveler-1` with interest `history`, the date
`2026-12-20`, and exactly eight eligible places `p001` through `p008` named
`Synthetic museum 1` through `Synthetic museum 8`. Other data is rejected
before the provider call. No real profile, visited IDs, menu or prices are sent.
The tests construct this fixture in an isolated PostgreSQL container. An
opt-in test exercises the API, outbox, RabbitMQ and Python worker through
confirmation with a fake model; there is not yet a standalone fixture-seeding
workflow or live broker-to-Gemini demo.

Use only an isolated test database and broker. Apply migrations only with
explicit approval, and enable PostgreSQL `track_commit_timestamp` only in that
test instance. Core must be reachable over trusted HTTPS and use the same
dedicated worker secret. The Core recovery job fails unclaimed commands after
five minutes and expired leases rather than rerunning model calls. The full
active-time ledger remains open.

To repeat the synthetic end-to-end test, start a disposable loopback-only
RabbitMQ broker with synthetic credentials, prepare the Python environment
above, and set `GRAPH1_E2E_AMQP_URL` to that broker and `GRAPH1_E2E_PYTHON` to
the Python executable. From the repository root run:

```powershell
dotnet test --no-build --filter "FullyQualifiedName~Feature4Graph1FullIntegrationTests"
```

The test starts its own disposable PostgreSQL container, uses a temporary
self-signed certificate and a unique broker exchange, and substitutes a fake
model by default. To explicitly test live Gemini with the same synthetic-only
fixture, configure `LLM_PROVIDER_API_KEY` and `LLM_MODEL_NAME` locally in
`.env` and set `GRAPH1_E2E_MODEL=live` before running the test. This may incur
provider usage charges; never paste credentials into chat. The live test has
not yet been verified.

GitHub Actions runs Ruff checks in the `lint` job and runs all PlannerAgent
tests, including the RabbitMQ round-trip test against a service container, in
the `test` job.

## Current lifecycle

FastAPI startup opens a robust aio-pika connection, declares the direct
exchange, durable work queue, dead-letter queue, and bindings, then starts the
consumer in a background task. The consumer decodes the .NET `IntegrationEvent`
base fields into one of three concrete planning event types and dispatches each
event through `EventDispatcher`. Event names are mapped to Pydantic event models
and handler classes during startup. The completed-event handler invokes sample
email and notification functions that print messages; they do not send real
email or notifications. Shutdown cancels the consumer task and closes the
RabbitMQ connection and OpenTelemetry providers.

Example registration:

```python
dispatcher.register(
    "PlanningCompletedIntegrationEvent",
    PlanningCompletedIntegrationEvent,
    PlanningCompletedIntegrationEventHandler,
)
```
