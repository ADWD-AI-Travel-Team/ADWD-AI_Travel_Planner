# PlannerAgent

Infrastructure-only Python service foundation for a future integration with
the ASP.NET Core system. No travel-planning behavior, prompts, graph logic, or
Core API calls are implemented.

## Structure

```text
app/
  api/health.py                 Liveness and RabbitMQ readiness endpoints
  agent/                        Typed state and placeholder LangGraph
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
Agent. `LLM_PROVIDER_API_KEY` and `LLM_MODEL_NAME` are reserved configuration
only; no LLM client is initialized. The OTLP exporter is disabled unless
`OTEL_EXPORTER_OTLP_ENDPOINT` is set.

| Variable | Purpose |
| --- | --- |
| `RABBITMQ_DEFAULT_USER`, `RABBITMQ_DEFAULT_PASS` | Local RabbitMQ credentials |
| `RABBITMQ_URL` | AMQP URL; Compose overrides it to use `rabbitmq` service DNS |
| `RABBITMQ_EXCHANGE` | Direct exchange shared with Core API; defaults to `ai-travel-events` |
| `LLM_PROVIDER_API_KEY`, `LLM_MODEL_NAME` | Reserved for a future model integration |
| `OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT` | OpenTelemetry resource and optional OTLP endpoint |

The `ai-travel-events` direct exchange matches the Core API publisher.
The durable `planner-agent.events` queue binds to the
`PlanningRequestedIntegrationEvent`,
`PlanningChangedToAwaitingConfirmationIntegrationEvent`, and
`PlanningCompletedIntegrationEvent` routing keys. Routing keys must match the
.NET event type names. The Python event classes keep business fields in an open
payload until the Core event contracts are confirmed. The exchange has a durable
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
