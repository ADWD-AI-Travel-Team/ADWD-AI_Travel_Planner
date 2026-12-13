# Feature 4 — MCP Tools Implementation Plan

Status: the `get_menu` handler now reads the persisted candidate shortlist and
rejects the former menu modes. EF mappings and an additive migration source for
proposal/menu JSONB have been added; the new migration was applied to the
configured Supabase database on 2026-12-13.
Graph 1, proposal writing, menu snapshot persistence, confirmation orchestration,
and Graph 2 remain unimplemented, so the complete flow is not yet runnable.

This plan records the baseline and follow-up work for the existing Feature 4
tools `get_profile`, `search_places`, and `get_menu` behind `POST /mcp/tools`.
The other four MCP tools and the LangGraph agent itself are not changed by this
handler update.

The shared contract is the behavioral source of truth for the endpoint and all
seven tools:

- [`post-mcp-tools.md`](../contract/feature-4/post-mcp-tools.md)

The three former per-tool contract paths have been deleted; the shared contract
is the only normative contract file. The migration chain was explicitly approved
and applied to the configured shared database on 2026-12-12. Its backup/restore
status has not been verified.

## 1. Scope and invariants

This plan concerns:

- The existing `POST /mcp/tools` endpoint, which dispatches seven allowlisted
  tools; this change is focused on `get_profile`, `search_places`, and
  `get_menu`.
- `get_profile`, reading the run's frozen member set.
- `search_places`, reading the planning-eligible catalog with the six closed
  filters.
- `get_menu`, reading the persisted candidate shortlist once before confirmation;
  Graph 2 reuses the saved menu snapshot filtered by `ConfirmedSelection`.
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
- The shared endpoint accepts only the seven allowlisted `toolName` values.
  This plan changes the behavior of the existing `get_menu` operation; it does
  not add a second endpoint or duplicate dispatcher.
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
| MCP endpoint | The shared `/mcp/tools` controller dispatches all seven names. `get_profile`, `search_places`, and `get_menu` have handlers in `McpToolService`; the other four tools are also implemented. The controller checks the service secret and counts attempts. The contract requires run-owner authorization, which must be verified across the complete orchestration boundary. | Keep one controller, one `IMcpToolService`, and the shared DTO file. Do not infer end-to-end authorization from the secret check alone. |
| Planning persistence | `AgentRun` maps `candidate_pool`, `candidates`, `candidate_menu_snapshot`, and `confirmed_selection`. The additive migration was applied to the configured Supabase database; proposal and snapshot writers are not implemented. | Store the validated proposal and complete menu snapshot as separate PostgreSQL JSONB fields on the run. Do not treat `candidate_pool` (up to 50 search IDs) as the 8–12-place shortlist. |
| Catalog read | `IPlaceCatalog.ReadAsync` returns every non-deleted place with menus and photos as `PlaceCatalogRecord`; `EfPlaceCatalog` uses a `RepeatableRead` transaction and `AsSplitQuery`. | `search_places` and `get_menu` can read through this existing boundary. The published catalog is 150 places, so in-memory filtering is deliberate and measurable, not a shortcut that hides a scale problem. |
| Planning eligibility | Eligibility, opening-hours validity, and availability are shared through `PlacePlanningEligibility`; `ListPlaces` and MCP now use the same policy. | Do not add a second eligibility implementation. Keep F1 regression tests passing. |
| Transport authentication | `/mcp/tools` checks the configured service secret with a constant-time comparison. No public `POST /agent/runs`/candidate-confirmation orchestration currently connects authenticated owner context to these tools. | Verify run ownership and trusted context before any planning-data read; the service secret is not a substitute for run authorization. |
| Error handling | `ApiExceptionHandler` maps unexpected failures to a safe `500`. Controllers derive from `ApiController` and use `HandleFailure(Result)` with `CustomProblemDetails`. JSON rejects unmapped members globally. | Reuse these. Map the MCP error table to explicit results rather than broad catches. |
| Tests | `AITravelPlanner.ContractTests` uses `WebApplicationFactory`; the existing MCP tests cover the other four tools. Feature 4 profile, search, and menu tools have isolated HTTP tests using fake call accounting and fake handlers. | Keep these HTTP tests independent of database, catalog, model, and network. Catalog eligibility/parity and persistence behavior still need application-level tests with the real handlers and fake catalog. |
| PlannerAgent | `app/agent/graph.py` is a no-op placeholder; there is no implemented Graph 1 or Core MCP client/tool-log path in the current Python source. The README describes a future client placeholder, but that client file is absent. | Implement Graph 1 and its Core call/logging boundary separately. C# handler tests do not prove Python-to-Core end-to-end behavior. |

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
| 2 | After the model proposes and the server validates/persists the 8–12-place shortlist, `get_menu` retrieves that shortlist once. After confirmation, Graph 2 filters the persisted menu snapshot by the user's selection; it does not call `get_menu` again. Keep search pool, proposal, and confirmed selection as distinct state. | Keep the required string argument `place`, with `"candidate-shortlist"` as its only supported value. Do not accept an arbitrary list of IDs from the caller. Persist the proposal and verify each ID against the run's `candidate_pool`. |
| 3 | Create the required tables and review the additive migration chain; apply only with explicit database approval. | none | Approved and applied to the shared database on 2026-12-12. |
| 4 | Scope stays at the three tools and `/mcp/tools`. `POST /agent/runs` and LangGraph are not implemented. Tests use a fake run context. | none | A real planning run remains impossible end-to-end until run creation exists; this is stated, not worked around. |
| 5 | Python sends `X-MCP-Secret-Key`; Core reads `Mcp:SecretKey`, Python reads `MCP_SECRET_KEY`. Stored outside source control, never in the browser, fail closed in production. The secret authenticates the service only; Core still resolves the run and checks the owner from stored data. | none | Phase 4 filter plus a production configuration check. |
| 6 | The counter lives in `agent_runs.tool_calls` and is shared by all MCP tools for the whole run. Every attempt counts, including malformed arguments. Call 13 does not execute. No automatic retry. | none | Phase 3 atomic increment before execution. |

