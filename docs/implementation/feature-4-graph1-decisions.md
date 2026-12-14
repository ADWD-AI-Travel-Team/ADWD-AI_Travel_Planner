# Feature 4: Graph 1 decisions

These decisions describe the intended Graph 1 delivery, not completed
implementation. The [F4 specification](../Specs/feature-4-agent-through-seven-tools.md)
and [MCP contract](../contract/feature-4/post-mcp-tools.md) define the API and
tool details. The [implementation plan](feature-4-graph1-implementation-plan.md)
records the milestones, dependencies and verification gates.

## Scope and model

- Graph 1 finds and proposes candidates, retrieves their menus, and presents
  the result for human review. The backend then saves the user's selection and
  reports it saved. This delivery does not start Graph 2 or return a schedule.
- Gemini is the temporary provider for research. `gemini-4-hydrogen` is a
  proposed model; availability, quota, and dependency compatibility must be
  verified before implementation. The model name and API key belong in backend
  configuration, never source control.
- Gemini Free experiments use synthetic data only. Do not send real user
  profiles, personal or sensitive information, or secrets to an external
  service. Structured output does not replace server-side validation.

## Graph and state

The proposed sequence is:

```text
load_context -> get_profile -> search_places
    -> score_candidates -> generate_day_framework
    -> validate_and_save_proposal -> get_menu
    -> save_snapshot_and_prepare_response -> END
```

Graph state passes run context, profiles, search results and proposal data
between nodes. It is not automatically persisted and must not be sent wholesale
to the model. Build an explicit prompt allowlist: exclude identities, secrets,
budgets, prices, menus, `priceLevel`, opening hours and information derived
from opening hours. The user also excluded `visitedPlaceIds`,
`startingPlaceId` and place descriptions from Graph 1 prompts; this does not
filter out visited places. These exclusions do not change trusted tool responses
or filters. The approved planning-data fields and outstanding bounds are in the
[candidate contract](../contract/feature-4/graph1-candidates.md). The model
must not read the database directly.

The serialized UTF-8 Graph 1 planning-data projection is limited to 262,144
bytes. An over-limit projection fails with `503 model-input-too-large` before
the model call, without truncation. Provider token and context limits must still
be verified independently.

Call `get_profile` with `{"member":"group"}`. `search_places` persists a pool
of up to 50 IDs. Validate the model proposal against a closed schema and the
current pool before saving: it must contain 8-12 unique candidate IDs, scores
and reasons for all run-scoped aliases, and a valid day framework. The score
list is named `scores` in both the proposal and public response. The closed
proposal and stored JSON share the same structure; the `201` response adds
approved catalog fields and snapshot menu items. The catalog and menu snapshots
are bound to the proposal and used for authorized later reads. They are
historical, not proof of current catalog validity. The `201` server response
has the closed schema in the candidate contract; clients should ignore unknown
response fields for forward compatibility. Candidate and slot ordering follows
the proposal, scores follow stable alias order, dates are chronological, and
menus follow tool order; later reads reproduce the same order. Check
references and field constraints; schema compliance alone cannot prove that a
model's reasons are grounded. Reasons must be 1-300 Unicode code points after
trimming. If a member has no interests, each score for that alias is the
neutral placeholder `5` with a reason explaining the absence of interests;
the backend checks the score, not the reason's full meaning. The user chose
`dayFramework` as the sole
representation of suggested dates and times of day; do not duplicate it with
per-candidate `suggestedTimeOfDay`. See the
[working candidate contract](../contract/feature-4/graph1-candidates.md) for
illustrations and validation decisions still open.

The framework contains every run date exactly once with morning, afternoon and
evening arrays. Slots may be empty, but at least one candidate must be assigned
overall. Referenced IDs must belong to the proposal and appear at most once;
unassigned candidates remain available for user selection.
Because opening data is not provided to the model, a suggested slot may be
outside opening hours and is not a validated schedule.

Call `get_menu` once with `{"place":"candidate-shortlist"}` after saving the
validated proposal. Persist the complete menu snapshot and approved catalog
snapshot and transition the run to ready atomically, only if they match the
proposal and a consistent catalog view. The precise transaction and concurrency
strategy remains open. Never pass menu results back into a model prompt.

## Human confirmation

The backend authenticates and authorizes the run owner and requires a matching
proposal, menu snapshot and catalog snapshot. `selectedPlaceIds` must contain 1-12 distinct
proposal IDs; `pinnedPlaceIds` must be a distinct subset of that selection.
Both arrays are required, and `pinnedPlaceIds` may be empty. Preserve each
submitted array's order without treating it as itinerary order. Omitted
candidates are removed.

