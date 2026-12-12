# Feature 4 — MCP Tools Implementation Plan

Status: profile, place-search, and menu handlers implemented; contract
consolidated in one endpoint document; planning migrations applied to the shared
database on 2026-12-12 and verified with no pending EF migrations | Open
integration decision: R5 price visibility.

This plan implements exactly three Feature 4 tools behind `POST /mcp/tools`:
`get_profile`, `search_places`, and `get_menu`. The other four MCP tools and the
LangGraph agent itself are out of scope.

The shared contract is the behavioral source of truth for the endpoint and all
seven tools:

- [`post-mcp-tools.md`](../contract/feature-4/post-mcp-tools.md)

The three former per-tool contract paths remain as non-normative redirects.
The migration chain was explicitly approved and applied to the configured
shared database on 2026-12-12. Its backup/restore status has not been verified.

## 1. Scope and invariants

Implement:

- One `POST /mcp/tools` endpoint that dispatches exactly three `toolName` values.
- `get_profile`, reading the run's frozen member set.
- `search_places`, reading the planning-eligible catalog with the six closed
  filters.
- `get_menu`, reading one place's menu or the run's whole confirmed selection in
  one call.
- Service-to-service authentication with `X-MCP-Secret-Key`.
- Per-run tool-call accounting that rejects call 13.
- A Python-side client and tool-log writer, deferred to Phase 5.

Keep these invariants:

- The endpoint is server-to-server only. A browser, an end user, or any other
  client must never be able to call it. Missing or mismatched
  `X-MCP-Secret-Key` is `401` before any run or catalog read.
- The secret is compared in constant time, read from backend configuration, and
  never written to source control, `appsettings.json`, prompts, logs, traces, or
  responses.
- `runId` is orchestration metadata, never a tool argument. It arrives in the
  envelope and is resolved server-side through
  `agent_runs.run_id → agent_runs.planning_session_id →
  planning_sessions.planning_session_id → planning_sessions.owner_account_id`.
  Possession of a `runId` or of the secret alone authorizes nothing.
- Argument objects are closed. Unknown properties are rejected before any data
  read. Identity, budget, price, and trusted reference data are never accepted
  from the caller.
- Only the three implemented `toolName` values are accepted. The other four
  return `400 invalid-tool-request` rather than a silently empty success.
- Every attempt consumes one call from the run's 12-call budget, including
  malformed arguments and tool errors. Attempt 13 is rejected with `429` and
  executes nothing. Nothing retries automatically.
- Tool results contain no account/group identifiers, names, email, session
  tokens, or budgets. Monetary fields are limited to the catalog values required
  by the individual MCP contracts; only `compute_cost` returns calculated
  totals.
- Planning eligibility has exactly one definition in this codebase and is shared
  with the Feature 1 places endpoint. A second copy is forbidden.
- The tools are read/compute only. They never create, mutate, save, or publish a
  schedule.
- Do not add a framework, database, or dependency. Do not weaken tests. Do not
  run a migration, deploy, commit, or push as part of this plan.

## 2. Current repository baseline

