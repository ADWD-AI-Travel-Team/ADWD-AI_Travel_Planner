# Feature 4: Graph 1 implementation plan

## 1. Goal and current status

Deliver candidate discovery through saved human confirmation:

1. Authenticate the owner and create a run with a frozen planning context.
2. Run Graph 1 to obtain and validate a shortlist, then persist its matching
   menu and catalog snapshots.
3. Return candidates for review. Save the owner's selected and pinned places
   and report confirmation saved.

Do not start Graph 2 or return a schedule in this delivery. The
[Graph 1 decisions](feature-4-graph1-decisions.md),
[F4 specification](../Specs/feature-4-agent-through-seven-tools.md), and
[MCP contract](../contract/feature-4/post-mcp-tools.md) describe the intended
behavior. This plan is not evidence that a step has been implemented or tested.

Current working-branch status:

- Public run creation, read and candidate confirmation are wired to PostgreSQL.
  Run creation commits its dispatch intent and outbox command atomically.
- Core supports worker claim, renewable fenced leases, tool and repair
  reservations, validated proposals, trusted catalog/menu staging, completion
  and safe failures. A recovery job fails expired dispatches and leases.
- PlannerAgent has an opt-in LangGraph worker using a fixed synthetic Gemini
  prompt. It rejects nonfixture input before a provider call; it is not a
  real-traveler solution.
- Isolated PostgreSQL tests exercise public create through confirmation,
  concurrent confirmation, catalog change, lease and recovery. An opt-in
  end-to-end test also exercised the public API, outbox, RabbitMQ and the real
  Python worker through confirmation using a fake synthetic model. Python
  provider tests use mocked HTTP transports; no live Gemini call was tested.
- The worker has a durable 90-second wall-clock cap after claim, but the
  specified   active-time ledger across phases and clock-anomaly handling remain
  unimplemented. The user accepted this timing simplification for the synthetic
  MVP, not as full contract compliance. A standalone synthetic fixture setup
  also remains open.
- New migrations were applied only to disposable PostgreSQL test containers.
  Existing deployments must be verified separately; no new migration or
  `track_commit_timestamp` change has been applied to a shared database.

## 2. Invariants and boundaries

- Authenticate the caller, derive the active group from its server session,
  verify membership and resolve the owner on the server. Do not trust a client
  or a model to supply user, group or member identity.
- Validate 1-7 contiguous trip dates, the daily window and starting place
  against the F4 contract. Reject missing group total or any member cap before
  creating a run or invoking a model.
- Use a closed proposal schema; ordinary success requires 8-12 distinct
  candidates from the run's current pool and exactly one valid score per
  run-scoped alias. Do not invent places, members or menu items.
- Project model inputs with an explicit allowlist. Do not send prices, menus,
  budgets, `priceLevel`, opening hours or information derived from opening hours,
  `visitedPlaceIds`, `startingPlaceId`, place descriptions, internal identities
  or secrets to a Graph 1 prompt. Gemini Free experiments
  use synthetic data only; do not send real profiles or other sensitive
  information to an external provider.
- Persist a validated proposal before the single `get_menu` shortlist call.
  Persist the complete matching menu and catalog snapshots and transition to
  ready atomically. Confirmation is accepted only for an owner-authorized ready
  run.
- Share the run's 12 attempted tool calls, two repair rounds and 90 seconds of
  active execution across phases and retries. User waiting time is excluded.
  No automatic tool retry; never reset limits on recovery.
- No migration is applied to any database without explicit approval. Use
  isolated test databases and synthetic data; do not test against shared
  Supabase by default.

## 3. Dependencies and review gates

The steps below are reviewable milestones, not a claim that intermediate
milestones form a working public API.

```text
0. Resolve contracts and recovery
    -> 1. Run/context persistence
    -> 2. Proposal/snapshot and confirmation persistence
    -> 3. Python client and safe model boundary
    -> 4. Graph nodes and limits
    -> 5. RabbitMQ + public API integration
    -> 6. End-to-end verification
```

Steps 1-3 can use test doubles for dependencies not yet implemented. Step 2
requires the run/context model from step 1. Step 4 uses the boundaries and
contracts from steps 2 and 3. Step 5 integrates the preceding pieces; do not
expose a success-shaped placeholder while they are incomplete. Step 6 requires
the whole path.