For GET, confirmation and replay, check the owner's current membership in the
run's original group; changing active group alone does not revoke access. A
missing session is `401`, missing run or non-owner access by run ID is `404`,
and an owner no longer in that group receives `403` without run data. Replay
keys remain owner-scoped. If the owner remains a member but the current member
set differs from the frozen run snapshot, GET, confirmation and replay return
`409 planning-context-changed` without candidate data or confirmation. A new
run for the changed group requires a new key. Worker publication races still
require an explicit concurrency design.

Save `ConfirmedSelection` and `candidates_confirmed` together. The confirmation
endpoint returns `200` with the stored selection, without generating a draft.
Concurrent valid confirmations permit exactly one success; duplicates return
`409 candidate-confirmation-already-recorded`. How Graph 2 is started and how
its result is returned must be specified during its later integration.

## Run creation and service boundary

ASP.NET owns authentication, run ownership, planning context and persistent
state. The target architecture uses RabbitMQ commands and correlated replies;
PlannerAgent accesses the trusted context and writes results through an
authenticated internal boundary. A run ID or service secret alone is not proof
of user authorization.

`POST /agent/runs` requires a canonical UUID `Idempotency-Key` header, scoped to
the owner and stored as `ClientSubmissionId`. The same key and semantic request
must not create a second run; a different request with the same key returns
`409`. Recheck authorization before replay. If the matching run is still
processing, return `409 run-in-progress` with `runId` so its owner can query
the run. Once processing ends, replay returns `303 See Other` with the run's GET
location, including for ready, confirmed or failed runs; it never reruns the
graph. GET reports a safe failure code for failed runs. Starting a new attempt
after failure requires a new key. Authorization is rechecked on replay and GET.
A key remains bound to its run while the planning session exists; it does not
expire after 24 hours. Session deletion and post-deletion key reuse are
separate decisions.
A `201` candidate response is only valid when the proposal is ready.
For the initial creation request, after durable run/outbox commit, wait up to
20 seconds of wall-clock time. If still collecting, return `202` with `runId`,
`status: "collecting_candidates"` and the GET `Location`; this acknowledges
acceptance, not a ready candidate result. Completion returns `201` and failure
returns the relevant error. Same-key in-progress replay remains `409`. If a
command remains unclaimed for 5 minutes after commit, recovery fails the run
with `candidate-dispatch-timeout`. Claim and timeout must be mutually exclusive
using the database clock; late messages cannot start a failed run. A claim
before the deadline continues under lease and active-execution limits. Outbox
publication retries do not retry models or tools. Queue waiting and the HTTP
deadline do not reset the 90-second active budget.

The user selected PostgreSQL `track_commit_timestamp` to preserve the exact
post-commit dispatch deadline. It must be enabled and verified separately in
each deployment; a database restart is required to change this setting. An
unavailable commit timestamp must fail closed rather than use a pre-commit
approximation. Test containers may enable it in isolation; this decision does
not authorize a shared-database configuration change.
For Graph 1, GET returns candidate data only in ready or confirmed state;
confirmed state includes the saved selection, while failed state includes a
safe failure code. A GET `200` indicates a successful read, not successful
planning. Graph 1 GET uses the selected state-specific closed server schemas,
`warning: null` and an integer `repairCount` from 0 to 2. Persist `failed` and
its safe code on candidate-stage failure for an existing run; surface and log
any failure to persist that state. Store that code in a nullable
`agent_runs.failure_code` column and atomically set a non-null safe code with
`status: "failed"`. The column and migration now exist; the failed-state
invariant and transition are not yet implemented. The migration has only been
applied to disposable test databases.

Use an injected `TimeProvider` for the initial wait so tests can control the
deadline. The test host observes the EF transaction commit and advances fake
time before the caller resumes, checking that the deadline is measured from
durable commit rather than from a later wait. This does not replace tests of
real worker notifications and early completion.

The fingerprint covers the validated dates, daily start/end and exact source
starting-place ID; dates are represented chronologically and times as `HH:mm`.
JSON formatting and property order are not semantic. An active-group change
does not change or retarget an existing run: authorize replay against its
original group; use a new key to create a run for the new active group.
Version 1 hashes a stable UTF-8 JSON array
`["graph1-request-v1", dates, startTime, endTime, startingPlaceId]` with
SHA-256 and stores the version plus canonical value or validated fields.
Compare the values as well as the hash; do not normalize the starting-place
ID. The unique-index loser rolls back and reads the winner in a new transaction,
then authorizes the original group before applying replay rules.
The closed creation request requires 1-7 valid ascending consecutive dates,
a same-day `00:00`-`23:59` window and an exact nonblank starting-place ID.
No new prohibition on past dates is selected.

Snapshot the authenticated session's active group, membership, budgets and
profile data along with the run; reject invalid context rather than trusting
client-supplied identity. The selected command/result envelope and internal
payloads are described below; transaction details and recovery must be
specified and verified before dependent implementation.