| Area | Observed state | Implementation consequence |
| --- | --- | --- |
| MCP endpoint | The shared `/mcp/tools` controller and all seven tool dispatch cases are present. One `IMcpToolService` and `McpToolContracts` define the application boundary; the current infrastructure methods for the three profile, search, and menu tools return explicit `501` responses until their data handlers are implemented. | The HTTP boundary is covered through the shared service with fake implementations. Implement the data handlers in Phase 3. |
| Planning persistence | `PlanningSession`, `PlanningMember`, and `AgentRun` exist. The merged `AgentRun` mapping lacked the schema's search candidate pool and confirmed selection fields; this implementation adds `candidate_pool` and `confirmed_selection` plus an additive migration. The migration chain was applied to the shared database after explicit approval; EF reports no pending migrations. | Keep the pool of returned place IDs separate from the scored `candidates` proposal. Backup/restore status remains unverified. |
| Catalog read | `IPlaceCatalog.ReadAsync` returns every non-deleted place with menus and photos as `PlaceCatalogRecord`; `EfPlaceCatalog` uses a `RepeatableRead` transaction and `AsSplitQuery`. | `search_places` and `get_menu` can read through this existing boundary. The published catalog is 150 places, so in-memory filtering is deliberate and measurable, not a shortcut that hides a scale problem. |
| Planning eligibility | Eligibility, opening-hours validity, and availability are shared through `PlacePlanningEligibility`; `ListPlaces` and MCP now use the same policy. | Do not add a second eligibility implementation. Keep F1 regression tests passing. |
| Transport authentication | Users authenticate with a session cookie through `IAuthService`. There is no service-to-service credential, and `appsettings.json` has no `Mcp` section. | Add `Mcp:SecretKey`, a constant-time comparison, and a fail-closed production check. |
| Error handling | `ApiExceptionHandler` maps unexpected failures to a safe `500`. Controllers derive from `ApiController` and use `HandleFailure(Result)` with `CustomProblemDetails`. JSON rejects unmapped members globally. | Reuse these. Map the MCP error table to explicit results rather than broad catches. |
| Tests | `AITravelPlanner.ContractTests` uses `WebApplicationFactory`; the existing MCP tests cover the other four tools. Feature 4 profile, search, and menu tools have isolated HTTP tests using fake call accounting and fake handlers. | Keep these HTTP tests independent of database, catalog, model, and network. Catalog eligibility/parity and persistence behavior still need application-level tests with the real handlers and fake catalog. |
| PlannerAgent | `CoreClient` is a configuration-only placeholder with no HTTP call and no tool-log writer. | The Core tools can be built and tested without it. Calling them from Python and writing the evaluation-format log is Phase 5. |

Primary references:

- [F4 specification](../Specs/feature-4-agent-through-seven-tools.md)
- [Shared MCP endpoint contract](../contract/feature-4/post-mcp-tools.md)
- [Database schema](../database/schema.md)
- [Feature 1 eligibility source](../../src/Application/Places/ListPlaces.cs)
- [Catalog read adapter](../../src/Infrastructure/Places/EfPlaceCatalog.cs)
- [Contract-test host pattern](../../tests/AITravelPlanner.ContractTests/PlacesTestHost.cs)

## 3. Settled decisions and remaining approvals

All six review gates were settled on 2026-12-12. The contract corrections they
required are already applied.

| # | Decision | Contract effect | Implementation effect |
| --- | --- | --- | --- |
| 1 | Planning eligibility reuses the Feature 1 policy: usable hours, a known nonnegative ticket price, a valid menu with at least one item, a known indoor/outdoor classification, and no planning restriction. No second eligibility logic in F4. | `search_places` section 4 corrected. | Phase 3 extracts one shared `PlacePlanningEligibility`; the parity test is the proof. |
| 2 | `get_menu` reads the run's **confirmed selection**, not the search result and not the catalog. The raw candidate pool and scored proposal are stored separately from the accepted selection. An ineligible confirmed place fails the call explicitly. | `get_menu` takes `place: "confirmed-selection"`, adds `409 no-confirmed-selection`, and returns `422` for a stale selected place. Search IDs are persisted in `candidate_pool`; confirmation data is read from `confirmed_selection`. |
| 3 | Create the required tables and review the additive migration chain; apply only with explicit database approval. | none | Approved and applied to the shared database on 2026-12-12. |
| 4 | Scope stays at the three tools and `/mcp/tools`. `POST /agent/runs` and LangGraph are not implemented. Tests use a fake run context. | none | A real planning run remains impossible end-to-end until run creation exists; this is stated, not worked around. |
| 5 | Python sends `X-MCP-Secret-Key`; Core reads `Mcp:SecretKey`, Python reads `MCP_SECRET_KEY`. Stored outside source control, never in the browser, fail closed in production. The secret authenticates the service only; Core still resolves the run and checks the owner from stored data. | none | Phase 4 filter plus a production configuration check. |
| 6 | The counter lives in `agent_runs.tool_calls` and is shared by all MCP tools for the whole run. Every attempt counts, including malformed arguments. Call 13 does not execute. No automatic retry. | none | Phase 3 atomic increment before execution. |

