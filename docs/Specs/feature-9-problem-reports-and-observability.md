# F9 - Problem reports and observability

Status: draft for continued review · Owner: Nhan · Feature of: AI Travel Planner

Revision 2026-12-24: specifies the PA5 logs, metrics and traces walkthrough and
the associated stop-report contract. This is a documentation baseline for
implementation/review, not a claim of deployed telemetry or executed acceptance
tests. Deployment access and alert evidence remain explicitly outstanding.

## Goal

Let authorized members report stop problems and let owners/operators trace real planning events, spans, metrics and alerts without exposing private drafts or secrets.

## Out of scope

Automatic catalog correction/moderation/refunds/replanning, public reviews,
automatic diagnostic privileges, installing a telemetry vendor in this revision,
or fabricated experiment/incident/live-alert evidence. Hosted free tier,
self-hosted tooling, and first-party diagnostic pages are all acceptable.

## Flow

Happy path:

1. The user opens a request and the backend records a planning session and server request_opened time.
2. Agent/manual work records correlated real events and spans.
3. An authorized user selects a stop, problem category and optional description.
4. The backend captures the accessible revision/stop snapshot and persists the report and correlated event.
5. Users read authorized report lists; owners/operators open authorized diagnostics.
6. Operations inspect dashboards/SLO/alert history and collect system-event evidence for later assessment.

## Contract

See [F9 contract](../contract/feature-9/README.md),
[stop problem reports](../contract/feature-9/problem-reports.md), and
[logs, traces, metrics and SLO](../contract/feature-9/observability.md).
These define proposed application read endpoints and vendor-neutral telemetry
semantics. They do not replace existing F4 run creation, F5 persistence, F6 Save,
or F7 manual session creation routes. No telemetry-only planning-session creation
endpoint is introduced.

### PA5 walkthrough requirements

1. Start a real group plan on the running build and note its server-issued
   `runId` and UTC start time. A single exact `runId` filter retrieves all its
   available structured log lines across Core, PlannerAgent, tool execution,
   asynchronous dispatch and subsequent F6 Save. Missing coverage is visible.
2. Open its trace: every actual tool attempt has its own named, timed step and
   argument/result structure verdict; each model call, repair round, and final
   backend validator execution is independently visible. Model spans show
   provider/model and actual tokens or attributable cost. Retries remain distinct.
3. Open the production dashboard with plans/hour, p50/p90 plan active time,
   structured-tool-call share, repairs, blocked validator violations, 12-call and
   90-second stops, model errors/timeouts, and model spend versus configured cap.
4. Read the SLO in [PA5.md](../../PA5.md) and open its actual alert rule/history.
   At least one fired alert must have a timestamp/window that can be matched to
   correlated logs. Configuring a rule or running a fake alert test is not proof
   of a real firing.
5. Follow [ACCESS.md](../../ACCESS.md) for provisioned read-only access to logs,
   traces, dashboard, report list, and alert history. No write/admin credentials
   or production secrets are committed there.

For full 18–20-point evidence, every listed surface and correlation must be
demonstrable; this document alone does not establish a score.

## Data

Reports are immutable stop/revision snapshots with server-owned reporter/scope,
unique submission keys and durable correlated events. Private reports do not
become shared after Save. Store server session ownership/context, open/first-Save
timestamps and ID mappings; unique event IDs deduplicate redelivery. Reports are
observations, not verified venue corrections. Collector failure remains visible
and recoverable rather than discarding committed events or rolling back valid
Save solely for an external collector. Proposed telemetry/alert retention is at
least 30 days with evidence export before expiry; this does not authorize deletion.
Use the [observability contract](../contract/feature-9/observability.md) for complete
span/metric/SLO definitions, separate active time from wall time and unknown costs
from measured zero. Sensitive references stay in access storage, not metric labels.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Inaccessible private report/run | Unavailable | No private content/existence leak or implicit leader privilege |
| Bad/stale report input | Correct input/reload | Reject, preserve snapshot and prior reports |
| Duplicate submission | Existing report or conflict | Same normalized submission replays, changed body conflicts |
| No telemetry or unknown usage | Unavailable/insufficient data | Not fake healthy/zero cost |
| Collector failure after commit | Report remains readable | Durable event recovery/deduplication |
| Application store failure before commit | Safe failure | No report/event orphan or fake success |
| SLO missed with enough samples | Firing alert/history | Actual delivery evidence, not just configured rule |

Request/response shapes and error mappings are defined in the linked contracts;
existing F4/F6 authorization and validation semantics remain unchanged.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Report snapshot and correlation