### Step 0 - Finish contracts and write contract tests first

**Work**

1. Use the agreed `scores` field name in the proposal and public response.
   The user approved the proposal's closed object structure, the same stored
   JSON structure and seven catalog fields for the `201` response. Catalog and
   menu snapshots are reused on later authorized reads; define their transaction
   and concurrency strategy and remaining bounds. The successful `201` and
   Graph 1 GET server schemas and list ordering are selected.
   The user selected `dayFramework` rather than per-candidate
   `suggestedTimeOfDay` and approved its date, slot, uniqueness and unassigned
   candidate rules. The user approved the Graph 1 planning-data projection and
   excluded visited-place history. Empty member interests use a neutral score
   of 5; reasons have a 1-300 Unicode code-point limit after trimming. Define
   the remaining bounds. Invalid candidate output uses bounded repair and
   `502 candidate-repair-limit` on exhaustion. The timeout and tool-limit
   mappings are selected; finalize other error and recovery mappings. See the
   [working candidate contract](../contract/feature-4/graph1-candidates.md).
2. Specify HTTP request/response and error details for run creation, read and
   save-only confirmation, including CSRF/origin policy and owner access.
   The owner must still belong to the run's original group for reads,
   confirmation and replay; a changed member set returns
   `409 planning-context-changed`. Public HTTP follows the selected CSRF,
   Origin, no-store and MCP-style Problem Details conventions; define
   remaining error mappings and worker concurrency handling.
   The initial POST waits up to 20 seconds after durable creation, returns `201`
   only when ready, or `202` with a GET location while still collecting.
   An unclaimed command times out after 5 minutes, with race-safe claim/failure.
3. Implement fingerprinting over validated dates, daily window and exact
   starting-place ID, and authorize replay against the run's original group.
   In-progress replay is `409 run-in-progress` with authorized `runId`;
   after processing ends, replay is `303` to the run's GET endpoint, including
   for failed runs. The key stays bound while the session is retained, without
   a 24-hour expiry. Use the selected versioned canonical fingerprint and
   unique-index loser recovery; specify and test the atomic transactions.
4. Validate the selected command and `Graph1ResultIntegrationEvent` envelopes:
   UUID `id`, `correlationId` and `runId`, UTC `creationDate` and
   `schemaVersion: 1`; result messages add an outcome and safe failure code.
   Messages carry no capability. The selected design uses outbox, lease and
   fencing, durable ACK, and fail-closed recovery (`worker-interrupted`) rather
   than automatically rerunning a graph after a claimed worker crashes.
   The initial lease is 30 seconds with roughly 10-second heartbeats; define
   and test the recovery and quarantine transactions.
5. Specify authenticated internal operations to read context, persist proposals
   and commit snapshots; define ownership, state transitions and concurrency.
   The selected boundary requires service authentication and a time-limited
   run-scoped capability, plus the active lease and fencing token for writes.
   Core independently validates and persists proposals and controls trusted
   menu/catalog data; the worker requests completion without supplying
   authoritative snapshot values. Core stages trusted results during the
   single `get_menu` call and rejects relevant changes before ready commit.
   The initial worker claim uses service authentication and a matching pending
   command to obtain its lease/capability; the command ID is not a secret or
   proof of broker delivery. Capability lifetime must not exceed its lease.
   The approved headers, claim/renewal, core payloads, errors, repair-reservation
   invariant and active-time ledger approach are in the
   [internal contract](../contract/feature-4/graph1-internal-operations.md).
   A secret and `runId` alone must not grant access.
6. Write contract tests first for already specified behavior: public
   create/read/confirmation, proposal/reference validation, selected internal
   payloads and authentication, MCP staging and message envelope. Use synthetic
   data and test doubles; tests may initially fail because the target endpoints
   are not implemented. Do not alter existing tests or validators to hide
   failures. The security and initial create/replay subsets have been added;
   remaining replay, response, state, proposal, staging and message cases
   still need to be written with trustworthy run/context fixtures.