Two consequences worth stating plainly:

- The bulk menu call now happens **after** candidate confirmation, at the start of
  schedule generation. Candidate discovery uses `get_profile` and `search_places`
  only, because the candidate proposal carries scores and a time of day, not menu
  items. The budget therefore reads 2 calls during candidate discovery and up to 9
  during schedule generation, which is 11 of 12.
- "Confirmed selection" is a reserved value of `place` rather than a new `scope`
  argument, because an extra argument costs tool-structure score. The scope stays
  explicit in the value and in the log.

Current follow-up items:

1. Verify a recoverable backup/restore point for the shared database before
   writing test data or considering rollback.
2. Configure the development source for `Mcp:SecretKey` (user-secrets or
   environment); do not write its value to `appsettings.json`.
3. Before PlannerAgent integration, reconcile Feature 4 R5's ban on
   model-visible catalog prices with the MCP contracts' `ticketPriceVnd` and
   menu-item `priceVnd` result fields.

If a later decision changes a wire behavior, update the contract first, then the
tests, then the implementation.

## 4. Delivery sequence

### Phase 0 — Baseline and gate resolution

1. Work on a dedicated implementation branch; keep it separate from this plan.
2. Run the repository checks before any code change:

   ```bash
   bash scripts/check-lint.sh
   bash scripts/check-format.sh
   bash scripts/check-types.sh
   bash scripts/check-tests.sh
   ```

   Record pre-existing failures without weakening a test.
3. Confirm the six settled decisions are reflected in the contracts before
   writing any code, and re-read section 3. If anything no longer matches,
   correct the contract first.
4. Inspect the current `AppDbContext`, EF configurations, model snapshot, and
   `docs/database/schema.md` side by side. Do not infer database state from the
   entity properties.

**Gate:** Decisions 1–6 are settled. Migrations exist in the merged baseline;
their database application status is unverified.

### Phase 1 — HTTP contract tests and dispatch seam

The HTTP boundary tests are in
`tests/AITravelPlanner.ContractTests/Feature4McpToolsHttpContractTests.cs`.
They use `WebApplicationFactory`, fake call accounting, and fake MCP tool
handlers; they require no network, database, or model.

The full target coverage below remains the contract checklist. The tests
currently cover the HTTP boundary; catalog eligibility, exact snapshot reads,
and persistence semantics remain unverified until real application handlers
exist.

1. **Transport and authorization precedence**
   - Missing, malformed, and mismatched `X-MCP-Secret-Key` return `401` before
     any run lookup.
   - A valid secret with an unknown `runId` returns `404 run-not-found`, and the
     response does not disclose whether the run exists.
   - A valid secret with a run owned by another account returns the same `404`.
   - Browser identity fields supplied in the body (`accountId`, `groupId`,
     `userId`) are rejected as `400`, not used.
2. **Envelope and dispatch**
   - Unknown `toolName` returns `400 invalid-tool-request`.
   - Malformed JSON, duplicate properties, and unknown envelope properties
     return `400`.
   - Every response is `application/json` or `application/problem+json` with
     `Cache-Control: no-store`.
3. **`get_profile`**
   - `{"member":"group"}` returns every member in stable alias order with
     `travelerAlias`, `interests`, and `visitedPlaceIds`.
   - An exact alias returns exactly that member.
   - An unknown alias returns `422`, never the whole group.
   - Absent or non-string `member` returns `400`.
   - No name, email, account ID, or group ID appears in the response.
