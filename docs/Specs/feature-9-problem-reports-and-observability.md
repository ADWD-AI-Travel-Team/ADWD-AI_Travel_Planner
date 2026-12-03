# Problem reports, run logs, and observability

Status: proposed for team review after design approval · Owner: team · Feature: F9, AI Travel Planner

## Goal

Let members report a problem at a schedule stop and let the development team
follow the relevant planning session through real logs, traces and metrics.
Provide measurable service quality, actionable alerts and honest event evidence
for the later agent/manual comparison, without exposing private drafts or secrets.

## Scope

### In

- Reports for closed places, wrong prices, excessive travel and unsuitable stops.
- A paginated report list linked to the schedule/stop snapshot and authorized
  run/session diagnostics, including manual schedules without agent runs.
- Structured logs; per-model/tool/repair/final-validator trace steps; a dashboard
  covering the PA5 operational metrics and model spending versus its own cap.
- One precisely defined active-time SLO, alert evaluation/history and a real,
  explicitly labeled controlled alert exercise before claiming PA5 evidence.
- Authenticated planning-session correlation and system-event timing across
  agent/manual modes, including edits, failed Save attempts and successful Save.

### Out

- Automatic dataset corrections, report moderation/status workflows, automatic
  refunds, replanning or public reviews. Reports are observations, not verified facts.
- New model orchestration, validator rules, budget editing or draft sharing.
- Choosing/installing a telemetry vendor, new infrastructure or dependencies now.
- Running the ten-request experiment, inventing incidents or claiming alerts fired.

## Flow

1. A member opens a planning request; the application establishes a server-timed
   planning session before generation or manual selection begins.
2. Backend operations attach correlation IDs to real events. Model calls, tools,
   repairs, private edits and final Save checks remain distinguishable.
3. At an accessible schedule stop, the member chooses Report problem, selects a
   category and optionally describes it. The backend resolves the stop snapshot
   and derives schedule/run links rather than trusting caller-selected run IDs.
4. A successful report appears in its authorized report list and as a linked
   event in the relevant run/session history; it does not modify source data.
5. The run owner or authorized operator opens diagnostics using a correlation ID.
   Group members can see reports on shared schedules without gaining raw logs.
6. Operators inspect the dashboard/SLO and alert history. Experiment reports later
   cite real event lines and measured durations, including failures and slow cases.

## Contract

### Provenance and approved choices

Brief section 4.8 requires stop reports and run histories. Final F9/R5 and PA5
criteria 2/3 require linked reports, searchable structured logs, nested traces,
metrics, model cost, one SLO and evidence of an alert actually firing. PA5
criterion 4 requires system-event timing for ten paired agent/manual requests.

The user approved report access following draft/shared visibility, recording
without automatic catalog correction, owner/operations-only raw diagnostics,
and the active-time SLO below. Routes, categories, fields, limits, permission
names and storage mechanisms are proposed team design, not lecturer mandates.

### Permissions and common transport rules

- Use F2's authenticated cookie session and CSRF/allowed-Origin checks on every
  mutation. Anonymous API requests return 401, not HTML redirects.
- A never-saved draft permits reports only by its owner. Shared group schedules
  permit reports by current members; individual saved schedules remain personal.
- Report visibility is fixed as private-owner or shared-group when submitted.
  A private report does not automatically become group-visible after Save.
  Recheck current resource access on every list/read/retry; knowing an ID is not
  permission. Group creators do not get extra private access.
- Raw run/session logs and traces are available only to the run/session owner
  and explicitly provisioned operators with server-checked operations.read.
  The owner must also retain any bound group membership required by F4; otherwise
  return 403 without content. The operator's separately granted diagnostic access
  is not ordinary group membership.
  Ordinary group/admin/creator status does not imply this permission. Provisioning
  is deployment work, not a user-supplied field or a new public privilege API.
- Operators may read the report context needed for diagnosis; their read access
  does not permit changing schedules, caps, datasets or report content.
- JSON uses case-sensitive camelCase. Malformed JSON/types, unknown/duplicate
  properties and unsupported query keys return 400. JSON mutation bodies require
  application/json (415 otherwise). Maximum request body is 16 KiB (413).