7. Before a test or implementation relies on them, specify the repair
   reservation path/response, failure-operation allowlist/response, terminal
   duplicate outcome and other unresolved error precedence. Finalize the
   ledger segment/watchdog protocol, catalog/membership transaction mechanics,
   remaining model field bounds, provider limits and retention policy; verify
   them against the real environment and writers rather than assuming them.

**Gate:** Each behavior being implemented has a reviewed, unambiguous contract
and a failing focused contract test; unresolved details are recorded instead
of guessed. Cross-process, broker and database concurrency claims also need
isolated integration tests.

**Create-test fixture:** `Feature4Graph1CreateHttpContractTests` requires a
running Docker-compatible daemon and access to the `postgres:16-alpine` image.
This requirement also applies when the full contract-test suite runs in CI.
The fixture starts a disposable PostgreSQL container with a loopback-only
host port, applies existing migrations only to that container, seeds synthetic
data, disables hosted services in the test host, and disposes the container.
No shared database or broker is needed. From the contract-test project directory,
use `dotnet build --no-restore` and then
`dotnet test --no-build --filter "FullyQualifiedName~Feature4Graph1CreateHttpContractTests"`.

The tests exercise equivalent and changed requests, concurrent submissions,
membership changes and terminal replay. They target a direct command in the
existing outbox table and inject a PostgreSQL failure to test rollback. A
controlled-clock test observes the EF commit, advances fake time by three
seconds before the caller resumes, then checks the 19.999/20-second boundary.
The older wall-clock test remains an approximate end-to-end check.

The new behavioral assertions have not yet been reached. The post-commit test
depends on the selected injectable `TimeProvider` and EF transaction seam;
the terminal fixture requires the planned `failure_code` column. Still needed:
early completion and successful `201` with a real result notification,
published RabbitMQ envelope/ACK, rollback and concurrency integration under
real worker races, and ready/confirmed terminal replay fixtures.

### Step 1 - Create the run and trusted context

**Progress (2026-12-13):** Request, group/budget and catalog/matrix validation,
frozen member context, atomic session/run/outbox creation and owner-scoped
replay are implemented as services. A database membership guard and bounded
transaction-conflict retries protect the tested creation races. Internal
context reads require a separate `Graph1:WorkerSecret`, HTTPS, a valid hashed
capability and current lease, and recheck the original group. Initial claim
issues a run-scoped capability and checks the five-minute deadline using the
commit timestamp. MCP requests reserve tool slots and execute under a verified
lease and fence; database-backed tests cover claim exclusivity, invalid
capability, stale fencing and a concurrent last-slot reservation.

These services are not connected to public creation; recovery
and broker delivery are not implemented. Existing shared-secret-only MCP
clients need migration to the worker credential and lease headers. The Step 1
gate also references public read and
confirmation paths delivered in later steps, so it remains incomplete. The new
migrations were applied only to approved disposable test databases, not to
shared environments.

**MVP progress (2026-12-14):** Core validates and stores a versioned proposal,
stages trusted menu/catalog data during `get_menu`, and commits matching
snapshots on completion after a catalog recheck. Current leases can be renewed.
The ready transition has been
exercised in a disposable PostgreSQL test. Catalog race coverage, public
confirmation, real worker and end-to-end execution are still outstanding.

**Likely touchpoints:** existing `PlanningSession`, `PlanningMember` and
`AgentRun` entities and mappings; ASP.NET application/infrastructure services;
existing authentication and active-group patterns. Reuse shared validation
and authorization mechanisms where applicable.

**Work**

1. Resolve the caller's active group and current members, budget totals/caps,
   interests and visited-place IDs from trusted server data. Assign stable
   aliases scoped to the run; freeze the required profile and budget snapshots.
2. Validate input, catalog/matrix starting place, membership and budget readiness.
   Read the group, profile and budget context from a consistent database view;
   create the session, members, run and outgoing command atomically. Choose
   and test the isolation or concurrency strategy so simultaneous changes
   cannot produce a mixed snapshot.
3. Store the owner-scoped UUID submission key and canonical request fingerprint.
   Enforce same-key replay and changed-request conflict under concurrent calls;
   a losing submission reads the existing run rather than creating another.
4. Add the authenticated internal read boundary for minimum run context;
   enforce the reviewed run-scoped capability, ownership and current
   membership rules.