Run creation must read membership, profiles and budgets from a consistent
database snapshot and atomically persist the frozen context, run and outgoing
command. Concurrent submissions with the same owner/key must not create two
runs; the losing submission reads the existing run and follows the reviewed
replay rules.

Before committing ready state, Core must recheck the owner and member set in
the same transaction that protects the transition. A changed context must not
become ready or be displayed. Reads, confirmation and replay must likewise
protect their authorization and member-set checks against concurrent changes.
Do not hold database locks while calling a model or awaiting a user.
Catalog and menu snapshots must reflect a consistent catalog state; do not
mark ready if consistency cannot be established. The selected strategy is a
per-place revision incremented atomically by every relevant place or menu
insert, edit or deletion. Read the data and its revision from the same
consistent staging view; protect revision, membership, proposal and fence
checks in the ready transaction. Membership writers must participate in the
same lock/version mechanism used for read, confirmation and ready checks.
Deletion and recreation must not reset or reuse a revision in a way that
hides an intervening change; use a durable revision guard or equivalent.
Do not make an unrelated place change fail a run via a global revision.
Exact storage, locking and isolation must be verified against all relevant
writers, including the importer, with real PostgreSQL race tests.

### Internal worker authorization

Core issues a time-limited, run-scoped internal capability for an authorized
Graph 1 command. Except for the initial claim described below, an internal
operation requires both service authentication and a valid capability for that
run and operation. Result writes also require the current lease and fencing
token. Core resolves the owner and group from trusted storage and rechecks
authorization and context; it never trusts identity supplied by Python or the
model. A capability for one run must not grant access to another.

Capabilities must not appear in prompts, logs or the frontend. Protect
transport with TLS, restrict broker access and manage service credentials as
secrets. A dedicated worker-role credential uses `X-MCP-Secret-Key`; after
claim, send the opaque, run/lease-bound `X-Run-Capability`. Core stores only
its hash. Writes and renewals include `X-Lease-Id` and `X-Fencing-Token`.
Renewal extends the same token's server-side validity without rotating it;
its validity cannot outlive the lease. The
[internal contract](../contract/feature-4/graph1-internal-operations.md)
records the selected wire details; capability does not replace user
authorization.

For initial claim, an authenticated worker role sends the `runId` and command
`id` over TLS without a run capability. Core verifies the matching command is
pending and the run/context is valid, then atomically grants a lease and a
short-lived capability bound to that run and lease. An invalid command or an
already-claimed run must not grant another lease. Return the capability directly
to the worker, never through the broker, frontend, prompt or logs. It becomes
invalid when expired or its lease is revoked; renewal requires a valid lease
and does not reset counters.

The command ID is not a secret or proof of broker delivery. This design trusts
the authenticated worker role and broker access: an authorized worker that
knows a pending command ID may claim it. The current secret is not proof of
worker-role separation; the selected mechanism must be implemented and tested.

The initial lease lasts 30 seconds; the worker sends heartbeats approximately
every 10 seconds, including while awaiting the model. Core uses the database
clock to check and renew the lease. A capability is bound to the run and lease
generation and expires no later than its lease. Renewal requires both a valid
lease and capability; an expired lease cannot be renewed or used to write.
On expiry the worker stops further work and recovery records
`worker-interrupted` when infrastructure is available. The watchdog is not
guaranteed to run exactly at expiration, and a long network interruption can
fail a run even when the worker process is alive. An already-issued model
request may still complete, but stale results must not commit.

Lease renewal does not reset counters or the separate 90-second active run
limit. These initial timing values require validation against the actual
infrastructure; implementation and race tests remain future work.

### Internal operation responsibilities

Keep the seven MCP tools separate from internal run-management operations.
The worker claims and maintains its lease and reads the minimum run context;
Core independently validates the model proposal against the schema, pool and
aliases before persisting it. The worker then invokes `get_menu` once.

Core controls the trusted menu and catalog data associated with the proposal.
During the single `get_menu` call, Core stages the trusted menu and catalog
data from one consistent view against the run, proposal and current lease.
Staging must succeed before the tool call reports success. The worker may
request completion for that proposal but cannot supply authoritative snapshot
values. Core verifies the lease, context and proposal and that relevant catalog
data has not changed, then commits the staged snapshots and ready state
atomically. A relevant change fails the run with
`409 candidate-catalog-changed`, without a second `get_menu` call. Core also
controls failure and counter transitions through authorized internal
operations; counters must remain monotonic.

The approved internal paths and responsibilities are recorded in the
[internal contract](../contract/feature-4/graph1-internal-operations.md).
The selected core payloads, headers and internal error codes are recorded
there; failure allowlist/response, repair-reservation wire, duplicate terminal
outcome, staging storage and exact transaction mechanics remain open.