- Return application/json on success and application/problem+json on error.
  Private/report/diagnostic responses use Cache-Control: no-store.

### Stop reports

`POST /schedules/{scheduleId}/problem-reports` request:

```json
{
  "revision": 3,
  "dayIndex": 0,
  "stopIndex": 1,
  "category": "closed",
  "description": "The entrance was closed when we arrived.",
  "clientSubmissionId": "b6ea7561-972c-4ad1-b683-c583365ccf94"
}
```

- revision is a positive integer identifying the current accessible draft
  revision or group-visible saved revision, not an F8 unsaved working copy.
  Stale revision returns 409; reload before selecting the intended stop.
- dayIndex/stopIndex are zero-based nonnegative integers within that revision.
  The backend captures date, placeId and stop times from storage; unknown indexes
  return 400. No caller-supplied placeId, runId, reporterId or groupId is accepted.
- category is exactly closed, wrong-price, too-far or unsuitable. Unsupported
  category returns 422. description is null or a string; trim it, normalize empty
  to null and allow at most 1000 Unicode scalar values without control characters
  except line breaks. Invalid length/content returns 422. Escape on display.
- clientSubmissionId is a UUID, scoped to the reporter and schedule. Atomically
  persist the report and its correlated report_created event once. Return 201
  and Location: /problem-reports/{reportId}; same key/body returns 200 with the
  same report, different body returns 409. Reauthorize before returning retries.
- Enforce at most 10 new reports per account in a rolling hour; exact retries do
  not consume another slot. Over limit returns 429 without a new report/event.
- Report is immutable in this version. No attachment upload, status transition
  or automatic catalog edit is included. Do not send description to a model.

Report response has required reportId, scheduleId, revision, dayIndex, stopIndex,
category, description (nullable), createdAt (UTC), and a stopSnapshot object
(date, placeId, startTime, endTime; times may be null for incomplete private work).
Include a diagnostics link only when the current caller may open it. Do not expose
reporter emails, raw prompts, hidden run IDs or draft content to group members.

`GET /problem-reports/{reportId}` returns 200 only within the visibility policy.
Unknown/inaccessible resources return nondisclosing 404. A retained historical
report uses its captured snapshot, not whatever later occupies the same index.

`GET /schedules/{scheduleId}/problem-reports` lists only reports visible to the
caller, using page (1–100000, default 1) and pageSize (1–50, default 10).
Accept ASCII-digit integers with checked conversion; reject repeats, empty,
wrong-case, signed, fractional, unknown and out-of-range queries with 400.
Filter authorization first, count, sort createdAt descending then reportId ordinal
ascending, and paginate. Return items/page/pageSize/totalItems/totalPages; empty
or beyond-last pages return 200/empty items with accurate totals. No pinned
snapshot across requests is promised. Detail routes accept no query parameters.

### Correlation and diagnostic reads

- planningSessionId is the top-level correlation ID for either mode. Agent work
  additionally has runId; manual work has runId null. Bind scheduleId when known.
  A server-held mapping connects session/run/schedule/report and authorizes reads.
- Every relevant event contains planningSessionId and, where available, runId,
  scheduleId, reportId, traceId and spanId. No account/group identifier is used
  as a public correlation or metric label. Owner references stay in access storage.
- Search by one runId finds its full execution and later related Save/report
  events; search by planningSessionId includes the whole session. A report event
  references its stored report but does not duplicate the free-text description.
- Proposed owner/operator routes are GET /planning-sessions/{id}/events and
  GET /agent/runs/{runId}/events. Events have sequence, eventId, occurredAt,
  level, service, eventName, correlation fields and sanitized structured payload.
  Sequence is increasing within the session and resolves equal timestamps.
- Query afterSequence defaults to 0 (nonnegative checked integer); pageSize
  defaults to 50 (1–100). Return items, nextAfterSequence (last returned sequence,
  or unchanged when empty) and hasMore. Reject unknown/repeated/empty/invalid
  parameters with 400. Return ascending sequence, without fabricated missing calls.