**Gate:** focused tests cover invalid dates/window/place, unauthenticated or
unauthorized access, missing budgets, stable aliases and profile snapshots;
isolated PostgreSQL tests cover rollback, concurrent duplicate keys and group
changes. Cover malformed, unordered and nonconsecutive dates, `24:00` and
overnight windows, missing/unknown request fields and exact starting-place IDs.
Verify the owner leaving the original group denies reads, replay and
confirmation without exposing run data; changing active group alone does not.
Verify other member-set changes return `409` on all three operations without
exposing stale candidate data, including concurrent changes.
No endpoint reports candidate success merely because a run was stored.

### Step 2 - Proposal, snapshot and user confirmation

**Likely touchpoints:** Core application/infrastructure services, run
persistence mappings and contract tests. Keep the existing `get_menu` handler
and shared eligibility logic.

**Work**

1. Validate the complete proposal schema and reference set against the current
   candidate pool and member aliases. Save the proposal before menu retrieval.
2. Store the full menu response and approved catalog snapshot and set
   `awaiting_candidate_confirmation` in one transaction conditioned on the
   same proposal/pool, current owner and frozen member set, and a consistent
   catalog view. A changed context, stale search, changed proposal,
   inconsistent catalog/menu data or concurrent worker must not leave
   mismatched snapshots or a ready state. Verify protection against relevant
   group and catalog writers, including relevant insertions and deletions;
   do not hold locks over model calls. Stage trusted source data during the
   one `get_menu` call rather than accepting worker-supplied prices.
3. Implement owner-only candidate confirmation: 1-12 distinct selected IDs from
   the proposal, distinct pins within that selection, and a matching snapshot.
   Save selection and `candidates_confirmed` atomically; duplicate is `409`.
4. Do not start Graph 2 or call `get_menu` again after confirmation.

**Gate:** tests cover invalid schema, 7/8/12/13 IDs, duplicate/out-of-pool IDs,
missing/unknown aliases, omitted/extra/duplicate dates, empty frameworks,
repeated or unknown framework IDs, unassigned selectable candidates, stale
proposals, snapshot mismatch and rollback. Verify later reads preserve both
snapshots and approved ordering after catalog changes, and inconsistent
capture cannot become ready.
Cover neutral scores for members with empty interests and blank,
boundary-length and overlong reasons.
Confirmation tests cover nonowner, invalid selection/pins, missing snapshot,
missing/null arrays, empty pins, preserved order, duplicate/concurrent
confirmation and the exact `200` response with no draft.
Use real PostgreSQL in isolated integration tests for transaction and race
claims.

### Step 3 - Python-to-Core and Gemini boundaries

**Likely touchpoints:** `src/PlannerAgent/app/config.py`, a Core HTTP client,
model adapter, `pyproject.toml` if a verified dependency is required, and
PlannerAgent tests.

**Work**

1. Implement a typed Core client using the existing `/mcp/tools` contract and
   the reviewed internal boundary. Keep service secrets server-side; never log
   credentials, raw private profiles or monetary model inputs.
2. Preserve precise `get_profile`, `search_places` and `get_menu` argument and
   response shapes. Map timeout, invalid response and service errors explicitly;
   do not silently retry or fabricate results. Record required sanitized tool
   logs and count attempted calls consistently with Core.
3. Configure Gemini through environment/secret storage and a model adapter.
   Verify the proposed model, available free quota and adapter compatibility
   before adding a dependency. Request structured JSON; independently validate
   content and references.
4. Use synthetic fixtures only for external Gemini experiments. Use a fake model
   and fake HTTP transport for repeatable automated tests.

**Gate:** tests check exact wire arguments, errors, no implicit retries, safe
logging, invalid provider output and prompt allowlisting. Inspect generated
prompts to prove prices, menus, `priceLevel`, opening data and derived opening
information, visited history, starting place, descriptions, secrets and real
identities are excluded, including from repair prompts. Test invalid, expired,
wrong-run and wrong-operation capabilities and stale write fencing. Verify the
serialized projection at 262,144 and 262,145 UTF-8 bytes, including no model
call or silent truncation for an over-limit input. Test unauthorized and
unknown-command claims, exclusive lease grant, expiration and renewal.
Cover authorized malformed calls consuming slots, unauthorized calls not
changing counters, blocked call auditing, concurrent slot reservation and
repair reservation before a failed provider call.

