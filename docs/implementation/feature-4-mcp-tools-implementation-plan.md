# Feature 4 — MCP Tools Implementation Plan

Status: HTTP contract seam and tests for the profile, place-search, and menu
tools implemented; data handlers pending | Contract target: the three MCP tool
contracts | Decisions settled
on 2026-12-12; migration application status unverified.

This plan implements exactly three Feature 4 tools behind `POST /mcp/tools`:
`get_profile`, `search_places`, and `get_menu`. The other four MCP tools and the
LangGraph agent itself are out of scope.

The reviewed contracts remain the behavioral source of truth:

- [`post-mcp-tools-get-profile.md`](../contract/feature-4/post-mcp-tools-get-profile.md)
- [`post-mcp-tools-search-places.md`](../contract/feature-4/post-mcp-tools-search-places.md)
- [`post-mcp-tools-get-menu.md`](../contract/feature-4/post-mcp-tools-get-menu.md)
- [`post-mcp-tools.md`](../contract/feature-4/post-mcp-tools.md) for the shared
  envelope, transport authentication, call accounting, and error table.

This plan does not authorize applying a migration to a database.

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
- Model-visible data contains no account or group identifier, name, email,
  session token, catalog price, or budget.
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
| Planning persistence | `PlanningSession`, `PlanningMember`, and `AgentRun`, their EF configurations, and migrations are now present from the merged baseline. Whether either migration has been applied is not verified. | Reuse the merged entities and verify migration contents/application status before relying on a database. Counters remain persisted per run. |
| Catalog read | `IPlaceCatalog.ReadAsync` returns every non-deleted place with menus and photos as `PlaceCatalogRecord`; `EfPlaceCatalog` uses a `RepeatableRead` transaction and `AsSplitQuery`. | `search_places` and `get_menu` can read through this existing boundary. The published catalog is 150 places, so in-memory filtering is deliberate and measurable, not a shortcut that hides a scale problem. |
| Planning eligibility | `ListPlaces.GetEligibility` is a private method that produces reason codes for missing/invalid hours, missing/invalid ticket price, unknown indoor/outdoor, missing/invalid menu, and planning restriction. `ListPlaces.IsValidOpeningHours` and `IsAvailableDuring` are private too. | Eligibility must be extracted and shared. Copying it into the MCP tool would let the two features disagree about which places are candidates. |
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
| 2 | `get_menu` reads the run's **confirmed selection**, not the search result and not the catalog. The candidate pool and the selection are recorded on `agent_runs`. An ineligible confirmed place fails the call explicitly. | `get_menu` now takes `place: "confirmed-selection"` instead of `"all"`, adds `409 no-confirmed-selection`, and returns `422` for a stale selected place. | Phase 2 maps both columns; Phase 3 writes `candidates` and reads `confirmed_selection`. No new column is required because `docs/database/schema.md` already defines both. |
| 3 | Create the required tables and review one additive migration. Do not apply it without separate approval. | none | Phase 2, gate before Phase 3. |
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

Still needed before Phase 2 is considered reviewed:

1. Review the planning entities, configurations, model snapshot, and migrations
   already present in the merged baseline against the schema documents. Do not
   generate a duplicate migration. Applying any migration still needs separate
   explicit approval.
2. Confirmation of the development source for `Mcp:SecretKey` (user-secrets or
   environment) so no value is written to `appsettings.json`.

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

**Gate:** The Feature 4 HTTP contract tests compile and pass through the controller
using fake services; they cover transport ordering, envelope/argument validation,
wire shapes, error mapping, and call accounting. They do not prove catalog
eligibility, run persistence, or F1 eligibility parity; those require the real
application handlers and remain a Phase 3 verification gate.

### Phase 2 — Reconcile merged planning persistence

1. Review the merged `PlanningSession`, `PlanningMember`, and `AgentRun` entities
   and EF configurations against `docs/database/schema.md`, including owner/group
   foreign keys, `profile_snapshot`, `candidates`, `confirmed_selection`, and
   persisted call counters.