Consequences and remaining design questions:

- Candidate discovery now uses three tool calls: `get_profile`,
  `search_places`, and one bulk `get_menu` for the validated shortlist. With the
  current estimate of up to 9 calls in Graph 2, the run can use all 12 calls;
  there is no spare call for a retry or another search. Graph 2 must reuse the
  persisted menu snapshot filtered by `ConfirmedSelection`; Save-time validation
  checks current catalog data.
- "candidate-shortlist" preserves the published eval's required `get_menu`
  argument shape (`place` is still a string). The eval checks tool-call
  structure; it does not establish that the server stores or authorizes the
  shortlist.

Current follow-up items:

1. Verify a recoverable backup/restore point for the shared database before
   writing test data or considering rollback.
2. Configure the development source for `Mcp:SecretKey` (user-secrets or
   environment); do not write its value to `appsettings.json`.
3. Before PlannerAgent integration, project `search_places` results onto an
   explicit model-safe allowlist that excludes `ticketPriceVnd`; the server-side
   tool contract still returns that field. Keep `get_menu` after model
   generation, use it to enrich the user-facing response, and never feed its
   menu prices back into a model prompt. Add tests for both boundaries.
4. Implement a trusted writer for the validated shortlist separately from the
   raw `candidate_pool`, and persist the matching snapshot before confirmation.
5. Implement the contract's all-or-nothing behavior if a proposed place becomes
   unavailable before its menu is fetched: return `422 tool-data-not-found` for
   the whole call, with no partial result. Do not silently drop or refill places.
6. Resolve how Graph 2 selects menu item IDs without sending the menu result to
   the model. The current model-context rule forbids forwarding that result;
   deterministic item selection or a separately reviewed model-safe input
   contract is needed before implementing the end-to-end flow. Do not assume
   the model can invent item IDs.

If a later decision changes a wire behavior, update the contract first, then the
tests, then the implementation.

## 4. Delivery sequence

### Phase 0 — Baseline and gate resolution

1. Work on a dedicated implementation branch; keep code implementation separate
   from this documentation-only proposal.
2. Run the repository checks before any code change:

   ```bash
   bash scripts/check-lint.sh
   bash scripts/check-format.sh
   bash scripts/check-types.sh
   bash scripts/check-tests.sh
   ```

   Record pre-existing failures without weakening a test.
