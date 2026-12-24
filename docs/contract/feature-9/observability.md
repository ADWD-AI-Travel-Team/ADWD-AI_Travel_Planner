# F9 logs, metrics, traces, SLO and alerts

Status: implementation contract, 2026-12-24. The selected stack is OpenTelemetry
for Core (.NET) and PlannerAgent (Python), OTLP collector, Loki logs, Tempo traces,
Prometheus metrics and Grafana dashboard/alerts. Self-hosted configuration lives
under `ops/observability`; Grafana Cloud can receive the same OTLP signals using
environment-configured endpoints/credentials. Examples below remain synthetic,
not proof of production coverage or a fired alert.

The Grafana read-only surfaces are the selected viewer implementation. The
application read routes in section 1 remain proposed adapters, not newly shipped
routes; source instrumentation and dashboard provisioning do not create report
APIs or grant application users access to operators' Grafana data. Until real
viewer access and walkthrough evidence are recorded, deployment acceptance is
pending. No password or OTLP authorization header belongs in this document.

Related: [shared rules](./README.md), [problem reports](./problem-reports.md),
[F4 limits](../../Specs/feature-4-agent-through-seven-tools.md),
[F6 validator](../../Specs/feature-6-backend-validator.md),
[PA5](../../../PA5.md), [ACCESS](../../../ACCESS.md).

## 1. Correlation and read-only surfaces

`runId` is the single exact-match lookup key for an agent run. The backend assigns
it when accepting the run and persists its `planningSessionId`, originating
group/context, and trace mapping. Never accept an arbitrary client-supplied run
ID as trusted telemetry context. Propagate this context through Core, durable
dispatch, broker/worker boundaries, tool execution, provider adapters, draft
persistence, reports and F6 Save. Delivery retries preserve run identity and
record separate attempts; new runs have new IDs.

Use W3C trace/span context for distributed propagation where supported, with
persisted span links when human confirmation or a later Save starts another
trace. A run trace view must aggregate all linked traces so one lookup includes
the final backend validator even when it executes long after agent completion.
Manual planning uses `planningSessionId`, with `runId: null`; no fabricated model
or tool execution is added. A report points at its originating run/session.

Proposed application read API (a hosted UI may additionally expose equivalent
read-only searches and trace links; no specific telemetry vendor is required):

| GET route | Access | Result |
| --- | --- | --- |
| `/agent/runs/{runId}/events` | Authorized owner or provisioned diagnostics reader | All retained run log events, paginated |
| `/agent/runs/{runId}/trace` | Same | Linked trace identities and actual spans, paginated |
| `/planning-sessions/{id}/events` | Same authorization for session | Manual/session events, paginated |
| `/planning-sessions/{id}/trace` | Same | Session spans and linked agent trace(s), paginated |
| `/ops/observability/dashboard` | Provisioned operations read privilege | Versioned panel data, freshness and coverage |
| `/ops/observability/slo` | Same | SLO definition and latest evaluation |
| `/ops/observability/alerts` | Same | Alert evaluations, transitions and delivery history, paginated |

Events/traces accept shared `cursor`/`limit` plus optional `from`/`to` UTC bounds
(`[from,to)`, `from < to`); default is the full retained lifetime of that resource,
not a narrow window that hides later Save. Dashboard/alerts accept `environment`
(`production`, `test`, `exercise`), default `production`; optional UTC bounds
default to the last 24 hours. SLO accepts environment and returns the latest
evaluation; history comes from alerts. Unsupported/unknown filters return `400`.
All routes return `401` without a session, resource-level `404`/`403` under the
shared authorization rules, and `503` for unavailable diagnostics sources.
There are no mutation endpoints for read-only reviewers.

Resource pages carry `{ items, nextCursor, coverage }`; `coverage` includes
`asOf`, `earliestAvailableAt`, `complete`, and allowlisted `missingServices`.
Partial collector/exporter coverage must be visible even if some items exist.
Each linked trace ID can be navigated through the same authenticated surface;
IDs and links never convey authority. Access is rechecked for every page/span.
Logs order by `time ASC, eventId ASC`; traces by `startedAt ASC, spanId ASC`;
alert history by `evaluatedAt DESC, evaluationId ASC`.

## 2. Structured log contract