At revision 3 stop 1 is p002 10:30-11:00; reporting it stores that place/time/revision and the correct session/run link. After index 1 becomes p001, the old report still records p002; manual reports link a session without inventing an agent run.

### AC2 - Reports do not grant raw-log access

A private draft report stays absent from member B and a different leader, including after the plan is saved. B may read shared reports but cannot thereby read A private run log/trace; diagnostic access requires the appropriate owner or operations privilege.

### AC3 - Report retry and list integrity

Concurrent identical submission/body requests create one report and one logical report_created event: one 201, the replay 200 with the same reportId. Same key/different category returns 409 without modifying it; lists order by createdAt descending then ID ascending and exclude unauthorized private reports from totals.

### AC4 - Actual trace steps and privacy

A run with one model call, two tool attempts and one repair exposes those steps/durations/outcomes and a final validator when Save occurs. A model claim of seven calls does not create five fake log entries; prompt/log/trace exports contain no secrets, member names/emails or session tokens.

### AC5 - Metrics are falsifiable

18 schema-valid attempts out of 20 mean 90%; two blocked Save attempts containing three violations remain two attempts and three violations. A manual session without model calls has no invented model charges; unknown usage is unavailable, not guessed zero. Save/event replay never increases plans/hour.

### AC6 - SLO success, failure and no-data differ

With 10 ended runs, nine successful within 60 active seconds give 90% and do not fire; eight give 80% and must fire with history/notification. Human wait is not active time. Nine ended runs alone mean insufficient-data, not 100% healthy or fictional recovery.

### AC7 - Timing is server-derived and never reset

Opening at 10:00, failed Save at 10:02 and first commit at 10:05 gives elapsed 300 seconds even if the client supplies 1 second. Creation replay retains sessionId/openedAt, resume never resets start and no-Save sessions have no fabricated completion.

### AC8 - Collector failure does not lose committed reports

A committed report remains readable during collector outage and its event can recover without loss/double counting. Application-store failure before commit leaves no orphan report/event or fake success. Fake alert tests are not live alert evidence.

### AC9 - One-ID running-build walkthrough

Given a newly started group run and its noted UTC time, a provisioned read-only
reviewer filters by that exact `runId` and retrieves its cross-service logs and
trace, including model/tool retries, actual repairs, and the final F6 validator
after Save is attempted. Its stop report links to the same run diagnostics for
authorized viewers. Pending validator steps are labeled not-yet-executed, not
invented. Manual plans link their planning session without a fake run ID.

### AC10 - Complete dashboard and real alert evidence

Given the deployed production dashboard, every panel in the observability
contract is available with environment, UTC range, unit and freshness. SLO rule,
denominator, objective and window agree with PA5.md. At least one real firing
history/notification links to its evaluation window and matching logs. An
authorized controlled exercise is labeled separately and never counted as
production performance. Missing access, cap, costs, data or evidence is shown
as unavailable and remains an acceptance gap.

## Constraints

Follow current stack/layers/checks; vendor/exporter/dashboard/deployment dependencies need later approval. Access checks precede private reads; no frontend-only hiding or diagnostic bearer links. Use controlled clocks/stores/providers in tests, not live notifications/models. A live alert exercise is separate future evidence.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F2/F3/F5 | Session/current resource access, fixed private/shared report scope, no diagnostic authority through group membership. |
| F4/F6 | Actual model/tool/repair/final-validator execution and honest counters; owner/operator raw diagnostics only. |
| F7 | Request-open-to-first-Save wall time including wait/failure, persisted edit counts and resume identity. |
| Operations | Provision read-only ACCESS.md surfaces, durable delivery, dashboard, configured spend cap, SLO rule and genuine alert evidence under the observability contract. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Reports do not change data; private/shared scopes, owner/operator diagnostics, 90% ended-run success within 60 active seconds over a rolling hour with at least 10 samples. |
| Contract baseline | See F9 contracts for JSON shapes, sample/window/quantile/recovery definitions, retry identity and diagnostic links. These remain documentation until implemented and tested. |
| Selected stack (2026-12-24) | OpenTelemetry (.NET/Python), OTLP collector, Loki, Tempo, Prometheus and Grafana. Self-hosted first, Grafana Cloud-compatible environment configuration; no secrets in source. |
| Open deployment | Production endpoints/credentials, operations Viewer provisioning, notification channel and authorized live exercise. |
| Integration | Instrument F4/F6/F7 lifecycle and propagate trusted run/session/trace IDs through workers and Save; do not change validator rules or planning limits. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