3. Confirm the settled decisions are reflected in the contracts before writing
   code, and re-read section 3. The handler exists, but the upstream writer and
   end-to-end candidate orchestration are still outstanding.
4. Inspect the current `AppDbContext`, EF configurations, model snapshot, and
   `docs/database/schema.md` side by side. Do not infer database state from the
   entity properties.

**Gate:** The handler and focused tests cover the new shortlist behavior. The
new migration was applied to the configured Supabase database on 2026-12-13;
the planning migrations preceding it were applied on 2026-12-12.

### Phase 1 — HTTP contract tests and dispatch seam

The HTTP boundary tests are in
`tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs` and
`tests/AITravelPlanner.ContractTests/Feature4McpToolsHttpContractTests.cs`.
They use `WebApplicationFactory`, fake call accounting, and fake MCP tool
handlers; they require no network, database, or model.

The full target coverage below remains the contract checklist. The HTTP tests
use fake handlers; catalog eligibility, exact snapshot reads, and persistence
semantics need application-level tests against the real handlers.

The shortlist HTTP success/error cases and nullable JSONB model-mapping cases
cover the new contract. HTTP tests use a fake service; focused `CandidateMenu`
tests exercise the real shortlist validation and menu-building logic without a
database. Tests for the prior confirmed-selection and single-ID menu modes were
changed to assert rejection under the intentionally revised contract. These
tests do not establish database-backed handler behavior or snapshot persistence.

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
   - Update the existing contract assertions for the new single supported value:
     `place: "candidate-shortlist"` returns exactly the persisted, validated
     8–12-place proposal in one call before user confirmation.
   - A missing/unvalidated proposal returns `409 candidate-proposal-not-ready`.
   - A proposal place that became ineligible fails the whole call with `422` and
     returns no partial array.
   - Any `place` value other than `"candidate-shortlist"` is rejected; `place`
     absent, empty, or not a string returns `400`.
   - The returned menu items are complete, including a valid single zero-priced
     attraction item; items are never padded or truncated.
   - Confirmation/Graph 2 tests prove the saved snapshot is filtered to
     `ConfirmedSelection` and no second `get_menu` call is made.
6. **Call accounting**
   - Twelve attempts succeed and the thirteenth returns `429` without executing.
   - A malformed attempt still consumes a call.
   - The counter is read from `agent_runs`, so a second request cannot reset it.

**Gate:** The Feature 4 HTTP contract tests pass through the controller using
fake services. They cover transport ordering, envelope/argument validation,
wire shapes, error mapping, and call accounting, but do not prove database-backed
handler behavior.

### Phase 2 — Persist the validated shortlist and menu snapshot

The current `AgentRun` maps `CandidatePool`, `Candidates`,
`CandidateMenuSnapshot`, and `ConfirmedSelection`; the
candidate-pool/selection migrations were applied to the shared database on
2026-12-12. The approved direction is PostgreSQL JSONB on the same run:
`candidates` stores the schema/reference-validated 8–12-place proposal and
`candidate_menu_snapshot` stores the complete `get_menu` result for that exact
proposal. Both are nullable until their respective data is ready. The additive
migration was applied to the configured Supabase database on 2026-12-13; other
environments must be checked separately.
Any new schema change needs separate review and explicit approval; do not apply
migrations as part of documentation work.

`candidate_pool` is the latest successful search result as a JSON array of
place IDs. The proposal and menu snapshot are separate from that pool and from
`confirmed_selection`, whose JSON object contains `selectedPlaceIds` and
`pinnedPlaceIds`. EF mappings and an additive migration source exist; do not infer
deployed schema state from them.

1. Validate the proposal against the schema, member aliases, and current
   candidate pool; persist it for the run before calling `get_menu`.
2. Read the persisted proposal in `get_menu`, retrieve all its menus, and reject
   the entire result if any place is missing or ineligible.
3. Store the complete menu snapshot and make the result available for
   confirmation only if the stored proposal still matches the one used for
   retrieval. Persist the snapshot and readiness transition atomically.
4. On confirmation, require an owner-authorized run and an available matching
   snapshot; validate selected IDs against the proposal and pinned IDs against
   the selection. Graph 2 reads only the selected snapshot entries.
5. If storage or retrieval fails, do not report the candidate result ready.
   Recovery must reload persisted state and respect tool-call limits; no implicit
   retry or restart may reset counters.