4. **`search_places`**
   - No filters returns only eligible places, sorted by place ID ascending, at
     most 50.
   - Each of `type`, `district`, `setting`, `priceLevel`, `date`, and `time`
     filters independently; supplied filters combine with AND.
   - `priceLevel` outside 1–4, `setting` other than indoor/outdoor, an impossible
     `date`, and `time` without `date` all return `400`.
   - An unpublished `type` or `district` value returns `400`, not an empty 200.
   - A place with no usable hours or no valid menu item is never returned.
   - An available search with no matches returns `200` with empty `items`.
   - **Parity test:** for the same dataset, `search_places` eligibility agrees
     with `GET /places?planningEligible=true` on every place.
5. **`get_menu`**
   - A single place ID returns one `places` entry with its complete item set,
     including an attraction with a single zero-priced item.
   - Items are never padded or truncated.
   - `place: "confirmed-selection"` returns exactly the run's confirmed selection,
     in ascending order.
   - `place: "confirmed-selection"` before any confirmation returns
     `409 no-confirmed-selection`.
   - A selected place that became ineligible fails the whole call with `422` and
     returns no partial array.
   - An unknown, ineligible, or out-of-selection single ID returns `422`.
   - `place` absent, empty, or not a string returns `400`; a `scope` property is
     rejected.
6. **Call accounting**
   - Twelve attempts succeed and the thirteenth returns `429` without executing.
   - A malformed attempt still consumes a call.
   - The counter is read from `agent_runs`, so a second request cannot reset it.

**Gate:** The Feature 4 HTTP contract tests pass through the controller using
fake services. They cover transport ordering, envelope/argument validation,
wire shapes, error mapping, and call accounting, but do not prove database-backed
handler behavior.

### Phase 2 — Reconcile merged planning persistence

The merged entity/migration baseline did not contain the search candidate pool
or confirmed selection fields described by the database schema. This
implementation adds `AgentRun.CandidatePool` and `AgentRun.ConfirmedSelection`,
updates the model snapshot, and generates the additive
`AddMcpCandidatePool` migration. The pending chain was explicitly approved and
applied to the shared database on 2026-12-12; a subsequent EF migration listing
showed no pending migrations.

`candidate_pool` is the latest successful search result as a JSON array of
place IDs. `candidates` remains the scored candidate proposal. The
`confirmed_selection` JSON object contains `selectedPlaceIds` and
`pinnedPlaceIds`.

**Gate:** EF model tests pass and `AddMcpCandidatePool` contains only the two
JSONB columns. EF confirms the migration is applied; backup/restore status
remains unverified.

### Phase 3 — Application layer

The existing `IMcpToolService`, controller dispatch, call registration, and
`McpToolService` contain the shared MCP boundary and the four existing tool
implementations. Keep the three new methods and their related helpers in
`McpToolService.cs`, following that structure.
2. Share planning eligibility, menu validity, opening-hours validity, and
   availability through `Application/Places/PlacePlanningEligibility`; both
   `ListPlaces` and MCP use this policy.
3. Filter the public catalog in memory; use the run's daily start time when a
   date is provided without a time; persist the returned place IDs to
   `agent_runs.candidate_pool`.
4. Read `get_profile` data only from `planning_members.profile_snapshot`, never
   from live account profiles or identity fields.
5. Implement `get_menu` for a single ID and for `"confirmed-selection"`, reading
   the approved set from `agent_runs.confirmed_selection`, returning complete
   item sets, and failing the whole call with `422` when any selected place is no
   longer plannable.
6. Use the existing atomic `RegisterAttemptAsync` call before dispatch so
   malformed requests and handler errors still consume a call.

**Gate:** Feature 1 regression tests, focused shared-eligibility tests, model
mapping tests, and MCP HTTP contract tests pass. Real database-backed handler
behavior remains unverified until run-context persistence is available in an
approved test environment.

### Phase 4 — Web API endpoint and secret authentication

The shared `McpToolsController`, secret validation, closed argument parsing,
dispatch, Problem Details mapping, and `Cache-Control: no-store` behavior are
already implemented and covered by the MCP HTTP contract tests. No second
controller or MCP-specific application dispatcher is needed.

