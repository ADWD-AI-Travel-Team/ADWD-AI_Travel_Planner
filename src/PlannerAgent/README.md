# PlannerAgent

Python agent with RabbitMQ integration and an experimental Graph 1 candidate
workflow. Gemini is restricted to synthetic data. An opt-in local Ollama adapter
supports the Graph 1 planning-data projection. One manual run against a shared
development database reached candidate confirmation; the full range of Graph 1
inputs has not been verified.

## Team quick start (Windows)

Each teammate should use the same committed Graph 1 branch and their own local
configuration. Never share credentials through Git or chat; a Gemini API key
that has appeared in chat must be revoked and replaced in
[Google AI Studio](https://aistudio.google.com/apikey).

The quickest runnable workflow is the isolated end-to-end test. It starts
Core and the actual Python worker, uses temporary PostgreSQL and RabbitMQ
containers, and confirms a synthetic candidate selection. It does **not**
require a shared database or migration on that database. Docker Desktop must
be running. From the repository root in PowerShell:

```powershell
dotnet restore
dotnet build --no-restore
Set-Location 'src\PlannerAgent'
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e ".[dev]"
Set-Location ..\..
python .\scripts\test-graph1-synthetic.py
```

The default test uses a fake model and runs the candidate flow and the Core
consumer loop regression; it does not display a travel-planning UI. The script
starts a temporary loopback-only broker, and the test creates its own
PostgreSQL container. Both are cleaned up after the test. The first run may
need Docker to download images.

To try Gemini with the same synthetic-only fixture, create
`src\PlannerAgent\.env` locally from `.env.example` if it does not exist,
then set these fields **locally**, never in a shared file:

```dotenv
LLM_PROVIDER_API_KEY=<your-new-private-key>
LLM_MODEL_NAME=gemini-3.5-flash-lite
```

Check model availability and pricing for your Google project. The user
reported a successful live test with the synthetic fixture; usage may incur
charges. Then run:

```powershell
python .\scripts\test-graph1-synthetic.py --model live
```

This mode sends the fixed synthetic prompt to Google. A successful test does
not demonstrate support for real traveler data.

### Local model experiment

Install Ollama locally, download `qwen2.5:3b`, and use Ollama 0.40.22 or later.
Before using any actual traveler data, disable Ollama cloud features as
described in the [Ollama FAQ](https://docs.ollama.com/faq), restart the service,
and verify that it is a trusted service running on this machine. Do not expose
its unauthenticated API to other machines or use remote/cloud model aliases.
The adapter connects only to `127.0.0.1:11434`, bypasses proxy settings and
checks local model metadata before sending a prompt.

To exercise the local model with the same isolated synthetic fixture:

```powershell
python .\scripts\test-graph1-synthetic.py --model local
```

To test the full Core-to-worker flow with the PO place and menu dataset and a
synthetic traveler, import the dataset into the test's disposable PostgreSQL
container instead of the shared database:

```powershell
python .\scripts\test-graph1-synthetic.py --model local --dataset po
```

Both tests clean up their temporary database and broker. They do not prove
that every Supabase deployment, traveler profile or model output will work.

For a host-run worker, configure `GRAPH1_LOCAL_MODEL_ENABLED=true`,
`GRAPH1_SYNTHETIC_DEMO=false` and `GRAPH1_LOCAL_MODEL_NAME=qwen2.5:3b` in the
local `.env`, alongside the existing Core, broker and worker credentials. Run
the agent on the same host as Ollama: `127.0.0.1` inside the agent container
does not reach an Ollama service on the host. Do not enable both modes.

The local adapter sends only the allowed Graph 1 fields to the local model.
It requests an 8192-token context without truncation and fails explicitly if
the provider cannot process the request. Core still validates every model
proposal and its references. The 90-second limit remains a wall-clock cap after
claim, not the full contract's active-time ledger. Performance and output
quality vary by model, hardware and group size; a passing synthetic test is not
proof that all real inputs will succeed.

### Shared database migrations

The isolated workflow above applies migrations only to its temporary database.
For a shared development database, coordinate a maintenance window, confirm the
exact project and database with the owner, and verify a restorable backup first.
The Graph 1 migrations add tables, columns and triggers; review *all* pending
migrations, including any earlier unrelated ones. Do not run these commands
against production or an unknown database.

From `src\WebApi`, set `ConnectionStrings__DefaultConnection` securely in the
current PowerShell process. The design-time EF factory reads this environment
variable or local `appsettings.Development.json`; it does not read .NET user
secrets. Do not paste credentials into chat or commit them.

```powershell
Set-Location 'src\WebApi'
$secret = Read-Host 'Shared development DB connection string' -AsSecureString
$env:ConnectionStrings__DefaultConnection = [System.Net.NetworkCredential]::new('', $secret).Password
dotnet ef migrations list --project '..\Infrastructure' --startup-project '.'
dotnet ef migrations script 0 '20261213181651_AddGraph1WorkerStart' --idempotent --project '..\Infrastructure' --startup-project '.' --output "$env:TEMP\graph1-migrations-review.sql"
```

Check the script and the migration history with the database owner. The last
Graph 1 migration in this branch is `20261213181651_AddGraph1WorkerStart`.
**Stop if the database has any migration applied after that target:** updating
to an older migration can roll back later migrations. Resolve branch and schema
compatibility with the team before proceeding. Once the owner explicitly
approves the exact target and the pending SQL:

```powershell
dotnet ef database update '20261213181651_AddGraph1WorkerStart' --project '..\Infrastructure' --startup-project '.'
dotnet ef migrations list --project '..\Infrastructure' --startup-project '.'
Remove-Item Env:\ConnectionStrings__DefaultConnection
```

Updating to that migration also applies any earlier pending migrations.
Verify the result and existing application behavior with the team. Schema
migration alone does not make the synthetic worker usable with real data.

Graph 1 creation also requires PostgreSQL `track_commit_timestamp` to be on.
Ask the DBA to check `SHOW track_commit_timestamp;` on the intended database.
Do not change it on a shared instance without separate approval and a restart
plan. The Core recovery job runs automatically; when the setting is off it
marks unclaimed collecting runs as failed. Coordinate Core deployment as well
as migration to avoid affecting teammates.

### Coordinating a shared development database

The outbox and recovery jobs start with Core and operate on the configured
database. The outbox job does not provide a cross-instance claim or broker
affinity. Do not run multiple Core instances against a shared database with
separate local brokers: one instance could publish another user's command to
the wrong broker. Until that is addressed, coordinate one Core/agent/broker
stack for the shared database, or use separate development databases.

Core and the agent must use the same RabbitMQ exchange and matching broker
credentials. Start the agent first so its queue is bound before Core publishes
commands. If overriding the exchange, set `RabbitMQ__ExchangeName` for Core
and `RABBITMQ_EXCHANGE` for the agent to the same value; choose distinct queue
names for separate stacks. Environment variables set in a terminal do not
persist across new terminals. Keep credentials in local secret storage and
never copy them into the repository or chat.

The Graph 1 confirmation endpoint saves the selected and pinned place IDs
and returns `candidates_confirmed`. Graph 2 starts on
`PlacesConfirmedIntegrationEvent`, loads the persisted confirmed-place and
group-context assets, and runs the dependency-injected itinerary graph for the
event's `runId`.

## Structure

```text
app/
  api/health.py                 Liveness and RabbitMQ readiness endpoints
  agent/
    graph1_runtime.py           Synthetic-only Graph 1 workflow and Core client
    mcp_client.py               Authenticated HTTP client for Core MCP tools
    SchedulingGraph/
      cloudinary_storage.py    Confirmed run/context JSON adapters
      contracts.py             Graph adapters, limits, and itinerary schema
      context_nodes.py         Run context, confirmed context, and weather nodes
      gemini_provider.py       Gemini itinerary model
      graph.py                 LangGraph assembly and routing
      itinerary_nodes.py       Schedule, tool, and validation nodes
      runtime.py               Bounded calls and execution-time accounting
      state.py                 Typed Graph 2 state
      validation.py            Context and itinerary validation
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
RabbitMQ, OpenTelemetry, Gemini, Cloudinary, pytest, and Ruff.

## Configuration

Copy `.env.example` to `.env` and replace the local RabbitMQ password:

```powershell
Copy-Item .env.example .env
```

The Compose file supplies RabbitMQ's container DNS name (`rabbitmq`) to the
Agent. Gemini credentials are used by `GeminiItineraryModel`; Cloudinary
credentials are used by the private JSON storage adapters. Cloudinary assets
are downloaded as authenticated raw JSON resources. The OTLP exporter is
disabled unless `OTEL_EXPORTER_OTLP_ENDPOINT` is set.

| Variable | Purpose |
| --- | --- |
| `RABBITMQ_DEFAULT_USER`, `RABBITMQ_DEFAULT_PASS` | Local RabbitMQ credentials |
| `RABBITMQ_URL` | AMQP URL; Compose overrides it to use `rabbitmq` service DNS |
| `RABBITMQ_EXCHANGE` | Direct exchange shared with Core API; defaults to `ai-travel-events` |
| `LLM_PROVIDER_API_KEY`, `LLM_MODEL_NAME` | Gemini credentials and model for the synthetic demo; set the key through a secret store, not chat or source control |
| `GRAPH1_CORE_URL` | HTTPS URL of Core as reachable from the agent; `localhost` inside a container means the agent container itself |
| `GRAPH1_WORKER_SECRET` | Dedicated Core worker secret, matching Core's `Graph1__WorkerSecret` and distinct from its MCP secret |
| `GRAPH1_SYNTHETIC_DEMO` | Opt in to the synthetic-only worker; defaults to `false` |
| `GRAPH1_LOCAL_MODEL_ENABLED`, `GRAPH1_LOCAL_MODEL_NAME` | Opt in to the local Ollama worker and select a locally installed model; disabled by default |
| `CORE_API_BASE_URL` | Core API base URL; MCP endpoint is `/mcp/tools` |
| `MCP_SECRET_KEY` | Server-only secret sent in `X-MCP-Secret-Key`; never expose to clients |
| `MCP_TIMEOUT_SECONDS` | HTTP timeout for MCP requests; defaults to 10 seconds |
| `GEMINI_API_KEY`, `GEMINI_MODEL_NAME` | Gemini itinerary generation, tool selection, and revision |
| `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY`, `CLOUDINARY_API_SECRET` | Authenticated Cloudinary access |
| `CLOUDINARY_DELIVERY_TYPE` | Cloudinary raw asset delivery type; defaults to `authenticated` |
| `OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT` | OpenTelemetry resource and optional OTLP endpoint |

The `ai-travel-events` direct exchange matches the Core API publisher.
The durable `planner-agent.events` queue binds to the
`PlanningRequestedIntegrationEvent`,
`PlanningChangedToAwaitingConfirmationIntegrationEvent`,
`PlacesConfirmedIntegrationEvent`, and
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

The synthetic Gemini worker calls Gemini only with a constant synthetic prompt. It requires a
test database containing one `traveler-1` with interest `history`, the date
`2026-12-20`, and exactly eight eligible places `p001` through `p008` named
`Synthetic museum 1` through `Synthetic museum 8`. Other data is rejected
before the provider call. No real profile, visited IDs, menu or prices are sent.
The tests construct this fixture in an isolated PostgreSQL container. An
opt-in test exercises the API, outbox, RabbitMQ and Python worker through
confirmation with a fake model, live Gemini, or the local model. There is not
yet a standalone fixture-seeding workflow.

Use only an isolated test database and broker for this demo. Apply migrations
only with explicit approval. Enabling PostgreSQL `track_commit_timestamp` on a
shared database requires separate DBA approval. Core must be reachable over
trusted HTTPS and use the same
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
provider usage charges; never paste credentials into chat.

GitHub Actions runs Ruff checks in the `lint` job and runs all PlannerAgent
tests, including the RabbitMQ round-trip test against a service container, in
the `test` job.

## Current lifecycle

FastAPI startup opens a robust aio-pika connection, declares the direct
exchange, durable work queue, dead-letter queue, and bindings, then starts the
consumer in a background task. The consumer decodes the .NET `IntegrationEvent`
base fields into concrete event types and dispatches them through
`EventDispatcher`. Event names are mapped to Pydantic event models and handler
factories during startup. The places-confirmed handler requires `runId`, builds
Graph 2's production adapters from settings, and invokes the graph with that
run ID. The completed-event handler invokes sample email and notification
functions that print messages; they do not send real email or notifications.
Shutdown cancels the consumer task and closes the RabbitMQ connection and
OpenTelemetry providers.

## Graph 2 orchestration

`app.agent.SchedulingGraph.graph.build_planning_graph(dependencies)` assembles the confirmed
context, weather, schedule generation, tool use, schema validation, bounded
revisions, and final plan validation flow. The first `planning_tools_node`
call selects tool order before the initial schedule exists; the model may
select `none` if it needs no additional planning data. It does not execute
tools. `repair_itinerary_node` then generates and schema-checks the initial
schedule. The next `planning_tools_node` call executes saved choices against
that schedule. A `none` selection skips optional travel-time lookup, but the
backend still computes cost when needed for the required `costSummary`.
Later tool passes may also select `none`. Each selected tool can be called at
most once per invocation with backend-built arguments. The builder requires
explicit adapters for
trusted run-context loading, private cloud JSON loading, the Core MCP tools,
and model generation, tool selection, and revision. This keeps credentials
and I/O outside the graph and allows tests to supply fake adapters.
Contracts, node implementations, execution limits, and validation are kept in
separate modules so the graph assembly remains focused on routing.

`GeminiItineraryModel` implements the model contract and requests structured
JSON; every returned itinerary is still validated by the graph's backend
schema and reference checks. `CloudinaryRunContextLoader` reads
`<run_id>_group_context.json`, and `CloudinaryConfirmedContextStore` reads the
trusted `<run_id>_confirmed_places` asset. The group-context JSON uses
`runId`, `tripRequest`, `travelerAliases`, `travelerInterests`, `memberCaps`,
and `groupBudgetVnd`, with optional `toolCalls`, `repairRounds`, and
`activeExecutionMs` counters.

`HttpPlanningToolClient` calls Core's `POST /mcp/tools` endpoint with the
server-only `X-MCP-Secret-Key` header and returns the selected tool's `result`.
It accepts the seven allowlisted MCP tool names, requires canonical UUID run
IDs, and requires HTTPS except for localhost development. The MCP client is
available for injection into `GraphDependencies`. The
`PlacesConfirmedIntegrationEvent` handler invokes Graph 2 with the event's
`runId`; after successful plan validation, it publishes a
`PlanningCompletedIntegrationEvent` containing the `runId`. Draft persistence
and returning the draft to Core remain outside this event handler. Core must
still authorize the run for each MCP request.

Example registration:

```python
dispatcher.register(
    "PlanningCompletedIntegrationEvent",
    PlanningCompletedIntegrationEvent,
    PlanningCompletedIntegrationEventHandler,
)
```