**Gate:** EF model metadata tests cover the new nullable fields. Database-backed
persistence, matching snapshots, atomic readiness, and reload after restart need
implementation and tests. The new migration requires review and explicit
approval before it can be applied.

### Phase 3 — Application layer

The existing `IMcpToolService`, controller dispatch, call registration, and
`McpToolService` contain the shared MCP boundary and all seven tool handlers.
The existing `get_menu` path is extended without another endpoint or duplicate
dispatcher.
1. Keep the existing shared `PlacePlanningEligibility` policy; do not introduce
   separate shortlist eligibility rules.
2. Persist the schema/reference-validated 8–12-place proposal separately from
   the raw `agent_runs.candidate_pool`.
3. `get_menu` supports only `"candidate-shortlist"` and reads the server-persisted
   proposal. Its former `"confirmed-selection"`/single-ID behavior was removed;
   after user confirmation, Graph 2 must
   filters the saved menu snapshot using `agent_runs.confirmed_selection`.
   Return complete item sets and fail the whole call with `422` when any
   proposal place is no longer plannable.
4. Build a model-safe projection of search results from public place fields,
   category, district, catalog tags, `priceLevel`, hours, setting, typical
   duration, and eligibility status. Exclude `ticketPriceVnd` and do not forward
   `get_menu` results to any model prompt.

**Gate:** Focused tests exercise shortlist ID validation, all-or-nothing menu
construction, stale/ineligible places, and HTTP behavior with a fake service.
Database-backed handler/persistence tests, model-context price exclusion, and
confirmation/Graph 2 snapshot filtering remain unimplemented. End-to-end behavior
remains unverified until run creation, Graph 1, and its tool-log path exist.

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
matches `toolCalls` and whose `get_menu` lines all carry the required string
`place: "candidate-shortlist"` exactly once in Graph 1; Graph 2 reuses the
persisted snapshot and does not call `get_menu` again.

### Phase 6 — Full verification

Run the repository checks from the repository root:

```bash
bash scripts/check-lint.sh
bash scripts/check-format.sh
bash scripts/check-types.sh
bash scripts/check-tests.sh
```

Then review the diff for: no secret in source or settings, no browser-reachable
`/mcp` route, no second eligibility implementation, no weakened test, no
migration applied without explicit approval, no account identifier in a tool
response or log, and no prices passed into model prompts.

**Gate:** All checks pass and every unresolved item is documented as unverified
rather than passed.

## 5. Suggested commit boundaries

1. `feat(f4): persist validated candidate shortlist` — choose and implement the
   proposal persistence boundary, with model and migration review if schema
   changes are needed.
2. `feat(f4): retrieve menus for candidate shortlist` — extend `get_menu`,
   validate the persisted proposal, and keep the result all-or-nothing.
3. `feat(agent): add Graph 1 candidate discovery` — implement model-safe place
   projection, Graph 1 sequencing, candidate response enrichment, and tool logs.
4. `test(f4): cover candidate shortlist menu flow` — cover persistence,
   authorization, stale places, price exclusion, and call-limit behavior.

Do not apply a migration or change the shared database without explicit
approval. Keep schema, handler, and graph changes separately reviewable.

## 6. Completion checklist

- [x] Decision 1: the `search_places` eligibility paragraph now requires a known
  ticket price and the Feature 1 policy.
- [ ] Decision 2 amendment: the handler fetches only the persisted shortlist and
  rejects prior menu modes. Graph 2 snapshot filtering and the proposal/snapshot
  writers remain unimplemented; retain `ConfirmedSelection` as user-choice state.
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
- [ ] No account/group identity or secret appears in tool logs or model prompts.
  `ticketPriceVnd` and menu prices are excluded from model prompts; prices may
  appear only in trusted tool results / the user-facing candidate response.
  Add an orchestration test for this privacy boundary.
- [ ] Repository checks pass; anything unverified is reported as unverified.

## 7. Out of scope

This handler update does not implement Graph 1, candidate scoring,
`POST /agent/runs`, candidate confirmation, menu snapshot persistence, or the
evaluation-format report. It also does not change the Feature 1 HTTP contracts,
the travel-time matrix, weather ingestion, or deployment.