### Step 4 - Implement candidate discovery graph

**Likely touchpoints:** `src/PlannerAgent/app/agent/state.py`, `graph.py`,
node/schema modules only as needed, and `src/PlannerAgent/tests/test_graph.py`.

**Work**

1. Define typed state and explicit nodes for context, profile, search, scoring,
   framework, validated proposal persistence, menu retrieval and snapshot
   commit. State is not itself durable or a model prompt.
2. Apply the reviewed schema and references before persistence; fail explicitly
   for fewer than eight eligible places or invalid/unusable model output.
   Check score and reference rules without pretending schema validation proves
   semantic grounding.
3. Enforce shared call, repair and active-time limits including failure paths;
   coordinate persisted counters with Core. Do not reset counters on retry.
4. Keep model access limited to projected data and ensure menu output is used
   only by trusted code and the authorized response.

**Gate:** fake-model/tool tests verify node order, exact tool calls, no menu
call before proposal persistence, bounded repairs, limits, propagation of
errors and no success on failed snapshot commit. Cover invalid output, sanitized
repair feedback, exhausted candidate repairs, and a valid stored proposal whose
subsequent menu or snapshot step fails. Check the distinct candidate-stage
provider, time and tool-limit errors, including completion after exactly 12
calls without a thirteenth. Verify active-time accumulation, excluded queue/user
wait, overlap handling and rejection of results after the deadline. Graph
terminates waiting for the user, without starting Graph 2.

### Step 5 - Connect worker and public APIs

**Likely touchpoints:** Core run controllers/services and event/outbox code;
PlannerAgent messaging, dispatch and handlers; API contract tests.

**Work**

1. Implement reviewed command and correlated reply contracts. Persist run
   creation and outgoing command together, and publish via the outbox. Claim a
   lease with a fencing token, and require it for result writes. Do not ACK
   before durable state; deduplicate deliveries. On expired claimed-worker
   leases, fail the run with `worker-interrupted` rather than automatically
   rerunning the graph. Reject stale worker writes.
2. Implement `POST /agent/runs`, `GET /agent/runs/{runId}` and the save-only
   confirmation endpoint. Preserve authentication, CSRF, ownership, no-store
   behavior and exact response/error contracts.
3. Ensure provider, worker, tool and persistence failures surface to the owner
   as documented; do not infer graph success from a RabbitMQ ACK.

**Gate:** HTTP contract tests use the real controller pipeline and controlled
services. Isolated RabbitMQ/PostgreSQL tests prove correlation, durable
publication and ACK, duplicate delivery, fail-closed expired-lease recovery,
stale-write rejection, claim versus 5-minute timeout and no duplicate runs or
confirmations. A request
returns `201` only after proposal and matching snapshots are ready. Verify
the 20-second initial wait and `202` without candidate data when still
collecting, CSRF/Origin rejection and `no-store` on successes, errors and
replay redirects.

### Step 6 - End-to-end verification and handoff

1. Run a synthetic-data flow against isolated Core, PostgreSQL and RabbitMQ:
   create run -> candidate response -> save selection -> read confirmed state.
   Verify no Graph 2 execution and no second menu call.
2. Exercise failures: fewer than eight places, invalid model JSON/references,
   stale catalog, provider timeout/quota, storage failure, lost reply, duplicate
   message/request, unauthorized access and exhausted budgets.
3. Run documented repository checks from the root:

   ```bash
   bash scripts/check-lint.sh
   bash scripts/check-format.sh
   bash scripts/check-types.sh
   bash scripts/check-tests.sh
   ```

   From `src/PlannerAgent`, run the documented Python checks: `pytest -q`,
   `ruff check .` and `ruff format --check .`. The live RabbitMQ test is opt-in
   and requires an isolated broker. Repository test scripts do not replace these
   Python checks.
4. Record what actually ran, database/provider environment, limitations and
   any deferred Graph 2 integration. A live Gemini smoke test, if available,
   uses synthetic data only and must not be a CI requirement.

**Final gate:** the exact Graph 1 and confirmation contract works end to end
in the isolated environment; failures remain explicit; no unapproved database
migration or secret disclosure occurred.