- Trace links use the deployed read-only trace view or vendor adapter and enforce
  equivalent access. A trace URL is not an authorization token. Shared reports
  must not grant access to owner-only candidate/draft histories via the link.

### Structured logs and traces

- Logs include level, UTC time, service, eventName and correlation ID. Record
  real lifecycle transitions, tool/model start/end, schema rejection, repair,
  execution-limit stops, final validation outcomes, report creation and failures.
- Each executed model call, attempted tool invocation, repair round and final
  backend validator has an identifiable span/step with start/end, duration and
  outcome. Tool steps include tool name and schema-valid/invalid result; invalid
  arguments record field/code diagnostics, never unvalidated raw secret-bearing text.
- Validated tool arguments/results follow F4's permitted travel-data schema and
  run-scoped member aliases. Prompt/log fields contain no names/emails, direct
  account/group IDs, cookies, tokens, connection strings or provider credentials.
  Avoid generic request/response-body logging and unrestricted raw model output.
- Paused confirmation time is separate from active execution. A trace can span
  phases via linked spans; do not require one long-running HTTP request while a
  human is deciding. Preserve links through later Save/report trace roots.
- Model spans include provider/model, input/output token counts when supplied,
  retry/error outcome and measured or explicitly estimated cost with currency,
  pricing-version/source. Unknown tokens/cost are null with an availability reason,
  never invented zero. Include chargeable retries/failures where usage is known.
- Telemetry must not expose secrets even on invalid input, exceptions or export.
  Sanitize before persistence/export; logging text cannot become executable markup
  or an instruction for the model. No run is considered successful just because
  a span exists.

### Dashboard and metric definitions

Provide a read-only operations dashboard and document access in ACCESS.md without
committing access secrets. Define production/test/exercise environments visibly;
do not blend fixture results into production claims. Required panels:

| Panel | Definition |
| --- | --- |
| Plans/hour | First successful Saves per hour, by creation mode; identical retries do not add plans. Also show agent runs started/completed/failed separately. |
| Agent plan latency p50/p90 | Active execution seconds across completed agent runs, with success/failure sample counts and excluded user-wait time stated; show request-open-to-Save wall time separately. |
| Tool structure rate | Schema-valid attempted tool invocations divided by all attempted invocations; show counts, not an invented 100% when none occur. |
| Repair rounds | Distribution/counts of actual F4 repair rounds, including limit termination. |
| Blocked violations | Save/validation attempts blocked by V1–V5, broken down by rule; distinguish failed attempts from number of violations. |
| Execution stops | Counts by TOOL_CALL_LIMIT, TIME_LIMIT and REPAIR_LIMIT. |
| Model errors/timeouts | Counts/rates and known retry outcomes, labeled by bounded provider/model values. |
| Model spending | Known usage cost and unknown-cost counts, compared with the configured operational model-spend cap over the same period/currency; never compare to trip budgets. |

Do not use per-user/run/report IDs as metric labels. Keep these identifiers in
logs/traces. Show no-data/unknown explicitly. Financial cap configuration is
backend-controlled and does not imply that this feature implements a new billing
system or model-spend enforcement mechanism.

### SLO and alert

Proposed SLO: at least 90% of ended agent runs produce a usable, schema-valid
and validator-passing draft within **60 active seconds**, excluding human wait.
It measures agent service completion, not Save success or user review time.

- Evaluate every minute over the rolling previous hour, by endedAt. Denominator:
  all ended production agent runs (successful, failed, limit-reached or abandoned).
  Numerator: ended runs with a validator-passing draft and active time <=60s.
  Limit-warning/failed results are not successful SLO results, even if later
  manually corrected. No ended run is dropped merely for exceeding the target.
- Runs awaiting human confirmation are pending, not a completed success. Mark
  abandoned after 24 hours without continuation, using backend time, as a proposed
  lifecycle integration with F4; this must not restart or reset its run limits.
- With fewer than 10 ended runs, state is insufficient-data; do not display
  healthy/100% or claim a validated alert merely because nothing ran.
- Fire when a qualifying evaluation falls below 90%; resolve when a qualifying
  evaluation returns to >=90%. If data later becomes insufficient, show unknown
  and retain firing/history information rather than inventing recovery.