Every run-scoped application log emitted by the participating services includes
the following structured fields. Do not rely on parsing `run_id=...` from prose.
Infrastructure logs without a known run may have null run context; never assign
unrelated lines to the run to satisfy the walkthrough.

```json
{
  "eventId": "19d9a3c4-a817-4032-9637-120acafc288b",
  "time": "2026-12-24T03:00:02.125Z",
  "level": "information",
  "service": "planner-agent",
  "environment": "production",
  "runId": "786503e6-c016-43c5-8b14-e62804bc2ef6",
  "planningSessionId": "acba19aa-5da8-467c-a981-037f799f286c",
  "traceId": "0123456789abcdef0123456789abcdef",
  "spanId": "0123456789abcdef",
  "eventName": "tool.completed",
  "message": "Planning tool attempt completed.",
  "attributes": {
    "toolName": "get_travel_time", "attempt": 1,
    "durationMs": 125, "structureStatus": "valid", "outcome": "success"
  }
}
```

Levels: `debug`, `information`, `warning`, `error`, `critical`. Service names are
stable bounded identifiers (e.g. `core-api`, `planner-agent`). `eventId` is stable
on collector redelivery; separate executions/retries have distinct IDs. UTC
timestamps are server-derived; monotonic clocks measure local duration. Never
subtract unsynchronized service wall clocks to measure elapsed time.

Minimum lifecycle events: accepted/started/paused/resumed/completed/failed run;
started/completed/failed model and tool attempt; started/completed repair round;
structure rejection; limit reached; final validator started/passed/blocked/failed;
report created; SLO evaluated and alert transition/delivery. Model retries are
separate calls; repair round numbers are run-global and monotonic.

Sensitive payloads are allowlisted and sanitized before persistence/export:
no credentials, authorization headers, cookies, run capabilities, raw prompts or
provider bodies, emails/member names, report descriptions or private user text.
Use traveler aliases instead. Safe error codes replace raw provider exceptions.
No promotion content may enter F4 telemetry/model/tool payloads.

## 3. Trace/span contract

Every actual execution gets its own span; retries never overwrite earlier spans.
Record start before execution, end on success/error/timeout/cancellation. A crash
may leave a running span; recovery marks it interrupted with an unknown end or
known detection time, never invents a successful completion. Each span contains:

| Field | Rule |
| --- | --- |
| `traceId`, `spanId`, `parentSpanId`, `links` | Stable actual identities, optional parent and cross-trace links |
| `runId`, `planningSessionId`, `service`, `environment` | Trusted correlation/context |
| `kind`, `name`, `attempt`, `phase` | `model`, `tool`, `repair`, `validator`, or `workflow`; bounded actual operation |
| `startedAt`, `endedAt`, `durationMs` | UTC boundaries; monotonic duration, null while running/unknown |
| `outcome`, `errorCode` | `running`, `success`, `error`, `timeout`, `blocked`, `cancelled`, `interrupted`; safe optional code |
| `structureStatus` | `valid`, `invalid`, `not-evaluated`, `not-applicable` |
| `attributes` | Versioned allowlist specific to kind, below |

- **Tool:** one span per attempted invocation, including schema rejection,
  timeout and failed execution. Attributes: `toolName`, `toolCallId`, input/output
  schema version and separate `inputStructureStatus`/`outputStructureStatus`.
  Overall status is valid only if both validate; invalid if either fails;
  otherwise not-evaluated. Transport/model failures are not schema successes.
  Capture real execution duration, no model-invented call counts.
- **Model:** provider, exact model ID, call/retry index, nullable input/output
  tokens, usage source, nullable cost amount/currency and pricing version.
  Record all chargeable attempts, including repair calls/errors/timeouts when
  usage is available. Missing usage has an explicit `usageUnknownReason` and
  null cost, not zero. Avoid double counting provider total and component costs.
- **Repair:** one parent span per actual repair round containing feedback
  classification, round number (1–2), real duration/outcome, and child model/tool
  executions. Initial draft generation is not repair round 1. A rejected third
  round is a limit event, not a phantom executed repair.
- **Validator:** distinguish `agent.validate_plan` from
  `backend.final_validator` on F6 Save. The latter is code-run in Core for the
  exact revision, with validation attempt ID, V1–V5 result codes, blocked
  violation count, duration and trusted data/version references. Context guards
  are identified separately from V1–V5. Failed validation is not publication.
  An exact Save replay does not invent a second validator execution. A Save
  rejected before validation has a guard event, not a successful validator span.

