# Feature 4: Graph 1 implementation plan

## 1. Goal and current status

Deliver candidate discovery through saved human confirmation:

1. Authenticate the owner and create a run with a frozen planning context.
2. Run Graph 1 to obtain and validate a shortlist, then retrieve and persist its
   matching menu snapshot.
3. Return candidates for review. Save the owner's selected and pinned places
   and report confirmation saved.

Do not start Graph 2 or return a schedule in this delivery. The
[Graph 1 decisions](feature-4-graph1-decisions.md),
[F4 specification](../Specs/feature-4-agent-through-seven-tools.md), and
[MCP contract](../contract/feature-4/post-mcp-tools.md) describe the intended
behavior. This plan is not evidence that a step has been implemented or tested.

As of 2026-12-13:

- The three Core handlers exist; HTTP contract tests use fake services, and
  their database-backed integration has not been established by those tests.
- `AgentRun` maps the pool, proposal, snapshot, confirmation and counters.
  The additive proposal/snapshot migration was applied to the configured
  Supabase database; verify schema state separately in every other environment.
- PlannerAgent has a placeholder graph and RabbitMQ scaffold, but no real
  Graph 1, MCP client, model integration, run writer or confirmation flow.
  The planning-request handler currently returns without running a graph.
- Neither the public run endpoints nor the trusted internal context and
  persistence boundary are implemented. The current service secret is not
  evidence of run-owner authorization.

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
  Persist the complete matching snapshot and transition to ready atomically.
  Confirmation is accepted only for an owner-authorized ready run.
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

### Step 0 - Finish contracts before writing dependent behavior

**Work**

1. Use the agreed `scores` field name in the proposal and public response.
   Define the exact closed model proposal, stored JSON and public response
   separately. The user selected `dayFramework` rather than per-candidate
   `suggestedTimeOfDay` and approved its date, slot, uniqueness and unassigned
   candidate rules. The user approved the Graph 1 planning-data projection and
   excluded visited-place history; define remaining bounds and empty-interest
   scoring. See the
   [working candidate contract](../contract/feature-4/graph1-candidates.md).
2. Specify HTTP request/response and error details for run creation, read and
   save-only confirmation, including CSRF/origin policy and owner access.
   `POST /agent/runs` returns `201` only after a candidate result is ready.
3. Define canonical idempotency fingerprinting, authorization on replay and
   behavior for in-progress, completed and failed runs. The selected
   in-progress behavior is `409 run-in-progress` with authorized `runId`.
4. Define versioned command/reply envelopes, correlation, durable publication,
   worker idempotency, timeout/recovery, and how replies relate to the `201`
   and `GET` contracts. Decide how to prevent duplicate execution after crashes.
5. Specify authenticated internal operations to read context, persist proposals
   and commit snapshots; define ownership, state transitions and concurrency.
   A secret and `runId` alone must not grant access.

**Gate:** API, JSON shapes, errors and recovery are unambiguous and reviewed;
remaining product decisions are recorded instead of guessed.

### Step 1 - Create the run and trusted context

**Likely touchpoints:** existing `PlanningSession`, `PlanningMember` and
`AgentRun` entities and mappings; ASP.NET application/infrastructure services;
existing authentication and active-group patterns. Reuse shared validation
and authorization mechanisms where applicable.

**Work**

1. Resolve the caller's active group and current members, budget totals/caps,
   interests and visited-place IDs from trusted server data. Assign stable
   aliases scoped to the run; freeze the required profile and budget snapshots.
2. Validate input, catalog/matrix starting place, membership and budget readiness.
   Create session, members and run atomically. Choose and test the isolation or
   concurrency strategy so simultaneous group changes cannot produce a mixed
   snapshot.
3. Store the owner-scoped UUID submission key and canonical request fingerprint.
   Enforce same-key replay and changed-request conflict under concurrent calls.
4. Add the authenticated internal read boundary for minimum run context;
   preserve ownership and current membership rules.

**Gate:** focused tests cover invalid dates/window/place, unauthenticated or
unauthorized access, missing budgets, stable aliases and profile snapshots;
isolated PostgreSQL tests cover rollback, concurrent duplicate keys and group
changes. No endpoint reports candidate success merely because a run was stored.

### Step 2 - Proposal, snapshot and user confirmation

**Likely touchpoints:** Core application/infrastructure services, run
persistence mappings and contract tests. Keep the existing `get_menu` handler
and shared eligibility logic.

**Work**

1. Validate the complete proposal schema and reference set against the current
   candidate pool and member aliases. Save the proposal before menu retrieval.
2. Store the full menu response and set `awaiting_candidate_confirmation` in
   one transaction conditioned on the same proposal/pool. A stale search,
   changed proposal or concurrent worker must not leave a mismatched snapshot
   or ready state.
3. Implement owner-only candidate confirmation: 1-12 distinct selected IDs from
   the proposal, distinct pins within that selection, and a matching snapshot.
   Save selection and `candidates_confirmed` atomically; duplicate is `409`.
4. Do not start Graph 2 or call `get_menu` again after confirmation.

**Gate:** tests cover invalid schema, 7/8/12/13 IDs, duplicate/out-of-pool IDs,
missing/unknown aliases, omitted/extra/duplicate dates, empty frameworks,
repeated or unknown framework IDs, unassigned selectable candidates, stale
proposals, snapshot mismatch and rollback.
Confirmation tests cover nonowner, invalid selection/pins, missing snapshot,
duplicate/concurrent confirmation and the exact `200` response with no draft.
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
identities are excluded, including from repair prompts.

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
errors and no success on failed snapshot commit. Graph terminates waiting for
the user, without starting Graph 2.

### Step 5 - Connect worker and public APIs

**Likely touchpoints:** Core run controllers/services and event/outbox code;
PlannerAgent messaging, dispatch and handlers; API contract tests.

**Work**

1. Implement reviewed command and correlated reply contracts. Persist run
   creation and dispatch reliably using the selected transaction/outbox
   strategy. Do not acknowledge successful processing before durable result
   handling; handle redelivery, crash and timeout without duplicate graph work.
2. Implement `POST /agent/runs`, `GET /agent/runs/{runId}` and the save-only
   confirmation endpoint. Preserve authentication, CSRF, ownership, no-store
   behavior and exact response/error contracts.
3. Ensure provider, worker, tool and persistence failures surface to the owner
   as documented; do not infer graph success from a RabbitMQ ACK.

**Gate:** HTTP contract tests use the real controller pipeline and controlled
services. Isolated RabbitMQ/PostgreSQL tests prove correlation, redelivery,
retry/recovery and no duplicate runs or confirmations. A request returns `201`
only after proposal and matching snapshot are ready.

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