- Persist evaluation window, good/total counts, ratio, state transitions and
  notification/delivery result. An operator-visible notification/history entry
  is required, not only a configuration file or unit test.
- Before claiming PA5 evidence, execute an authorized controlled exercise that
  actually triggers this alert path and capture real history/log timestamps.
  Label exercise traffic and the evaluated exercise environment separately;
  never fabricate a production outage or silently lower thresholds to claim success.
  Exercise mechanism/deployment approval is later work, not a public debug API.

### Planning-session timing for agent/manual comparison

Proposed POST /planning-sessions accepts mode (agent/manual), requestKey (a known
comparison request ID, or null for ordinary use) and clientSubmissionId (UUID).
Authenticate/CSRF-check; derive owner; record request_opened with server time and
return 201 with planningSessionId/openedAt. Same owner/clientSubmissionId/body retry returns 200;
changed body under the same submission ID returns 409. Unknown requestKey returns
422. It identifies an existing prepared request, not permission to read others.

The UI calls this when opening the request, before drafting/generation. Backend
receipt is the documented timing boundary; it is not a claim of observing the
exact browser render instant. Refresh/resume uses the existing session ID, while
an explicit new experiment attempt gets a new submission ID and session.

F4 run creation and F7 manual creation need a reviewed planningSessionId linkage:
verify session ownership/mode and comparison-context match; bind one initial
run/manual draft per session and reject reassignment. Do not let callers attach
their work to someone else's session. This is an explicit cross-spec integration,
not a claim those existing request schemas already accept the field.

Record server-confirmed draft updates with normalized add/remove/move/time/item
change counts, failed Save attempts and first successful Save. Count logical
changes to persisted content, not keystrokes or identical retries; document this
definition in the later comparison report. Browser-reported edits that never
reach the server are not claimed measured. Save completion uses commit time;
duration = first successful savedAt minus openedAt, including user wait/failures.
An interrupted attempt with no Save remains incomplete, not zero duration.

Produce raw correlated event evidence for both modes. The later ten-request
report records operator/prior familiarity, alternates first mode, reports blocked
violations/edit counts and median(agent/manual), including a slow/high-edit agent
case. No duration or half-time objective is claimed achieved by this spec.

## Data

- Immutable problem report and captured stop/revision snapshot; private/shared
  visibility scope and reporter reference are server-managed access metadata.
- Unique report submission keys and atomic report/event persistence. A reliable
  event outbox or equivalent recovery prevents a committed report disappearing
  from run/session history if telemetry delivery is temporarily unavailable.
- Planning-session ownership, request/mode binding, open/first-save times and
  correlation mappings; unique event IDs deduplicate retries/collector redelivery.
- Structured event/span records, bounded metric aggregates, usage/cost provenance,
  SLO evaluations and notification/history records. Telemetry failure is visible;
  never silently turn missing data into success or block valid Save solely because
  an external collector is down. Keep durable Save/event correlation recoverable.
- Retention proposal: reports remain with their accessible schedule; operational
  logs/traces/events and alert evidence retain at least 30 days. Announce expiration
  and export sanitized assessment evidence before removal; no indefinite storage
  promise or newly authorized deletion is implied.

## Errors

Use RFC 9457 application/problem+json. Project-required type/title/status/detail/
instance are conventions, not all mandated by RFC. HTTP/body statuses agree;
detail is safe/nonempty and not stable prose. Validation adds errors keyed by
field; clients use type/status/keys. No raw exception, private data or secret.

| Condition | Status | Type under urn:travel-planner:problem: |
| --- | --- | --- |
| Malformed body/query, indexes, UUID or unknown/duplicate property | 400 | invalid-request |
| Missing session | 401 | authentication-required |
| Invalid CSRF/Origin | 403 | csrf-validation-failed |
| Owner lost the bound group membership required for diagnostics | 403 | group-access-denied |
| Authenticated caller lacks operations permission on dashboard | 403 | operations-access-denied |
| Unknown/inaccessible schedule, report, run or planning session | 404 | resource-not-found |
| Stale report revision, submission-key conflict or session binding conflict | 409 | report-state-conflict or planning-session-conflict, according to operation |
| Body too large | 413 | request-too-large |
| Wrong body media type | 415 | unsupported-media-type |
| Invalid category/description or unknown comparison request | 422 | validation-failed |
| New-report rate exceeded | 429 | rate-limit-exceeded |
| Application report/session store unavailable | 503 | reporting-store-unavailable |
| Unexpected application failure | 500 | internal-error |