Trace pages expose metadata `backendFinalValidatorStatus` as
`not-yet-executed`, `passed`, `blocked` or `error`, with the actual attempt spans.
Do not claim the walkthrough's final-validation requirement complete until a
real Save attempt reaches that validator. Spans are not proof of passing rules.

## 4. Dashboard measurement contract

All panels display selected environment, UTC window, units, last ingestion time
and coverage. Production is the default; test/exercise events cannot inflate its
success/spend. IDs are for searchable logs/traces/exemplars, never high-cardinality
metric labels. Bounded labels include service, phase, outcome, tool, model,
rule code and environment; no account/group/run IDs or descriptions as labels.

| Panel / logical metric | Definition and aggregation |
| --- | --- |
| Plans per hour / `plans_returned_total` | Count distinct runs returning a usable schema/validator-valid agent draft for the first time, bucketed by server return time into UTC hours. Also show started, failed, limited, and awaiting-confirmation runs so failures cannot disappear. Not Save requests or duplicate deliveries. |
| Plan time p50/p90 / `plan_active_duration_seconds` | Production usable runs returned in window; accumulated active backend/model/tool elapsed time across phases. Exclude human wait; include provider retries/backoff. Sum non-overlapping active intervals, not nested span durations. Display sample count and failed/limited durations separately. |
| End-to-end time / `request_to_first_save_seconds` | Separate F7 wall-clock panel from server request-open to first committed Save, including human wait, edits and failed Saves. Null without Save; replays/resume never reset it. Not the active-time SLO. |
| Correct tool structure / `tool_attempts_total` | Numerator: attempts whose required input AND output validated. Denominator: all attempted tool calls in window, including invalid, error, timeout and not-evaluated output. Display numerator/denominator, percentage and unknown count; zero attempts means no data, not 100%. |
| Repair rounds / `repair_rounds_total` | Actual started repair rounds per run and total in window; initial generation excluded; child calls do not create extra rounds. Show completed/failed breakdown. |
| Blocked validation / `validation_attempts_total`, `validator_violations_total` | Distinct actual blocked attempts and separate V1–V5 violations by code/phase. Two blocked attempts with three violations = two attempts, three violations. Exact response replays do not increment either. |
| 12-call / 90-second stops / `run_limit_stops_total` | Distinct terminal limited runs by primary cause `tool-call-limit` or `active-time-limit`; record actual reached guards, never infer from exactly 12 successful calls. If both trigger, one terminal run with secondary reasons in logs, not two runs. Two-repair budget is an additional visible cause. |
| Model errors / timeouts / `model_calls_total` | Actual call attempts by outcome; timeout is its own disjoint outcome, not double-counted as generic error. Retries are separate attempts; one parent run can fail after several calls. |
| Model spend / `model_spend_amount` | Sum deduplicated known per-call cost by currency and selected period; include failed/repair attempts. Show actual usage tokens, pricing basis, unknown-usage count, configured cap amount/currency/period/timezone, remaining known balance and % cap. No cap or unknown cost = incomplete/unavailable, never 'within budget' by default. |

Exact retained durations use nearest-rank percentiles: sort N values and select
rank `ceil(p*N)` (1-based). No values => null. Histogram backends may use labeled
approximation with documented buckets/error; never average hourly percentiles.
Spend cannot sum different currencies without an explicit timestamped conversion
source. Cap changes are versioned; tokens/costs come from provider usage or
versioned pricing, not model assertions. Do not fabricate a numeric spending cap
in documentation; provision one before claiming the spend panel is complete.

Deduplicate by logical run/call/validation/event identities, not scrape time or
broker delivery. Dashboard response envelope:

```json
{
  "schemaVersion": 1,
  "environment": "production",
  "from": "2026-12-24T02:00:00Z",
  "to": "2026-12-24T03:00:00Z",
  "asOf": "2026-12-24T03:00:05Z",
  "coverage": { "complete": false, "missingServices": ["planner-agent"] },
  "panels": [
    { "key": "tool_structure_share", "unit": "percent", "numerator": 18,
      "denominator": 20, "value": 90, "state": "partial" }
  ]
}
```