### Graph 1 messages

The `PlanningRequestedIntegrationEvent` command carries `id`, `creationDate`,
`schemaVersion: 1`, `correlationId` and `runId`. A Graph 1 result notification
carries those identifiers plus `status: "ready"` or `"failed"`; only a failed
notification has a safe `errorCode`. The result status is a message outcome,
not a replacement for the authoritative run state in Core.

`id` identifies a message for deduplication; `correlationId` links the command
and result. A result has its own message ID, which remains stable across
publication retries; its `correlationId` and `runId` match the command. Use
`Graph1ResultIntegrationEvent` for the Graph 1 notification, separate from
Graph 2 completion. IDs are UUIDs, `creationDate` is UTC and `schemaVersion` is
integer `1`. Validate the envelope and version, and do not treat `runId` alone
as authorization. Messages contain no profiles, prices, menus, proposal data,
secrets or capabilities; claim delivers the capability directly to the
authenticated worker.

Durably retain the result/state and a recoverable result notification before
considering processing complete. A lost notification does not make the
database result disappear; an authorized client can read the run. Quarantine
malformed, unsupported-version or unauthenticated messages with safe logs,
without infinite redelivery or arbitrary run mutations. Broker topology and
detailed outbox/quarantine transactions remain open. Enforce broker ACLs; do
not assume a consumer can verify an individual publisher's identity from the
message body. Any additional message-provenance mechanism must be designed
against the actual broker deployment.

## Worker dispatch and crash recovery

Create the run and its outgoing command in one database transaction. Dispatch
the `PlanningRequestedIntegrationEvent` through the existing `OutboxMessages`
table to RabbitMQ. Store the command directly as the outbox payload, with its
resolvable type, and ensure the existing MediatR outbox processor forwards it
to the integration-event publisher. Duplicate deliveries must not start a
second graph for the run. A worker claims a time-limited lease with a fencing
token, and all result writes must verify that the token is still current.

ACK only after the required result or state is durable. If a claimed worker
dies and its lease expires before completion, mark the run `failed` with the
safe code `worker-interrupted` rather than automatically running the graph,
model or tools again. A new attempt requires a new idempotency key. Never reset
the original run's counters. A worker that loses its lease cannot commit stale
results, even if an already-issued external request later completes.

Durable dispatch/acknowledgment details, fencing and recovery transactions
still require design and tests. The selected public mapping is
`503 worker-interrupted`. Catalog and membership concurrency require the
writer-wide verification above. This is a target design, not an implemented
Graph 1 dispatch or permission to apply migrations.

## Limits and verification

The shared run budget remains 12 tool calls, two repair rounds and 90 seconds of
active execution. No automatic tool retry is assumed; any new attempt counts.
Failures must be explicit, not partial or success-shaped results.
Core atomically reserves up to 12 authorized tool-call slots before argument
validation/execution, including malformed attempts. Requests blocked at the
limit are audited but do not increment the reserved count above 12;
unauthorized requests do not change it. Reserve each of the two repair rounds
before its model call, including calls that later fail or crash. Initial model
generation does not consume a repair round. A worker-created `attemptId` UUID
uniquely identifies a repair reservation per run; replaying the reservation
does not increment the counter or authorize another provider call.
Accumulate the 90-second budget across active Core/worker processing, tool
calls, provider wait and repairs; exclude queue wait, user-confirmation wait
and client GET/replay wait. Core owns the durable ledger, serializes updates
and unions overlapping segments. Use database time for shared decisions and
a process-monotonic clock for local timeout; provider timeout cannot exceed
the remaining active budget. A watchdog blocks late ready commits and a worker
crash mid-segment fails the run. Database wall-clock anomalies must fail safely;
exact transaction and anomaly-handling details remain open.
Invalid candidate proposals receive sanitized repair feedback, without echoing
raw output or excluded data. If available repairs are exhausted, Graph 1
returns `502 candidate-repair-limit`. A candidate-stage timeout returns
`504 candidate-time-limit`; requiring a thirteenth call returns
`503 candidate-tool-limit` without executing it. Run recovery remains open.
A proposal stored before a later menu or snapshot failure is not ready.
Graph 1 HTTP errors follow the MCP Problem Details field convention; GET of a
failed run instead returns a safe `error.code` as part of its `200` response.
Public Graph 1 responses use `Cache-Control: no-store`. Creation and
confirmation POSTs require CSRF validation and an allowed Origin when supplied;
confirmation does not require an idempotency key.

Graph 1 execution, the public creation flow, proposal/snapshot writers and
confirmation remain unimplemented; a run-creation service exists without a
production caller. Verify them with focused node and contract tests, authorization
and idempotency tests, and isolated PostgreSQL/RabbitMQ integration tests.