**Gate:** The MCP HTTP contract tests pass through the existing pipeline,
including exact status, media type, and no-store assertions.

### Phase 5 — PlannerAgent client and evaluation-format tool log

Deferred unless the team wants end-to-end evidence in this delivery.

1. Replace the `CoreClient` placeholder with a real `post_tool(run_id, tool, args)`
   call that sends `X-MCP-Secret-Key` from `MCP_SECRET_KEY` and performs no
   automatic retry.
2. Add a tool-log writer emitting one line per model call as
   `{requestId, seq, tool, args}`, written before any correction, with
   `toolCalls` equal to the line count.
3. Keep the log free of names, emails, tokens, and the secret.

**Gate:** A dry run against a local Core instance produces a log whose line count
matches `toolCalls` and whose `get_menu` lines all carry `place`.

### Phase 6 — Full verification

Run the repository checks from the repository root:

```bash
bash scripts/check-lint.sh
bash scripts/check-format.sh
bash scripts/check-types.sh
bash scripts/check-tests.sh
```

Then review the diff for: no secret in source or settings, no browser-reachable
`/mcp` route, no second eligibility implementation, no weakened test, no applied
migration, and no account identifier in a response or log.

**Gate:** All checks pass and every unresolved item is documented as unverified
rather than passed.

## 5. Suggested commit boundaries

1. `test(f4): add Feature 4 MCP tool contract coverage` — HTTP contract tests
   with fake run context and catalog; expected red until implementation.
2. `feat(f4): add MCP candidate-pool persistence` — JSONB properties, EF
   configuration, model tests, and the additive migration source.
3. `refactor(f1): extract shared place planning eligibility` — pure extraction
   proven by unchanged Feature 1 tests.
4. `feat(f4): implement profile, search, and menu MCP tools` — argument readers,
   dispatcher, three handlers, pool handling, call counting.
5. `feat(f4): protect the MCP endpoint with the service secret` — filter,
   configuration key, Problem Details mapping, no-store.
6. `feat(f4): call the MCP tools from PlannerAgent` — optional Phase 5 client and
   tool-log writer.
7. `docs(f4): record MCP tool implementation and verification` — status update
   only after real results exist.

Keep the migration in its own commit. Never apply it in a commit that also
changes behavior.

## 6. Completion checklist

- [x] Decision 1: the `search_places` eligibility paragraph now requires a known
  ticket price and the Feature 1 policy.
- [x] Decision 2: `get_menu` reads `agent_runs.confirmed_selection`; the
  `"confirmed-selection"` value, `409 no-confirmed-selection`, and the explicit
  `422` for a stale selected place are in the contract.
- [x] Phase 2: the additive candidate-pool/selection migration is generated,
  reviewed, applied to the shared database, and verified in EF migration history.
- [x] Decision 4: the run-creation boundary is agreed; the tools cannot serve a
  real planning run yet.
- [ ] Decision 5: `Mcp:SecretKey` is configured, fail-closed, and absent from
  source.
- [x] Decision 6: the 12-call counter is run-scoped and shared between graphs.
- [ ] All three tools match their contracts, including every documented status
  code, media type, and `no-store`.
- [ ] Eligibility has a single implementation and the parity test passes.
- [ ] Call 13 is rejected without execution and a malformed attempt still counts.
- [ ] No account, group, name, email, price, or secret appears in a response or
  log.
- [ ] Repository checks pass; anything unverified is reported as unverified.

## 7. Out of scope

This plan does not implement `get_travel_time`, `get_weather`, `compute_cost`,
`validate_plan`, the LangGraph graphs, candidate scoring, itinerary generation,
`POST /agent/runs`, candidate confirmation, schedule persistence, or the
evaluation-format report. It also does not change the Feature 1 HTTP contracts,
the travel-time matrix, weather ingestion, or deployment.