Every panel in the table is required in the real response; this abbreviated
example illustrates the envelope, not permission to omit panels. Each panel has
stable `key`, `unit`, `state` (`available`, `partial`, `no-data`, `unavailable`),
and typed value/series; ratios include raw counts, quantiles sample count,
spend its cap/period/unknown count. Unavailable values are null, not zero.

## 5. SLO and alert semantics

Canonical objective: **at least 90% of terminal production agent runs return a
usable schema/validator-valid draft within 60 seconds of accumulated active
execution**, evaluated each minute over the previous rolling hour, at least
10 terminal runs. SLO ID: `planning-usable-within-60s-v1`; see [PA5](../../../PA5.md).

- Select unique runs with server terminal time in `[evaluatedAt-1h,evaluatedAt)`.
  Success requires the usable draft AND `activeDurationMs <= 60000` and no
  terminal model error/timeout/limit failure. Partial best-effort warning drafts
  from limited runs are not good outcomes. Failed/timed-out/limited runs remain
  in denominator. Later manual edits/Save cannot rewrite their past outcome.
- Awaiting human confirmation is not terminal and is excluded; show its count,
  age and telemetry gaps separately. This SLO does not promise a wall-clock
  response while humans wait. Do not invent a 24-hour expiry policy here.
  Workers that crash must get an observable interrupted/failed terminal state
  through recovery; incomplete telemetry prevents a healthy evaluation.
- `total >= 10` and ratio >= 0.90 => healthy. Ratio < 0.90 => firing immediately
  on that evaluation (no additional undocumented hold period). Fewer samples or
  incomplete necessary telemetry => insufficient-data. Never fake healthy or
  auto-resolve an incident merely because data disappeared.
- Persist unique `(sloId, environment, evaluatedAt)` evaluations with counts,
  ratio, boundaries, threshold, rule version and correlated evaluation event.
  Alert history includes evaluation ID, transition, observed ratio, affected
  run lookup/window, notification attempts, delivered timestamp or safe failure.
- Enqueue on healthy/unknown-to-firing transition, retry the same delivery ID
  with backoff on failure; do not spam each minute of continuing firing. Resolve
  only after a complete >=10-sample healthy evaluation; record recovery window
  and matching event. Serialize evaluations/transitions; duplicate delivery is
  deduplicated by transition/delivery ID. A silent period is not recovery.
- The SLO GET returns `{ definition, latestEvaluation, activeAlert }`;
  `latestEvaluation` is null before the first evaluation. Definition includes
  ID/version, objective, window, interval, minimum samples and active-time basis.
  Alerts GET returns `{ items, nextCursor }`; each item includes those evaluation
  counts/window/state and nullable transition/delivery details. Historical
  definitions remain tied to their original evaluation version.

At least one real firing must be inspectable with UTC timestamps that match
logs (notification OR persistent alert history). A separately authorized,
controlled exercise may demonstrate the same deployed rule on `exercise`
telemetry; label it in all evidence and do not claim a production incident.
Fake-model/unit tests are test evidence only. This revision does not trigger
a notification, spend money, inject a production fault or run an alert exercise.

## 6. Durability, retention and acceptance evidence

Persist committed business-event intent locally; export at least once with
stable IDs. Record export failure, retry and collector lag, and indicate partial
traces rather than silently dropping failed spans. Never hold a DB transaction
open while waiting for model, collector or notification. Implementation may
reuse existing durable infrastructure; no new vendor is mandated.

Target at least 30 days of logs/traces/evaluations/history and preserve the
walkthrough evidence before expiry; provisioning/retention remains a deployment
decision, not authority to delete existing data. Display actual earliest
available timestamps and known gaps. Diagnostic exports follow the same
authorization/redaction rules as interactive reads.

Test plan: fixed-clock 9/10 healthy, 8/10 firing, <10 insufficient-data and
recovery; inclusive 60-second boundary; retries/worker restart/cross-trace Save;
actual model/tool/repair counts and durations; invalid/not-evaluated schema;
blocked validation count vs violations; unknown costs and cap reset; duplicate
delivery and collector outage; no-data percentiles; read-only authorization;
private report links; tokens and names absent from logs/trace exports.

Running-build walkthrough records run ID/time, exact log filter, trace links,
each actual step, final backend validator, dashboard period/environment,
SLO definition/evaluation and matching fired alert. Save access details in
ACCESS.md and evidence references in PA5.md. Until those are provided, acceptance
remains pending regardless of passing unit tests or these documents.
