# F9 - Problem reports and observability

Status: draft for continued review · Owner: Nhan · Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let authorized members report stop problems and let owners/operators trace real planning events, spans, metrics and alerts without exposing private drafts or secrets.

## Out of scope

Automatic catalog correction/moderation/refunds/replanning, public reviews, automatic diagnostic privileges, choosing/installing a telemetry vendor, or fabricated experiment/incident/live-alert evidence.

## Flow

Happy path:

1. The user opens a request and the backend records a planning session and server request_opened time.
2. Agent/manual work records correlated real events and spans.
3. An authorized user selects a stop, problem category and optional description.
4. The backend captures the accessible revision/stop snapshot and persists the report and correlated event.
5. Users read authorized report lists; owners/operators open authorized diagnostics.
6. Operations inspect dashboards/SLO/alert history and collect system-event evidence for later assessment.

## Contract

- [POST /schedules/{scheduleId}/problem-reports](../contract/endpoints/f9-create-problem-report.md)
- [GET /problem-reports/{reportId}](../contract/endpoints/f9-get-problem-report.md)
- [GET /schedules/{scheduleId}/problem-reports](../contract/endpoints/f9-list-problem-reports.md)
- [GET /planning-sessions/{id}/events](../contract/endpoints/f9-session-events.md)
- [GET /agent/runs/{runId}/events](../contract/endpoints/f9-run-events.md)
- [POST /planning-sessions](../contract/endpoints/f9-open-planning-session.md)

Each operation has one Request / Responses / Errors / Lists / Retries / Versions document. Shared or externally owned operations are referenced rather than redefined here. [Shared schemas and business rules](../contract/shared-schemas.md) apply.

## Data

Reports are immutable stop/revision snapshots with server-owned reporter/scope,
unique submission keys and durable correlated events. Private reports do not
become shared after Save. Store server session ownership/context, open/first-Save
timestamps and ID mappings; unique event IDs deduplicate redelivery. Reports are
observations, not verified venue corrections. Collector failure remains visible
and recoverable rather than discarding committed events or rolling back valid
Save solely for an external collector. Proposed telemetry/alert retention is at
least 30 days with evidence export before expiry; this does not authorize deletion.
Use [observability rules](../contract/observability-rules.md) for complete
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

Exact bodies/headers/status/type or CLI exit semantics belong to the linked operation contracts. Do not invent a conflicting error policy here.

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

## Constraints

Follow current stack/layers/checks; vendor/exporter/dashboard/deployment dependencies need later approval. Access checks precede private reads; no frontend-only hiding or diagnostic bearer links. Use controlled clocks/stores/providers in tests, not live notifications/models. A live alert exercise is separate future evidence.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F2/F3/F5 | Session/current resource access, fixed private/shared report scope, no diagnostic authority through group membership. |
| F4/F6 | Actual model/tool/repair/final-validator execution and honest counters; owner/operator raw diagnostics only. |
| F7 | Request-open-to-first-Save wall time including wait/failure, persisted edit counts and resume identity. |
| Operations | Read-only provisioned access, collector/outbox/retention and actual alert delivery need deployment work; see shared observability rules. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Reports do not change data; private/shared scopes, owner/operator diagnostics, 90% ended-run success within 60 active seconds over a rolling hour with at least 10 samples. |
| Review proposals | F4 24-hour abandonment, exact sample/alert recovery/retention policy and diagnosticsUrl/event schemas. |
| Open deployment | Vendor/dependencies, operations provisioning, notification channel and authorized live exercise. |
| Integration | F4/F7 session linkage, payload catalog, span/cost schemas and normalized persisted edit counts need final review. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