2. Review the merged migrations and model snapshot against
   `docs/database/feature-diagrams.md`. Do not create a duplicate migration.
3. Keep migration application status explicitly unverified until checked with
   the approved database workflow; do not apply migrations without separate
   approval.
4. Reuse the existing planning-context model tests and add only focused
   assertions for schema differences found during review.

**Gate:** The merged model and migrations are reviewed against the design and
model tests pass. No claim is made that any migration has been applied.

### Phase 3 — Application layer

1. Add `Application/Mcp/` with:
   - `McpToolRequest` / `McpToolResult` envelope types.
   - `McpArgumentReader`, a strict `JsonElement` reader that rejects unknown
     properties, wrong types, and out-of-range values before any read.
   - `IMcpRunContextReader` returning the run's owner check, frozen members,
     daily window, requested dates, and current tool-call count.
   - One handler per tool: `GetProfileTool`, `SearchPlacesTool`, `GetMenuTool`,
     each owning its own argument and result DTOs.
   - `McpToolDispatcher` selecting a handler by `toolName` and rejecting the
     other four.
2. Extract Feature 1's eligibility, opening-hours validity, and availability
   overlap into a shared `Application/Places/PlacePlanningEligibility` type, and
   make `ListPlaces` call it. This is a pure refactor: `Feature1PlacesHttpContractTests`
   must pass unchanged, which is the proof that behavior did not move.
3. Implement `search_places` as in-memory filtering over `IPlaceCatalog`, reusing
   the shared eligibility and the request's daily start time for the
   `date`-without-`time` default, and record the returned place IDs in
   `agent_runs.candidates` as the run's candidate pool.
4. Implement `get_profile` from `planning_members.profile_snapshot`, and derive
   `visitedPlaceIds` from check-ins at snapshot time. Read the snapshot only; do
   not read live account profiles.
5. Implement `get_menu` for a single ID and for `"confirmed-selection"`, reading
   the approved set from `agent_runs.confirmed_selection`, returning complete
   item sets, and failing the whole call with `422` when any selected place is no
   longer plannable.
6. Increment `agent_runs.tool_calls` atomically **before** tool execution, in the
   same transaction as the argument validation outcome, so a malformed attempt
   still consumes a call and a concurrent request cannot exceed 12.

**Gate:** Application tests cover eligibility parity, closed-schema rejection,
alias handling, pool semantics, and atomic call counting with a fake run store.

### Phase 4 — Web API endpoint and secret authentication

1. Add `McpToolsController` with `[HttpPost("/mcp/tools")]`, request/response DTOs
   under `src/WebApi/Contracts/Mcp/`, and no business logic.
2. Add `McpSecretAuthenticationFilter` (or equivalent middleware) that reads
   `Mcp:SecretKey`, compares with `CryptographicOperations.FixedTimeEquals`, and
   returns `401` before model binding when missing or wrong. Fail closed in
   production when the key is not configured.
3. Bind the envelope with the strict JSON options already registered, so unknown
   properties are rejected before the dispatcher runs.
4. Map dispatcher outcomes to the documented statuses and codes: `400`, `401`,
   `404`, `409`, `422`, `429`, `503`, `500`, with RFC 9457 bodies from
   `CustomProblemDetails` and `Cache-Control: no-store` on every response.
5. Log the tool name, validated arguments, outcome, sequence, and duration
   against the run. Never log the secret, the owner identifier, or member names.
6. Add `Mcp:SecretKey` to the documented configuration surface without a value,
   and to the deployment documentation as a required secret.

**Gate:** All Phase 1 tests pass through the real pipeline, including exact
status, media type, and no-store assertions.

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
2. `feat(f4): add planning session and run persistence` — entities, EF
   configuration, model tests, and one reviewed migration that is not applied.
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
- [ ] Phase 2: the migration is generated, reviewed, and unapplied.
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