No reports/events is a 200 empty collection, not 404. Collector/trace-view outages
show diagnostics unavailable with retry guidance, not fake data; they do not roll
back an already committed report/Save. Infrastructure rejections before routing
are not promised as application Problem Details.

## Acceptance

### AC1 — Report a real stop and follow its history

POST against an accessible revision; assert 201/Location, exact server-derived
stop snapshot and a report_created event linked to the correct run/session.
Reload detail/list and inspect body/types/media type. A manual report links to
its planning session with no fabricated agent run.

### AC2 — Privacy and access boundaries

Owner can report/read private work; another member/group creator cannot discover
it by IDs, lists or diagnostic links. Shared members can submit/read shared reports
but cannot open another member's raw run log. Private reports stay private after
Save. Test outsider, owner, member and explicitly authorized read-only operator.

### AC3 — Snapshot, retry and pagination

Stale report revision fails; later schedule edits do not change an old snapshot.
Same submission replay creates one report/event; changed body returns 409.
Assert deterministic order, counts, empty/beyond-last pages and invalid queries.

### AC4 — Real nested traces and safe logs (R5)

A controlled fake model/tool run produces actual model/tool/repair spans and a
later final-Save validator span, joined by correlation. Search one ID to find
them. Assert names, duration, structure outcome, token/cost availability and call
order. Inject secret/name-like data into invalid input to prove it is not logged;
neither model claims nor fixture files are represented as live executed calls.

### AC5 — Metric accuracy and cost provenance

With fixed events, assert panel counts, percentile sample policy, schema-rate
denominator, repair/limit errors and blocked-attempt versus violation counts.
Save/event retries do not double-count. Unknown cost is not zero; operational
spend cap is independent of trip budgets. Manual sessions have no model charges.

### AC6 — SLO boundary and alert state

Fake-clock tests cover exactly 60s, >60s, human wait exclusion, failed/limit runs,
24-hour abandonment, rolling-window edges and sample sizes 9/10. Nine good of ten
meets 90%; eight good fires. Assert resolution, insufficient-data behavior,
notification persistence and timestamps. These tests are not evidence of a live
alert firing; the later controlled exercise needs real history and notification.

### AC7 — Paired measurement without resets

Open agent/manual sessions for one known request; bind authorized work, record
edits/failed Saves and first committed Save. Assert server elapsed time includes
wait and failures; refresh/retries preserve start and completion uniqueness.
Wrong owner/mode/context linkage fails; no-Save remains incomplete. Do not label
this instrumentation test the completed ten-request deployment experiment.

### AC8 — Failure recovery and all error types

HTTP tests cover each error type, status/body/content type and relevant field
keys without comparing exact prose. Fake store failures produce safe 500/503.
Collector failure preserves committed reports and later delivers one correlated
event on recovery. Validate 401/CSRF, rate, size and media-type failures without
writes or secret leakage; no production provider or debug endpoint is required.

## Constraints

- Follow existing stack/layers and check commands. Vendor/exporter/dashboard
  dependencies and deployment configuration require later repository approval.
- Enforce access before reading private report/log content; no frontend-only
  hiding, group-leader override or shared diagnostic bearer links.
- Use fakes and controlled clocks for tests; no real model, notification service
  or production secret in tests. A later live alert exercise is separate evidence.
- Before implementation, reconcile F4 abandonment/session correlation, F5/F7
  timing linkage and operations access contracts. Existing specs/tests are not
  changed here, and no report grants permission to rewrite source datasets.
- This is proposed specification work only: no telemetry deployment, alert firing,
  dashboard availability, performance measurement or executable test is claimed.
