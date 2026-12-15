# AI-LOG — Feature specifications

## 2026-12-15 — Build the agent CLI and commit one run over the dev set

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA3 criterion 5 (F11): one command from a data folder
  and a requests file to `plans.jsonl` and `tool-log.jsonl`.
- **Branch:** `feature/pa3-save-validator-cli` (created from `main`).
- **Task given:** Finish what is left of PA3 on a new branch. The user chose a
  deterministic committed run over a live Gemini run, because a live run needs
  paid credentials and spend approval.
- **Sources read:** `knowledge/travel-eval/README.md` and `eval.mjs`,
  `dev-set/README.md`, `atp-data-export/*`, the Graph 2 contracts and limits,
  `docs/Specs/feature-11-agent-cli-and-evaluation-gate.md`.
- **How we found the problem:** There was no CLI entry point at all: the agent
  only ran as a RabbitMQ worker against a live Core.
- **What the assistant produced:** `app/cli/`: `data_source.py` reads the
  published files and handles carry-over hours; `tools.py` implements the
  seven tool names over files and the V1-V5 check; `planner.py` builds a
  deterministic itinerary within the lowest cap and the group total;
  `main.py` does preflight (new output folder, data, requests, weather in the
  forecast window) then writes honest plans and a tool log. `tests/test_cli.py`
  covers preflight failures, rain at 60/above 60/missing, a midday break,
  carry-over hours, the lowest cap and the shared limits.
- **Changed:** `src/PlannerAgent/app/cli/`, `src/PlannerAgent/tests/test_cli.py`,
  and the committed run in `runs/pa3/` (published data, frozen weather, dev
  requests, output and eval report, unchanged `eval.mjs`).
- **Rejected:** Wiring the CLI to Gemini for this run was rejected by the user
  because it spends money and needs approval. The `fixtures/` data was not
  used: the eval README says a PASS there says nothing about the real agent.
- **Validation:** `pytest` 67 passed, 1 skipped; ruff check and format passed;
  `node eval.mjs` on the committed run prints PASS.
- **Limitations:** The run is not a live-model run, so it does not measure
  model quality. The dev forecast never exceeds 60% rain, so the run does not
  exercise the rain refusal; the unit tests do, with a fixed weather file.
- **Evidence:** `src/PlannerAgent/app/cli/main.py`, `runs/pa3/dev-run/`.
- **Suggested commit:** `feat(f11): add the agent CLI with file data, limits and a tool log`.

## 2026-12-15 — Add backend Save with the private draft around it

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA3 criteria 3 and 4 (F5/F6): both confirmations, the
  backend validator on Save, and privacy before Save.
- **Branch:** `feature/pa3-save-validator-cli`.
- **Task given:** The user confirmed that only Save needs a second user
  confirmation (the draft does not), and chose to have the migration written
  in this branch but not run against any database.
- **Sources read:** `docs/Specs/feature-5-...md`,
  `feature-6-backend-validator.md`, `feature-11-...md`,
  `docs/contract/feature-4/graph2-draft-handoff.md`, `docs/database/schema.md`,
  `McpToolService.cs`, `Graph1RunAccess.cs`, `Graph1PostgresFixture.cs`.
- **How we found the problem:** The review page was read-only, Save had no
  endpoint, and the draft only existed as a Cloudinary asset, so another member
  could not be proven unable to read it through the API.
- **What the assistant produced:** `ScheduleValidator` (pure V1-V5 with the MCP
  rule codes), `ScheduleSave` (owner-only, membership checked, idempotent by
  `Idempotency-Key`, exact-persisted-revision guard, 201 first save and 200
  retry), `ScheduleDraftStore` (owner-only draft read/edit as a new immutable
  revision), `Graph2DraftHandoff` (private first revision, never publishes),
  the two controllers, the schedule entities and configuration, and the
  `AddSchedules` migration. The Review page now edits stop times and saves.
- **Changed:** `src/Application/Schedules/`, `src/Domain/Entities/Schedule.cs`,
  `src/Infrastructure/Schedules/`, `src/WebApi/Controllers/SchedulesController.cs`,
  `ScheduleDraftsController.cs`, `Graph1InternalController.cs`,
  `Graph1RunsController.cs`, `src/WebFrontend/src/pages/ReviewPlanPage.tsx`,
  `src/WebFrontend/src/apis/itinerary.ts`, the migration and the tests.
- **Rejected:** Validating the client body against current catalog data instead
  of the persisted revision was rejected: F6 requires the exact persisted
  revision. Reading the catalog inside a ReadCommitted transaction was rejected
  after it threw "A consistent transaction is required for catalog reads"; the
  catalog is now read before the transaction. A Cloudinary-only draft was kept
  for the read view but not accepted as the privacy boundary.
- **Validation:** `dotnet build -c Release` succeeded (Debug is blocked by a
  running WebApi process holding its DLLs); the full .NET suite passed 382
  tests with 2 pre-existing skips, including Save tests on containerised
  PostgreSQL; `tsc -b` passed; `npm run lint` passed with one pre-existing
  Fast Refresh warning.
- **Limitations:** The migration has not been applied to any database, so Save
  is not yet available on a deployed database; running it needs approval.
- **Evidence:** `src/Application/Schedules/ScheduleValidator.cs`,
  `src/Infrastructure/Schedules/ScheduleSave.cs`,
  `tests/AITravelPlanner.ContractTests/ScheduleSaveHttpContractTests.cs`.
- **Suggested commit:** `feat(f6): validate and save a schedule, with the private draft around it`.

## 2026-12-15 — Make Save's persisted-revision guard compare content by value

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA3 criteria 3 and 4 (F5/F6): Save must accept exactly the
  persisted revision and still reject anything else.
- **Branch:** `feature/pa3-save-validator-cli`.
- **Task given:** Finish PA3, make the suite green honestly, then commit, push and
  tag `pa3`.
- **How we found the problem:** Three Save contract tests failed on
  PostgreSQL with 409 `draft-changed` even though the request body came from the
  stored revision. A plain `SequenceEqual` on `SaveDay` records compares their
  `Stops`/`Items` lists by reference, so two revisions with identical JSON were
  never equal. The 422 test also edited only the stop time while keeping the
  original place, so Save correctly answered 409 before validation.
- **What the assistant produced:** a value comparer for `SaveDay`/`SaveStop` in
  `ScheduleSave` (and a 409 `revision-conflict` instead of a crash when the
  submitted revision row is missing), and the 422 test now persists its edited
  stop as revision 1 and uses the same web JSON options as the API.
- **Changed:** `src/Infrastructure/Schedules/ScheduleSave.cs`,
  `tests/AITravelPlanner.ContractTests/ScheduleSaveHttpContractTests.cs`.
- **Rejected:** Removing the persisted-revision guard was rejected: it is the
  F6 rule. Editing the test to expect 409 was rejected too; the test names 422
  and rule names, and the invalid stop has to reach the validator.
- **Validation:** `bash scripts/check-tests.sh` passed: 382 .NET tests (2
  pre-existing skips); `bash scripts/check-lint.sh` and
  `bash scripts/check-format.sh` passed.
- **Limitations:** The migration still has not been applied to any database.
- **Evidence:** `src/Infrastructure/Schedules/ScheduleSave.cs`,
  `tests/AITravelPlanner.ContractTests/ScheduleSaveHttpContractTests.cs`.
- **Suggested commit:** `fix(f6): compare the saved revision by value before validating`.

## 2026-12-15 — Keep 8-12 Graph 1 candidates by score with a diversity tie-break

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** Feature 4 Graph 1 candidate selection.
- **Branch:** `docs/graph1-candidate-diversity`.
- **Task given:** The user agreed that score order is authoritative and asked
  whether the model could return 8-12 directly. Implement the decision:
  the model scores up to 20 places, the backend keeps 8-12.
- **Sources read:** `src/PlannerAgent/app/agent/graph1_runtime.py`,
  `src/Infrastructure/Mcp/McpToolService.cs`,
  `src/Application/Graph1/Graph1ProposalValidator.cs`,
  `docs/contract/feature-4/graph1-candidates.md`, `atp-data-export/places.json`,
  and `src/PlannerAgent/tests/test_graph1_runtime.py`.
- **How we found the problem:** The model was forced to exactly 8 candidates
  by prose and schema, and `search_places` returned a source-ID prefix whose
  first twelve rows are all museums (the dataset groups categories by ID).
- **What the assistant produced:** In PlannerAgent, `propose` now asks for up
  to 20 scored places (schema `maxItems` 20); `rank_candidates` keeps the top
  8-12 by summed score, breaking equal-score ties for distinct
  category/district with stable `placeId` order; `build_day_framework`
  deterministically spreads the shortlist over the trip dates; and
  `select_final_proposal` combines them before the proposal is sent to Core.
  In Core, `RepresentativePlaces.Select` interleaves the eligible pool by
  category/district/setting before the 50-place cap instead of taking an ID
  prefix.
- **Changed:** `src/PlannerAgent/app/agent/graph1_runtime.py`,
  `src/PlannerAgent/tests/test_graph1_runtime.py`,
  `src/Infrastructure/Mcp/McpToolService.cs`,
  `src/Infrastructure/Places/RepresentativePlaces.cs` (new),
  `tests/AITravelPlanner.ContractTests/RepresentativePlacesTests.cs` (new), and
  `docs/contract/feature-4/graph1-candidates.md`.
- **Rejected:** No change to Graph 2 or `ItinerarySchedule`; no database
  migration was applied. Directly letting the model return 8-12 was rejected
  because it leaves no pool for a deterministic top-down selection. A hard
  diversity filter was rejected because a uniform catalog must still fill the
  shortlist.
- **Validation:** PlannerAgent suite 51 passed, 1 skipped; .NET contract suite
  363 passed, 2 skipped; `dotnet format --verify-no-changes` and
  `scripts/check-lint.sh` passed (one pre-existing frontend Fast Refresh
  warning). The Debug build failed only because a running WebApi process held
  its DLLs, so Release was used.
- **Evidence:** `src/PlannerAgent/app/agent/graph1_runtime.py`,
  `src/Infrastructure/Places/RepresentativePlaces.cs`.
- **Suggested commit:** `feat(f4): rank Graph 1 candidates by score with a diversity tie-break`.
- **Led to rules-file line:** none.

## 2026-12-15 — Record Graph 1 candidate count and diversity decisions

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** Feature 4 Graph 1 candidate contract documentation.
- **Branch:** `docs/graph1-candidate-diversity`.
- **Task given:** After investigating why Graph 1 always proposes exactly 8
  places and why equal-scoring candidates are all museums, record the decision
  in the contract and create a branch for it.
- **Sources read:** `src/PlannerAgent/app/agent/graph1_runtime.py`,
  `src/Infrastructure/Mcp/McpToolService.cs`,
  `src/Application/Graph1/Graph1ProposalValidator.cs`,
  `docs/contract/feature-4/graph1-candidates.md`, and
  `atp-data-export/places.json`.
- **How we found the problem:** The proposal prose says "Choose exactly 8" and
  `proposal_schema` sets `minItems`/`maxItems` to 8, while Core accepts 8-12.
  `search_places` orders by `SourcePlaceId` and takes 50; the dataset groups
  places by category in ID order (`p001`-`p012` are museums), so the model sees
  twelve museums first and equal-score selection returns only museums.
- **What the assistant produced:** Added a "Candidate count and diversity"
  section to the Graph 1 candidate contract: the count is 8-12 (prefer 12),
  ties are broken by content diversity (category, district, indoor/outdoor,
  menu item kinds) with deterministic stable tie-breakers, and the 50-place cap
  must be representative (round-robin grouping) rather than an ID prefix.
- **Changed:** `docs/contract/feature-4/graph1-candidates.md` only.
- **Rejected:** No code was changed, no database migration was applied, and
  Graph 2 and its schema were not touched. Sending all 150 places was not
  adopted; the 50-place cap is kept with a representativeness rule.
- **Validation:** Documentation-only change; no build or test suite was run.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`.
- **Suggested commit:** `docs(f4): require 8-12 diverse Graph 1 candidates`.
- **Led to rules-file line:** none.

## 2026-12-15 — Resolve the Graph 2 draft handoff contract decisions

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** Feature 4 contract documentation for the internal Graph 2
  draft handoff (`POST /internal/agent/runs/{runId}/itinerary-drafts`).
- **Task given:** After explaining the three open contract questions and why the
  endpoint uses `POST`, record the proposed answers in the contract and write
  this AI log entry with a commit name.
- **Sources read:** `docs/contract/feature-4/graph2-draft-handoff.md`,
  `docs/contract/feature-4/graph1-internal-operations.md` (context), and the
  Graph 2 closed schema `ItinerarySchedule` in
  `src/PlannerAgent/app/agent/SchedulingGraph/contracts.py`.
- **What the assistant produced:** Replaced the "Open questions" section of the
  handoff contract with "Resolved decisions": the first accepted draft creates
  the schedule immediately; counters are stored monotonically as
  `max(stored, payload)` until Core's active-time ledger becomes authoritative;
  superseded private revisions are retained while the run is active and may be
  pruned after a terminal run under a retention window, never deleting the
  revision referenced by `saved_revision`. Added a "Why the handoff is `POST`"
  section explaining collection-create semantics, server-assigned revision,
  closed document body, content-hash retry, and server-decides outcome.
- **Changed:** `docs/contract/feature-4/graph2-draft-handoff.md` only.
- **Rejected:** No change to Graph 2 code or its schema; the contract keeps
  reusing `ItinerarySchedule` from `contracts.py`. No implementation was
  written.
- **Validation:** Documentation-only change; no build or test suite was run.
- **Evidence:** `docs/contract/feature-4/graph2-draft-handoff.md` and
  `src/PlannerAgent/app/agent/SchedulingGraph/contracts.py`.
- **Suggested commit:** `docs(f4): resolve Graph 2 draft handoff contract decisions`.
- **Led to rules-file line:** none.

## 2026-12-15 — Upgrade the AI planning and Review your plan interfaces

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA3 frontend for the two-stage planning flow (Graph 1
  candidate confirmation, Graph 2 itinerary draft review).
- **Branch:** `feature/pa3-planning-review-ui` (created from `main`).
- **Task given:** Before wiring the draft handoff, upgrade two UI prototypes
  (`f4_ai_planning_workflow` and `f5_review_your_plan`): the planning page must
  let the user pick the group, and candidate selection must happen inside that
  page; add a Review your plan page that displays the draft when Core receives
  it.
- **Sources read:** The two HTML prototypes, `Graph1Page.tsx`, `graph1.ts`,
  `groups.ts`, `Graph1RunsController.cs`, `PlacesHeader.tsx`, `App.tsx`, and
  `graph1.css`.
- **What the assistant produced:** The AI planning page now lists every group
  with a "select group for this plan" dropdown (persisting the choice as the
  active group via `PUT /me/active-group`), a read-only budget context card, a
  six-stage workflow stepper, and a right-hand column that runs candidate
  discovery and the shared candidate-review gate (retain/pin/confirm) inline.
  A new `/plan/:runId/review` page renders the private itinerary draft
  day-by-day with per-stop cost, spending summary, and validation issues. A new
  `apis/itinerary.ts` client reads `/agent/runs/{runId}/itinerary-draft` and
  treats 404 as "draft not ready", polling every 4 s while the run is
  `candidates_confirmed`.
- **Changed:** `src/WebFrontend/src/pages/AIPlanningPage.tsx` (renamed from
  `Graph1Page.tsx`, now exports only `AIPlanningPage`; the old `Graph1RunPage`
  was folded into a `RunPanel` inside the setup page),
  `src/WebFrontend/src/pages/ReviewPlanPage.tsx` (new),
  `src/WebFrontend/src/apis/itinerary.ts` (new), `src/WebFrontend/src/App.tsx`
  (routes `/plan/:runId` and `/plan/:runId/review`), and
  `src/WebFrontend/src/pages/planning.css` (renamed from `graph1.css`;
  stepper, context card, tags, summary strip, itinerary days/stops,
  validation lists).
- **Follow-up (same day):** Fixed the overlapping layout: the planning grid is
  now `minmax(320px, 400px) minmax(0, 1fr)` so the setup form can no longer
  outgrow the candidate column; candidate cards use
  `repeat(auto-fill, minmax(260px, 1fr))` with `min-width: 0` and
  `overflow-wrap: anywhere`; the review heading wraps its action group. Page
  files were renamed from Graph-numbered names to functional names
  (`Graph1Page.tsx` → `AIPlanningPage.tsx`, `graph1.css` → `planning.css`).
- **Rejected:** The standalone `/plan/:runId` run page was removed in favour of
  the inline column. No backend endpoint was added, so the review page shows a
  "being built" state until Core exposes the draft read endpoint. No HTML
  prototype file was modified.
- **Validation:** `npm run lint` passed (only the pre-existing
  `PrototypeStateContext.tsx` Fast Refresh warning), `tsc -b` passed, and
  `npm run build` produced a successful production bundle.
- **Limitations:** The review page depends on
  `GET /agent/runs/{runId}/itinerary-draft`, which does not exist in the WebApi
  yet; until it is implemented the page polls and shows the waiting state.
  Editing, saving, and sharing the draft are not implemented in the UI.
- **Evidence:** `src/WebFrontend/src/pages/Graph1Page.tsx`,
  `src/WebFrontend/src/pages/ReviewPlanPage.tsx`,
  `src/WebFrontend/src/apis/itinerary.ts`, `src/WebFrontend/src/App.tsx`, and
  `src/WebFrontend/src/pages/graph1.css`.
- **Suggested commits:** `feat(f4): move candidate review into the AI planning page`
  and `feat(f5): add review your plan page for the itinerary draft`.
- **Led to rules-file line:** none.

## 2026-12-12 — Implement Feature 4 profile, search, and menu handlers

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 Core MCP implementation after the HTTP
  contract-test phase.
- **Task given:** Read the teammate's four existing MCP implementations and
  implement `get_profile`, `search_places`, and `get_menu` in the same service
  structure.
- **Sources read:** `McpToolService`, the shared MCP contracts/controller,
  Feature 4 tool contracts and implementation plan, planning entities and
  migrations, `IPlaceCatalog`, and Feature 1's place eligibility logic.
- **What the assistant produced:** Implemented the three methods and their
  related helpers inside the existing `McpToolService.cs`. Extracted the
  eligibility/menu/opening-hours rules into `PlacePlanningEligibility` so F1
  and MCP use one definition.
- **Changed:** `get_profile` reads only frozen profile snapshots; `search_places`
  applies published filters, HCMC-local availability and the shared eligibility
  policy, then stores returned IDs in `agent_runs.candidate_pool`; `get_menu`
  reads a single confirmed place or the complete confirmed selection and fails
  without a partial result. Added `CandidatePool` and `ConfirmedSelection` JSONB
  mappings and the additive `AddMcpCandidatePool` migration. Updated schema and
  implementation-plan documentation.
- **Rejected:** No database migration was applied. No run-creation or
  candidate-confirmation endpoint, PlannerAgent client, or data-handler
  integration test against PostgreSQL was added.
- **Validation:** Final focused eligibility tests passed (3/3), including the
  latest supported date edge case. Repository tests passed: 210 contract tests
  and 4 architecture tests. Format, types, and lint checks also passed;
  frontend lint retains its existing Fast Refresh warning.
- **Limitations:** Existing HTTP MCP tests use a fake service and do not execute
  the new database-backed handlers. Run creation and confirmation are not
  implemented, so profile snapshots and confirmed selections must currently be
  populated by an external/approved workflow. The Feature 4 R5 price-visibility
  rule conflicts with the MCP response contracts and remains to be resolved
  before PlannerAgent integration.
- **Evidence:** `src/Infrastructure/Mcp/McpToolService.cs`,
  `src/Application/Places/PlacePlanningEligibility.cs`,
  `src/Domain/Entities/AgentRun.cs`,
  `src/Infrastructure/Persistence/Migrations/20261212135547_AddMcpCandidatePool.cs`,
  `tests/AITravelPlanner.ContractTests/PlacePlanningEligibilityTests.cs`,
  `docs/database/schema.md`, and
  `docs/implementation/feature-4-mcp-tools-implementation-plan.md`.
- **Suggested commits:** `feat(f4): add MCP candidate-pool persistence` and
  `feat(f4): implement profile, search, and menu MCP tools`.
- **Led to rules-file line:** none.

## 2026-12-13 — Align candidate menu retrieval with the shortlist

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Update the Graph 1/F4 documentation so `get_menu` retrieves
  menus only for the agent's validated shortlist before candidate confirmation;
  update the local Vietnamese Graph 1 reading notes, identify remaining code
  gaps, and suggest a commit message.
- **Branch:** `docs/graph1-shortlist-menu-contract`.
- **Decisions recorded:** Persist and validate the 8–12-place shortlist before
  calling `get_menu` with `place: "candidate-shortlist"`. Return the complete
  menu data only in the user-facing candidate response; do not send it to a
  model prompt. If any proposed place is missing/ineligible, fail the whole
  request with `422 tool-data-not-found`. Keep the published `place` string
  argument shape.
- **Additional privacy boundary:** `search_places` still returns
  `ticketPriceVnd` on its server-side wire response. The orchestrator must
  project place data onto an explicit model-safe allowlist and exclude
  `ticketPriceVnd` and menu prices.
- **Changed:** F4 specification, LangGraph flow, shared MCP contract,
  implementation plan, and local Vietnamese files under `knowledge/graph1/`.
  No application code, tests, database, or migrations were changed.
- **Code gaps recorded:** `AgentRun` has no candidate-proposal mapping separate
  from the raw `candidate_pool`; `GetMenuCoreAsync` does not accept
  `"candidate-shortlist"`; Graph 1 and its Core client/tool-log path are not
  implemented; run-owner authorization must be verified across the complete
  orchestration boundary. Graph 1's three calls plus up to nine Graph 2 calls
  use the full 12-call budget. The team must decide whether Graph 2 reuses the
  menu snapshot or re-fetches menus after user confirmation.
- **Validation:** `git diff --check` passed. Documentation-only change; no
  repository build or test suite was run. No database was contacted.
- **Suggested commit:** `docs(f4): align candidate menu retrieval with shortlist flow`.
- **Knowledge note:** Files under `knowledge/` are ignored by Git and remain
  local to the workspace unless handled separately.
- **Led to rules-file line:** none.

## 2026-12-12 — Consolidate Feature 4 MCP contracts and service

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 MCP application structure cleanup after
  introducing the Graph 1 HTTP contract seam.
- **Task given:** Refactor the MCP files to avoid a separate Graph 1 service and
  contract naming scheme, consolidating them with the existing MCP application
  contracts.
- **Sources read:** Existing `IMcpToolService`, `McpContracts`, the Graph 1
  service/DTO files, MCP controller, infrastructure implementation, and both
  MCP HTTP contract test files.
- **What the assistant produced:** One shared `IMcpToolService` now declares all
  seven tool operations and call registration. Graph 1 and Graph 2 request/result
  records are consolidated into `McpToolContracts.cs`; controller and test
  fakes use the same service boundary.
- **Changed:** Removed the Graph1-specific application interface and DTO file,
  renamed the shared DTO file to `McpToolContracts.cs`, updated controller and
  test doubles, and added explicit `501 tool-not-implemented` service results
  for the three Graph 1 operations until their data handlers are implemented.
  Removed the empty, unused `IMcpRunContextReader.cs` placeholder. Updated the
  implementation plan to reflect the consolidated structure.
- **Rejected:** No `Graph1/` directory, separate public Graph1 service
  abstraction, duplicate DTO file, catalog/profile/menu implementation,
  migration application, commit, or push was added.
- **How we found the problem:** MCP tools share one endpoint and run-scoped
  accounting, but the prior test seam introduced a second interface and a
  `Graph1`-named DTO file beside the shared MCP service/contracts. Consolidating
  the boundary reduces naming and injection duplication while keeping the
  current not-implemented behavior explicit.
- **Validation:** Both MCP HTTP test classes passed (45/45 total). Repository
  lint, format, and type checks passed; the full suite passed with 207 contract
  tests and 4 architecture tests. Lint retains the existing
  `PrototypeStateContext.tsx` Fast Refresh warning. No database or migration
  operation was performed.
- **Evidence:** `src/Application/Mcp/IMcpToolService.cs`,
  `src/Application/Mcp/McpToolContracts.cs`,
  `src/WebApi/Controllers/McpToolsController.cs`,
  `src/Infrastructure/Mcp/McpToolService.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4McpToolsHttpContractTests.cs`,
  and `docs/implementation/feature-4-mcp-tools-implementation-plan.md`.
- **Suggested commit:** `refactor(f4): consolidate MCP tool contracts and service`.
- **Led to rules-file line:** none.

## 2026-12-12 — Add Feature 4 Graph 1 HTTP contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature 4 Graph 1 `get_profile`, `search_places`, and
  `get_menu` HTTP contract-test phase.
- **Task given:** Continue from the approved Graph 1 implementation plan, write
  the contract tests before implementing the three tools' data handlers, record
  the work in this PA3 AI log, and suggest a commit message.
- **Sources read:** The approved
  `docs/implementation/feature-4-mcp-tools-implementation-plan.md`, the
  shared MCP contract and the three individual Graph 1 tool contracts; the
  merged `/mcp/tools` controller, four Graph 2 service methods, existing MCP
  tests, planning entities, and contract-test host patterns.
- **What the assistant produced:** Added an injectable Graph 1 application
  service contract and DTOs, controller dispatch and closed-schema argument
  parsing for the three Graph 1 tool requests, and isolated HTTP tests using
  fake services. Added stable `code` properties to MCP Problem Details and
  updated the implementation plan to distinguish the completed HTTP boundary
  from the still-pending catalog/run-context handlers and to account for the
  merged planning persistence.
- **Changed:** Added contract coverage for secret-before-run lookup, run-not-found
  privacy, profile group/alias shapes and identity omission, search filters and
  invalid arguments, empty search results, single/bulk menu response shape,
  confirmed-selection errors, stable Problem Details codes, no-store responses,
  unknown tools, malformed-attempt accounting, and rejection of tool call 13.
  The controller preserves an explicit `501` when no Graph 1 handler is
  registered. The service contracts are test seams only; no Graph 1 catalog or
  profile data handler was implemented.
- **Rejected:** No database query/catalog eligibility implementation, F1
  eligibility parity claim, run-creation endpoint, Python client, LangGraph
  orchestration, real model call, migration application, deployment, commit, or
  push was performed. No test was weakened. Existing untracked work was left
  untouched.
- **How we found the problem:** The merged baseline already had the shared MCP
  controller and the four Graph 2 tools, while Graph 1 requests returned
  `501` and the controller had no injectable Graph 1 service contract. An
  initial full test run exposed existing assertions that expected this
  unregistered-tool `501`; dispatch was adjusted to retain that behavior until
  a handler is registered. Added the minimum application seam and HTTP dispatch
  needed to exercise the wire contract without a database, catalog, model, or
  network. A passing fake-handler test does not establish real eligibility or
  persistence behavior.
- **Validation:** Targeted Graph 1 HTTP contract tests passed (35/35).
  `scripts/check-lint.sh`, `scripts/check-format.sh`, `scripts/check-types.sh`,
  and `scripts/check-tests.sh` passed. The full suite reported 207 contract
  tests and 4 architecture tests passing. Lint reports the existing
  `PrototypeStateContext.tsx` Fast Refresh warning. Catalog eligibility,
  F1-parity, persistence integration, and real Graph 1 handler tests remain
  unverified.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4McpToolsHttpContractTests.cs`,
  `src/Application/Mcp/IMcpGraph1ToolService.cs`,
  `src/Application/Mcp/McpGraph1Contracts.cs`,
  `src/WebApi/Controllers/McpToolsController.cs`, and
  `docs/implementation/feature-4-mcp-tools-implementation-plan.md`.
- **Suggested commit:** `test(f4): add Graph 1 MCP HTTP contract coverage`.
- **Led to rules-file line:** none.

## 2026-12-05 — Architecture document and requested specification removals

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Architecture documentation and recording requested removals.
- **Task given:** “Design architecture me my project. and write into file md.” Follow-up: record this prompt and the changed/rejected items based on the user's removals, then rearrange `docs/ARCHITECTURE.md`.
- **Sources read:** `README.md`, `AGENTS.md`, `AITravelPlanner.sln`, current WebApi startup and Places flow, project files and architecture tests, current architecture document, and related F4–F7 specifications.
- **What the assistant produced:** Created an initial architecture draft in `docs/ARCHITECTURE.md`. The retained version covers the system context, project layers, trust boundaries, planning and Save flows, persistence, security, CI, and deployment.
- **Changed:** Reorganized the remaining architecture sections into a continuous numbered sequence after the user removed sections from the initial draft. Recorded that the user requested removal of the F4 candidate-confirmation endpoint and related behavior.
- **Rejected:** Sections absent from the current architecture draft were not restored: the separate current-implementation walkthrough, target feature-module inventory, CLI/evaluation architecture, testing architecture, architecture-decision list, and unresolved-question list. No reason for omitting these sections was inferred. The attempted cross-spec removals in F4–F7 were undone; those specs currently retain candidate-confirmation behavior, so no such removal is claimed as applied.
- **How we found the problem:** Compared the current architecture headings and contents with the earlier draft, inspected the project structure and current implementation, and checked the current F4–F7 references. Documentation only; no code, tests, migrations, or runtime configuration were changed.
- **Evidence:** `docs/ARCHITECTURE.md`, `docs/Specs/feature-4-agent-through-seven-tools.md`, `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/Specs/feature-6-backend-validator.md`, and `docs/Specs/feature-7-manual-planning.md`.
- **Led to rules-file line:** none.

## 2026-12-10 - Write Feature 3 HTTP contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Test-first HTTP contract coverage for Feature 3 groups,
  invitations, and budgets.
- **Task given:** Read the reviewed F3 specification, API contracts, and
  implementation plan, then add contract tests before implementing F3.
- **Sources read:** The F3 specification, shared F3 API conventions, all 11
  endpoint contracts, the F3 implementation plan, existing authentication
  contract tests, and the existing `WebApplicationFactory` test-host pattern.
- **Human decision recorded:** Use fake application ports and a fake
  `IAuthService` for deterministic HTTP tests. Keep PostgreSQL-specific
  concurrency and transaction tests deferred until an isolated database
  strategy is approved.
- **What the assistant produced:** Added 24 HTTP contract cases covering
  authentication precedence for all protected routes, CSRF and Origin checks
  for mutations, public invitation preview, invalid token format, malformed
  JSON, unknown body properties and query parameters, nondisclosing unknown
  invitation errors, and expected Problem Details/no-store response behavior.
- **Changed:** Added
  `tests/AITravelPlanner.ContractTests/Feature3GroupsHttpContractTests.cs`.
- **Rejected:** No F3 controller, application service, persistence entity,
  database migration, live database, deployment, or production credential was
  introduced.
- **Not changed:** No F3 implementation was added. The 24 tests are expected
  to fail with `404` until the routes exist. No commit, push, or PR was created.
- **Validation:** The test project compiled after adding the required
  `System.Net.Http.Json` import. The targeted F3 test run reported 24 failed,
  0 passed, and 24 total; every failure is the expected missing-route `404`,
  not a test-compilation failure. `git diff --check` passed.
- **Evidence:** `Feature3GroupsHttpContractTests.cs`, the F3 specification,
  the F3 shared/endpoint contracts, and the F3 implementation plan.
- **Led to rules-file line:** none.

## 2026-12-10 - Narrow Feature 3 implementation scope

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Scope correction for the Feature 3 implementation plan
  and test-first work.
- **Task given:** Remove cross-feature planning integration from the current
  F3 implementation scope and keep the work focused on groups, invitations,
  budgets, active selection, and their API/UI behavior.
- **Sources read:** The F3 specification, F3 API contracts, the F3
  implementation plan, and the existing F3 HTTP contract tests.
- **Human decision recorded:** F4/F7/F6 integration is deferred until those
  features have runtime implementations. F3 should complete its core
  group-management behavior without creating fake planning integration or
  claiming readiness/context validation has been verified across those
  features.
- **What the assistant produced:** Removed F4/F7/F6 integration from the F3
  delivery phases, scope invariants, application-test requirements,
  completion checklist, and commit boundaries. Retained a future-facing
  statement that F3 can expose trusted group/budget context for later reuse.
- **Changed:** Updated
  `docs/implementation/feature-3-groups-implementation-plan.md`. The existing
  F3 contract tests were not changed because they already cover the core F3
  HTTP contracts and contain no planning-integration assertions.
- **Rejected:** No fake F4/F7/F6 runtime behavior, planning-session creation,
  `budget-not-configured` enforcement, or `planning-context-changed`
  validation was added to F3.
- **Not changed:** F3 API contracts and the 24 test cases remain unchanged.
  No implementation, migration, database change, commit, push, or PR was
  created.
- **Validation:** `git diff --check` passed. The scope correction is
  documentation-only; no tests were rerun because the test file did not change.
- **Evidence:** The revised F3 implementation plan and the existing F3
  specification/contracts/test suite.
- **Led to rules-file line:** none.

## 2026-12-10 - Implement Feature 3 persistence phase

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Phase 2 domain and EF persistence for Feature 3.
- **Task given:** Add the F3 persistence model, constraints, indexes,
  session active-group relationship, model tests, and an additive migration
  without applying it automatically.
- **Sources read:** The F3 specification/contracts, the revised F3
  implementation plan, the consolidated database schema, the current
  `AppDbContext`, existing entity/configuration conventions, and the initial
  EF migration/model snapshot.
- **Human decision recorded:** Keep F3 persistence independent from F4/F7/F6
  runtime integration. Generate and review the migration, but apply it only
  after explicit database approval.
- **What the assistant produced:** Added `TravelGroup`,
  `GroupMembership`, `GroupInvitation`, and `GroupMutationReceipt`; EF
  configurations and DbSets; restrictive `sessions.active_group_id` foreign
  key behavior; check constraints for budget/revision values; unique token
  hash and active-invitation indexes; the scoped idempotency receipt unique
  index; two EF model tests; and the additive
  `20261210071647_Feature3GroupsInvitationsBudgets` migration.
- **Changed:** Added the F3 entities/configurations/migration and model tests,
  updated `AppDbContext`, `SessionConfiguration`, and the EF model snapshot.
  Restored `UserSecretsId` in the Web API project so EF can load the locally
  configured database connection string for migration operations.
- **Rejected:** No F4/F7/F6 planning persistence or fake integration was added.
  No migration was applied as part of implementation; database application
  occurred separately after explicit approval.
- **Not changed:** No API endpoint or application service was implemented in
  this phase. No plaintext invitation token is stored by the model. No commit,
  push, or PR was created.
- **Validation:** Two F3 persistence model tests passed. The full .NET suite
  reported 4 architecture tests and 134 other contract tests passing; the 24
  F3 HTTP tests remained the expected red tests because routes are not
  implemented. The Release solution build succeeded with 0 errors. EF reported
  no pending model changes. Migration SQL contained only additive table/index/
  constraint/FK/history statements and no DROP/UPDATE/DELETE operations.
- **Evidence:** The F3 entities/configurations, `Feature3PersistenceModelTests`,
  `AppDbContextModelSnapshot`, the generated F3 migration and reviewed SQL,
  and the F3 schema/contracts.
- **Led to rules-file line:** none.

## 2026-12-10 - Implement Feature 3 application phase

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Phase 3 application contracts, use cases,
  idempotency, and group-budget rules for Feature 3.
- **Task given:** Implement the 11 F3 operations behind an application
  service port, using the Phase 2 EF model and preserving the reviewed
  contract semantics.
- **Sources read:** The F3 specification/contracts, revised implementation
  plan, existing authentication/session boundary, Phase 2 EF entities and
  mappings, and the repository's application/infrastructure conventions.
- **Human decision recorded:** Keep F4/F7/F6 integration deferred. Use an
  `IGroupService` application port with an EF-backed Infrastructure
  implementation so the HTTP phase can replace the port with deterministic
  test fakes without introducing a database dependency.
- **What the assistant produced:** Added F3 application DTO/result types and
  `IGroupService`; implemented all 11 operations in `GroupService`; added
  session/account validation, active-group clearing, creator/member
  authorization, revision/no-op behavior, 0–1 billion VND validation,
  readiness/minimum-cap derivation, invitation token generation/hash/expiry,
  invitation rotation/revoke/accept, PostgreSQL group locking, 24-hour
  encrypted mutation receipts, canonical fingerprint replay, and explicit
  duplicate-key conflict handling.
- **Changed:** Added `src/Application/Groups/`, `src/Infrastructure/Groups/`,
  registered `IGroupService`, added Data Protection registration and the
  ASP.NET Core framework reference, and removed redundant configuration
  package references.
- **Rejected:** No fake F4/F7/F6 planning behavior, no database migration
  application, no live database concurrency test, no plaintext invitation
  token persistence, and no broad catch/silent failure handling.
- **Not changed:** No HTTP controllers or frontend integration were added in
  this phase. PostgreSQL concurrency tests remain deferred until an isolated
  database strategy is available.
- **Validation:** The full Release solution build succeeded with 0 errors.
  Architecture tests passed 4/4. The existing 134 non-F3 contract tests
  passed; the 24 F3 HTTP tests remained expected red tests because routes are
  not implemented. `git diff --check` passed.
- **Evidence:** `IGroupService`, `GroupContracts`, `GroupService`,
  `DependencyInjection`, the F3 entities/configurations, and the F3
  specification/contracts/implementation plan.
- **Led to rules-file line:** none.

## 2026-12-10 - Implement Feature 3 Web API phase

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Phase 4 Web API DTOs, controllers, security,
  Problem Details, and HTTP contract coverage for Feature 3.
- **Task given:** Implement all 11 reviewed F3 routes through the existing
  MVC/WebApplication pipeline and make the F3 HTTP contract tests pass.
- **Sources read:** The F3 specification/contracts, revised implementation
  plan, Phase 3 `IGroupService`, existing controller/auth/CSRF/error patterns,
  and the F3 HTTP contract test host.
- **Human decision recorded:** Keep controller logic limited to HTTP parsing,
  session identity, security checks, idempotency context, DTO mapping, and
  result/error translation. Keep business rules in `GroupService`.
- **What the assistant produced:** Added F3 request/response records,
  shared controller infrastructure, and controllers for groups, invitations,
  and active-group selection. Added strict JSON/property/query validation,
  canonical UUID idempotency headers, session-derived identity, CSRF/Origin
  checks, no-store behavior, RFC 9457 mappings, safe 500 handling, and
  Data Protection key-ring configuration.
- **Changed:** Added all 11 F3 routes, updated `Program.cs`,
  `ApiExceptionHandler`, and the F3 contract tests. Expanded HTTP coverage
  from 24 to 26 cases with public preview success and member-safe create
  response assertions. Added `invalid-id` to the documented validation
  error codes.
- **Rejected:** No frontend implementation, fake planning integration,
  database migration application, or production secret/key material was
  introduced. No broad exception catches or success-shaped fallbacks were
  added.
- **Not changed:** PostgreSQL concurrency tests remain deferred until an
  isolated database strategy is available. F4/F7/F6 integration remains
  outside this F3 phase.
- **Validation:** F3 HTTP contract tests passed 26/26. The full solution
  passed 160 contract tests and 4 architecture tests. The Release solution
  build succeeded with 0 errors. `git diff --check` passed.
- **Evidence:** F3 DTO/controller files, `GroupApiControllerBase`,
  `Program.cs`, `ApiExceptionHandler`, `Feature3GroupsHttpContractTests`,
  and the updated F3 contract documentation.
- **Led to rules-file line:** none.

## 2026-12-10 - Connect Feature 3 frontend to the API

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Phase 5 frontend integration for Feature 3.
- **Task given:** Replace the F3 sample-only screens with typed API calls,
  safe idempotency handling, fragment invitation delivery, loading/error
  states, and server-derived group/budget information.
- **Sources read:** The F3 specification/contracts, revised implementation
  plan, existing frontend API client/auth context, and the three existing F3
  preview pages.
- **Human decision recorded:** Keep invitation preview public and CSRF-free;
  require authentication only for explicit acceptance. Preserve a single
  idempotency key for retries of the same semantic action.
- **What the assistant produced:** Added typed F3 API functions; replaced
  sample arrays/local mutations in the groups and detail pages; connected
  create/list/detail, active-group selection, total/cap updates, invitation
  create/rotate/revoke, preview, and explicit accept; changed invitation
  routing to a fragment; added loading, retry, stale-revision, permission,
  and unavailable-link states; and added a CSRF opt-out only for public
  invitation preview.
- **Changed:** Added `src/WebFrontend/src/apis/groups.ts`, updated
  `App.tsx`, `apiClient.ts`, and the three F3 pages. Added a development-only
  antiforgery cookie policy so the HTTP localhost backend can issue CSRF
  tokens while Production retains `Secure` cookies.
- **Rejected:** No sample-only success states, local fake group writes,
  account-supplied identity, plaintext token in the route/query/analytics,
  or CSRF bypass for mutations was retained.
- **Not changed:** F4/F7/F6 runtime integration remains deferred. No
  migration was applied during frontend work.
- **Validation:** Frontend build passed. Frontend lint passed with one
  pre-existing Fast Refresh warning in `PrototypeStateContext.tsx`. Full .NET
  tests passed 160 contract tests and 4 architecture tests. Release solution
  build passed with 0 errors. Backend health, frontend routes, and the
  CSRF endpoint through the Vite proxy returned 200; the protected profile
  proxy returned the expected 401 without a session. All development servers
  were stopped after verification.
- **Evidence:** `groups.ts`, `App.tsx`, `apiClient.ts`, the three F3 pages,
  frontend build/lint output, full .NET test/build output, and live local
  health/proxy checks.
- **Led to rules-file line:** none.

## 2026-12-03 — Five F10 feature specifications

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Five separate specifications for F10 posts and travel companions.
- **Task given:** Specify (1) member moment posts with likes/comments, (2) business promotions hidden until admin approval and never sent to the agent, (3) opt-in-only companion discovery, (4) advisory AI match scores that do not create a connection, and (5) distinct block and report actions.
- **Sources read:** `Brief.md` section 4 scope items 9–10 and out-of-scope constraints; `Final.md` feature F10 and P3; PA#4 criterion 3 and PA#5 criterion 2; F2 account/profile and F4 agent privacy specifications; repository `AGENTS.md` and `README.md`.
- **What the assistant produced:** Five separate draft specifications: `docs/Specs/feature-10-1-moment-posts-and-interactions.md`, `docs/Specs/feature-10-2-business-promotions-approval.md`, `docs/Specs/feature-10-3-companion-discovery-opt-in.md`, `docs/Specs/feature-10-4-ai-companion-match-scores.md`, and `docs/Specs/feature-10-5-blocking-and-reporting.md`. They define the role-specific contracts, visibility/consent boundaries, errors, data, limits, and runnable acceptance criteria.
- **Changed:** The user reviewed all five specifications and said they were all OK; no changes were requested.
- **Rejected:** No private messaging, automatic connection, paid promotion, personalized feed, media upload, or unapproved/approved promotional content in any F4 agent input was specified.
- **How we found the problem:** Mapped each requested behavior to the brief's F10 scope and P3's approval/agent-exclusion gate, while preserving F2 session identity and F4 model data minimization. Documentation only; no implementation or executable tests were performed.
- **Evidence:** The five files listed above. Source references: `Brief.md`, `Final.md`, and the F2/F4 specifications.
- **Led to rules-file line:** none.

## 2026-12-03 — Accounts, profile, and your places specification

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for check-in and personal-place behavior.
- **Task given:** Record the selected requirement that a signed-in member can check in at a catalog place, without implementing it.
- **What the assistant produced:** A draft feature specification in `docs/Specs/feature-2-accounts-profile-your-places.md`. The check-in requirement is defined as a session-owned account action against an eligible catalog place. It includes a server-generated UTC timestamp by default, duplicate handling for one check-in per account/place/UTC day, catalog-not-found behavior, visited-place derivation, and review eligibility after a successful check-in.
- **Changed:** Removed the `429` login-rate-limit response; defined the interest limit as more than 20 rather than exactly 21; and replaced opaque-cursor pagination with `limit` and `offset` pagination in AC11.
- **Rejected:** No login-attempt `429` response, no interest limit based only on a 21-item example, and no opaque-cursor pagination requirement were retained.
- **How we found the problem:** The selected requirement is implemented in the specification as a personal data operation rather than a public place operation. This prevents callers from supplying another account's identity and makes repeated check-in requests safe. The specification has not been executed as code or tested.
- **Evidence:** Local specification `docs/Specs/feature-2-accounts-profile-your-places.md`, specifically the **In** scope item “Check in at a catalog place,” the **Check-ins** contract, and acceptance criteria AC6–AC9.
- **Led to rules-file line:** none.

## 2026-12-03 — Collaborative schedule editing specification (F8)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F8, editing a saved group schedule together.
- **Task given:** Specify how two accounts can edit one schedule without silently overwriting each other's changes, grounded in Brief 4.7, PA#5 criterion 2, and H3.
- **Sources read:** `Brief.md` section 4 scope item 7 and its cut order; `Final.md` feature F8, H3, and PA#5 criterion 2; F6 validator specification.
- **What the assistant produced:** Draft `docs/Specs/feature-8-collaborative-schedule-editing.md`, defining group-member access, a revision-checked shared working copy, stale-write warnings and recovery, request retry behavior, polling, error responses, limits, and PostgreSQL-backed acceptance criteria. Updated F6 wording so collaborative working copies remain subject to the same Save-time validator and do not replace the visible schedule before a successful Save.
- **Changed:** At the user's request, removed the redundant `hasUnsavedChanges` response field from the F8 working-copy examples. The `savedRevision` and `workingRevision` fields remain for saved-state tracking and concurrency control.
- **Rejected:** No automatic merge, private-draft sharing, chat/presence feature, or realtime dependency; stale updates are rejected and must be explicitly reviewed and reapplied.
- **How we found the problem:** Compared the two-account/no-silent-overwrite requirement with F5's pre-Save privacy, F6's revision and Save contract, and H3's requirement to validate user-changed schedules again at Save. Documentation only; no implementation or executable tests were performed.
- **Evidence:** `docs/Specs/feature-8-collaborative-schedule-editing.md` and the F6 cross-reference in `docs/Specs/feature-6-backend-validator.md`; source references `Brief.md` and `Final.md`.
- **Led to rules-file line:** none.

## 2026-12-03 — Backend schedule validator specification (F6)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F6, the backend validator and Save gate.
- **Task given:** Read `Brief.md` and `Final.md`, specify the five validator checks and the human Save gate, and record the specification work here.
- **Sources read:** `Brief.md` section 3; `Final.md` feature F6 and rules V1–V5/H3; `docs/PA/PA_3.md` criterion 4.
- **What the assistant produced:** Draft `docs/Specs/feature-6-backend-validator.md`, defining a backend Save endpoint, V1–V5 validation and named violations, trusted server-side cost/data sources, group authorization, atomic publication, retry and concurrency behavior, errors, structural/rate limits, and runnable acceptance criteria.
- **Changed:** TODO(human)
- **Rejected:** No model-side or client-side validation/cost calculation; no agent-repair loop, schedule-creation flow, or collaborative-editing implementation was added to this F6 specification.
- **How we found the problem:** Compared the five checks, Save behavior, and H3 revalidation requirement against the supplied brief, final feature table/rule definitions, and PA#3 criterion 4. This was documentation work only; no implementation or executable tests were performed.
- **Evidence:** `docs/Specs/feature-6-backend-validator.md`; source references `Brief.md`, `Final.md`, and `docs/PA/PA_3.md`. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — Agent through seven tools specification (F4)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Feature specification for F4, the model agent and seven backend tools.
- **Task given:** Specify the agent's data access, tool contracts, weather/holiday inputs, code-only cost calculation, session-bound identity, and R1/R2/R4/R5 limits and safeguards.
- **Sources read:** `Brief.md` section 3 and scope items 4.5–4.6; `Final.md` feature F4 and rules R1–R5; `docs/PA/PA_3.md` criterion 2; current README and backend AI configuration for implementation-state context.
- **What the assistant produced:** Draft `docs/Specs/feature-4-agent-through-seven-tools.md`, defining run/candidate-confirmation endpoints, all seven tool contracts, closed schemas, identity/secret boundaries, model-output schemas, run logging, fake-model acceptance tests, and the 2-repair/12-tool/90-second limits.
- **Changed:** The user reviewed the F4 prompt/spec and said it is OK; no changes were requested.
- **Rejected:** No model-side cost calculation, direct database access, browser-held model key, or scope overlap with the F6 Save-time validator was specified.
- **How we found the problem:** Compared the user-provided F4 requirement with the brief's seven tools and fallback orchestration, the final rubric's R1/R2/R4/R5 definitions, and PA#3 criterion 2. Documentation only; no model call or executable test was run.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`; source references `Brief.md`, `Final.md`, `docs/PA/PA_3.md`, and `README.md`. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F1 dataset inspection and design recommendations

- **Tool / model:** Codex / GPT-6.
- **Part of the work:** F1 specification preparation; no feature specification or implementation written yet.
- **Task given:** Inspect the newly supplied atp-data-export, recommend a separation between public browsing and planning eligibility, and reconsider the existing API for PA3. The user permits a deliberate old-API change if needed and selected public catalog access.
- **Sources read:** atp-data-export/README.md and all three JSON data files; PA3 rubric and product brief under knowledge/project; existing Places contract/model and F2/F4 specifications.
- **What the assistant produced:** Read-only structural data analysis found 150 unique place IDs, 602 menu entries, 12 categories, 20 district labels, complete weekday-hours objects, nonnegative integer ticket/menu prices, at least one menu entry per place, no orphan/duplicate item IDs, and a 150-by-150 travel-time matrix with matching IDs. Counted 30 one-item and 16 two-item places, 84 split-opening weekday entries and 49 overnight-opening entries. Identified absent photo fields, absent dataset manifest, optional English names/notes, and absent verified/publication flags. Proposed a shared public catalog with explicit computed planning eligibility and reasons, while tools/manual selection always require eligibility; proposed dataset string IDs and a reviewed in-place API migration rather than a silent contract break. These remain recommendations awaiting the user's review.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Parsed the supplied JSON locally and compared it with its PO README, which permits attractions with at least one item, defines extended-hour closing times and warns that ticket prices already appear in menu items. F4 currently says get_menu returns 3–8 entries without that exception; this cross-spec issue is reported, not silently changed. No freshness policy or real-world venue verification was invented. No tests, contract, dataset, API code or existing spec was modified.
- **Evidence:** Local atp-data-export/README.md, places.json, menu_items.json and travel_time_matrix.json. SHA256: places.json b2ef9a68dfea5e76dc16f535cecaf60f80e956f94b5debb6eba4499e729c6730; menu_items.json 39614f40b9ee016cd1ba3cf79878c4f6db7780c322bb644f7c0c4f0db355a26c; travel_time_matrix.json 9a00dd2ccc3e06c3c570f0761e1c9503e12f9b0cb90346dfef3d80eb08be7a46. The supplied export is currently untracked; no publication/commit is claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F1 specification draft after dataset review

- **Tool / model:** Codex.
- **Part of the work:** F1 public catalog search and details specification.
- **Task given:** Follow the PO's minimum-one menu clarification, explain extended opening hours and photo requirements, use supplied coordinates, and write F1 using the reviewed design direction.
- **Sources read:** Repository AGENTS.md; atp-data-export/README.md and the previously inspected JSON export; knowledge/project product brief, final feature table and PA3/PA5 rubrics; existing F2/F4/F6 specifications and PA2 Places contract. Existing specification headings guided the document structure.
- **What the assistant produced:** docs/Specs/feature-1-places-search-and-details.md, a draft for team review covering anonymous browse/detail/filter routes, source string IDs, dataset filters, stable pagination, browse versus planning eligibility, minimum-one menu/ticket handling, midnight carry-over, source coordinates, photo gaps, error responses and acceptance criteria. The proposed breaking API transition explicitly requires a later contract revision before tests/code changes. Clarified safe representation of an unusable menu rather than exposing invalid prices or treating a partial menu as valid.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the PO README with the brief/rubrics and current specifications. Recorded the F4 universal 3–8 menu wording as a cross-spec follow-up, kept F6's same-day stop rule separate, and left actual venue photos as an open delivery item. Reviewed the document for heading consistency, eligibility/response consistency and fixed-date overnight examples. No API, contract, existing specification, dataset or test was modified; no executable quality checks were run for this documentation-only change.
- **Evidence:** Local docs/Specs/feature-1-places-search-and-details.md on spec/feat-1; source photo requirements in knowledge/project/ai-travel-planner-brief.vi.md section 4.1 and knowledge/project/pa5-rubric.vi.md criterion 2. No commit or PR has been created for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 requirements review before drafting

- **Tool / model:** Codex.
- **Part of the work:** F3 groups, invitations and spending caps specification preparation.
- **Task given:** Move to the next odd-numbered feature after the F1 pull request, continuing the explain-and-review workflow before writing a specification.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md sections 3 and 4.4; knowledge/project/final-project.vi.md F3/P1; knowledge/project/pa3-rubric.vi.md criteria 1 and 4; relevant F2 authentication, F4 session/group context, F6 budget validation and F8 membership sections. Inspected the current source/test file inventory and git status.
- **What the assistant produced:** Created local branch spec/feat-3 from the clean current main. Explained the required invite-link flow, self-only cap editing and separate group-total/lowest-member-cap constraints. Presented proposed owner permissions, unset-cap handling, active-group selection and invitation behavior for human review. No F3 specification has been written yet.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The sources require a usable invitation link and self-only member caps but leave several group lifecycle and permission choices to the team. F4 already requires a server-held active-group context, while F6 requires current membership and budget data at Save. Distinguished these existing design dependencies from proposed F3 choices. No implementation, test, contract, dependency or CI changes; no executable checks run.
- **Evidence:** Local branch spec/feat-3 and the source/specification paths above. No commit, push or PR was performed for this task; the user's F1 PR state was not independently verified.
- **Led to rules-file line:** none.

## 2026-12-03 — F3 groups, invitations and budgets specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F3 specification after human approval of the proposed design.
- **Task given:** Write the F3 specification using the approved choices and provide an English commit name.
- **Sources read:** AGENTS.md; existing specification structure; F2 authentication/CSRF conventions; F4 authenticated active-group context; F6 budget validation and the brief/final/PA3 requirements reviewed during F3 preparation.
- **What the assistant produced:** docs/Specs/feature-3-groups-invitations-and-budgets.md, covering group creation/list/detail, creator-only total changes, self-only cap updates, nullable initial caps, reusable seven-day invitations, explicit acceptance/revocation, active-session group selection, concurrent updates, Problem Details errors and ten acceptance sections. Distinguished approved product choices from proposed API/numeric/token details. Recorded the F4 pre-run not-ready error as a cross-spec follow-up rather than silently editing that specification.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Reviewed the draft against the approved F3 decisions and F2/F4/F6 boundaries. Checked that creator permissions cannot override personal caps, unset differs from zero, group total differs from the sum of caps, retries cannot duplicate memberships, and invitation/budget changes never publish private drafts. Documentation review only; no executable quality checks or HTTP tests were run.
- **Evidence:** Local docs/Specs/feature-3-groups-invitations-and-budgets.md on spec/feat-3. No commit, push, PR, API implementation, database migration, existing specification or test change was made by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 confirmation and Save requirements review

- **Tool / model:** Codex.
- **Part of the work:** F5 specification preparation before human design review.
- **Task given:** Move to feature F5 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 3; knowledge/project/pa3-rubric.vi.md criteria 3 and 4; knowledge/project/final-project.vi.md F5/R3/H1/H2; F4 agent confirmation/run routes, F6 Save contract and F8 pre-Save privacy boundaries.
- **What the assistant produced:** Created spec/feat-5 from the clean current spec/feat-3 at ebb6fd4, preserving the committed F3 specification. Explained the two human gates, private ownership and reuse of F4/F6 routes. Identified draft identity/revision handoff, private-edit persistence, pin feasibility and intentional manual removal as decisions to review before drafting F5.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared candidate confirmation and generation in F4 with F6's persisted schedule/revision requirement and F8's saved-only collaborative access. No F5 spec, API or test was written. The F3 branch contains a commit ahead of local main; no remote merge state was inferred. No executable checks were run for this requirements review.
- **Evidence:** Local spec/feat-5 branch and the source/specification paths above. No commit, push, merge or branch-protection change was performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F5 human confirmations and private drafts specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F5 specification after human approval of four design proposals.
- **Task given:** Write F5 using the approved private Update draft action, explicit impossible-pin handling, acknowledged owner removal of pins and review/edit of limit-warning drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F4 candidate confirmation, schema/reference guarantees, run results and execution limits; F6 Save request, revisions, validation, persistence and visibility; F8 saved-only collaboration boundary; brief/PA3/final requirements examined during F5 preparation.
- **What the assistant produced:** docs/Specs/feature-5-human-confirmations-and-private-drafts.md with the two gates, private read/update routes, run-to-schedule identity handoff, revision checks, pin-removal acknowledgment, per-person spending review, warning semantics, retry/publication rules, error catalog and nine acceptance sections. Reused F4 confirmation and F6 Save rather than proposing duplicate generation/publication endpoints. Marked additive F4 handoff fields and F6 lifecycle/content guards as contract reconciliation work before implementation.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the approved interaction with F4's runId result and F6's scheduleId/revision Save requirements. Reviewed private-versus-saved storage, owner-only access including group creators, selection guarantees, limit handling and duplicate Save behavior. Documentation only; no API, existing specification, contract, assertion, dependency or database change and no executable tests were run.
- **Evidence:** Local docs/Specs/feature-5-human-confirmations-and-private-drafts.md on spec/feat-5. No commit, push, merge or PR was performed by the assistant for this task.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning requirements review

- **Tool / model:** Codex.
- **Part of the work:** F7 specification preparation before human design review.
- **Task given:** Move to the manual-planning feature using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md manual-mode requirement; knowledge/project/final-project.vi.md F7; knowledge/project/pa5-rubric.vi.md criteria 2 and 4; F1 planning eligibility, F5 private draft lifecycle, F6 schedule shape/Save and F8 saved-only collaboration.
- **What the assistant produced:** Created spec/feat-7 from clean spec/feat-5 at 33008e5. Explained manual selection, drag/drop, menu allocations, shared backend validation and system-event timing for the later agent/manual comparison. Proposed scope and interaction decisions for review before writing the F7 specification.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** F5 currently assumes an agent run, confirmed candidate set and nonempty F6-shaped drafts. Manual creation needs an explicit mode-aware lifecycle, no fabricated run/confirmation, and a decision about incomplete private drafts. Identified this cross-spec integration work without editing F5/F6 or weakening Save. No executable checks or implementation work performed.
- **Evidence:** Local spec/feat-7 branch and the source/specification paths above. The branch includes committed F3/F5 work ahead of local main; no remote merge state was claimed. No commit, push, merge, dependency or protection changes performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F7 manual planning specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F7 specification after human approval of the four proposed choices.
- **Task given:** Write F7 for individual/group manual planning, drag/drop without automatic time changes, explicit member allocations and incomplete private drafts; provide an English commit name.
- **Sources read:** AGENTS.md; F1/F3/F5/F6/F8 integration boundaries reviewed during preparation; F6 request shape and Save statuses; knowledge/project/pa5-rubric.vi.md criterion 4 system-event measurement requirements; existing specification structure and AI log.
- **What the assistant produced:** docs/Specs/feature-7-manual-planning.md covering manual creation, shared private-draft route extensions, incomplete persistence, member item quantities, source eligibility, costs, reorder behavior, final F6 Save and nine acceptance sections. Specified measurement requirements without claiming an experiment. Explicitly identified contract reconciliation for manual origin/null runId, incomplete schemas, final context guards and later F9 event ingestion.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared manual creation from empty content with F5's agent-derived complete draft and F6's complete-only Save. Kept incomplete data private, retained all final V1–V5 requirements, distinguished partial cost estimates from successful budget validation, and reviewed no-model/ownership/retry boundaries. No API, existing spec, test, dependency, dataset or database change; executable checks were not run for this documentation task.
- **Evidence:** Local docs/Specs/feature-7-manual-planning.md on spec/feat-7. No commit, push, merge, PR or deployment/measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reporting and observability review

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification preparation before human design review.
- **Task given:** Continue to F9 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md; knowledge/project/ai-travel-planner-brief.vi.md section 4.8; knowledge/project/final-project.vi.md F9/R5; knowledge/project/pa5-rubric.vi.md criteria 2, 3 and 4; F4 run log/privacy and F7 measurement hooks; current WebApi project references and logging configuration; specification inventory and AI log.
- **What the assistant produced:** Created spec/feat-9 from clean spec/feat-7 at b402650. Explained stop reports, correlated structured logs, nested traces, dashboard metrics, SLO/alert evidence and integration with manual timing. Proposed report scope/privacy, no automatic catalog corrections, restricted operational access and an active-time SLO for review before drafting.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Existing specs require per-run records and timing hooks but no F9 spec exists. The inspected WebApi has basic logging configuration without an observability package reference; this is not claimed as a completed telemetry system. Distinguished access to shared schedule/report context from owner/operations-only raw run logs, and manual planning sessions from agent run IDs. No executable checks, feature implementation, dependency or CI changes performed.
- **Evidence:** Local spec/feat-9 branch, src/WebApi/AITravelPlanner.WebApi.csproj, src/WebApi/appsettings.json and source/spec paths above. No remote PR/merge state was verified; no commit, push or merge performed.
- **Led to rules-file line:** none.

## 2026-12-03 — F9 problem reports and observability specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F9 specification after human approval of the four proposed choices.
- **Task given:** Complete F9 with access-controlled stop reports, no automatic catalog corrections, restricted raw diagnostics and an active-time SLO; provide an English commit name.
- **Sources read:** AGENTS.md; existing spec structure; knowledge/project/pa5-rubric.vi.md criteria 3 and 4; F4 run-log/privacy conventions; F7 system-event timing hooks; brief/final/reporting requirements reviewed during F9 preparation.
- **What the assistant produced:** docs/Specs/feature-9-problem-reports-and-observability.md covering snapshot-based stop reports, visibility, submission deduplication and pagination, correlation IDs, safe structured logs/nested traces, dashboard definitions, known/unknown cost handling, SLO evaluation/alert history, planning-session timing and eight acceptance sections. Explicitly marked integration work and deployment/vendor selection as future work, with no fabricated live evidence.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Reviewed report access against F5 private drafts and F4 owner/operator diagnostics; separated active execution from request-open-to-Save wall time and model-spend caps from trip budgets. Checked retry/event deduplication, missing-data states, exact SLO boundaries and safe source/log handling. Documentation only; no API, existing spec, test, contract, dependency, telemetry service or migration changed and no executable quality checks were run.
- **Evidence:** Local docs/Specs/feature-9-problem-reports-and-observability.md on spec/feat-9. No commit, push, PR, merge, live alert exercise or measurement was performed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 CLI and evaluation gate requirements review

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification preparation before human design review.
- **Task given:** Move to F11 using the established explain-and-review workflow.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; knowledge/project brief section 6, final F11, PA3 criterion 5 and PA4 criteria 1/2; existing CI workflow, test script, README, specification/file inventory, supplied dataset inventory and AI log.
- **What the assistant produced:** Created spec/feat-11 from clean spec/feat-9 at fb53ef4. Explained a shared-agent CLI and fresh-output evaluation gate, distinguishing fake-based tests from real-model assessment runs. Identified missing local evaluator/dev requests/weather inputs and the need to read the published CLI schema/confirmation protocol before asserting compliance. Proposed CLI reuse, a separate evaluation job, fixed supplied-data inputs and fail-visible behavior for review.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The inspected CI has four quality jobs but no evaluation job, and the supplied data folder contains only places, menu and travel matrix files. Searches did not locate travel-eval/eval.mjs or official request schemas in the inspected workspace. Distinguished official evaluator behavior still unknown from team proposals, including thresholds and automated evaluation versus live human confirmation. No official files, code, tests, workflows, dependencies or branch protection were changed; no model was called and no executable quality checks run.
- **Evidence:** Local spec/feat-11 branch, .github/workflows/ci.yml, scripts/check-tests.sh, README.md and atp-data-export inventory. No commit, push, merge or PR performed; no remote publication or CI result claimed.
- **Led to rules-file line:** none.

## 2026-12-03 — F11 agent CLI and evaluation gate specification

- **Tool / model:** Codex.
- **Part of the work:** Feature F11 specification after human approval of the four proposed directions.
- **Task given:** Complete the shared-agent CLI/eval-gate specification and provide an English commit name; mark official formats pending verification rather than inventing compatibility.
- **Sources read:** AGENTS.md; AI log and existing spec conventions; knowledge/project/pa3-rubric.vi.md criterion 5 and knowledge/project/pa4-rubric.vi.md criteria 1/2; previously reviewed brief/final F11, permissions, current four-check CI and dataset inventory. Repeated workspace search did not locate the official evaluator/schema.
- **What the assistant produced:** docs/Specs/feature-11-agent-cli-and-evaluation-gate.md with proposed command interfaces, shared Application hosting, immutable input policy, honest output/counter/cost records, independent real-model evaluation, failure propagation, required-check evidence, repeated runs, container constraints and eight acceptance sections. Marked official serialization/scorer/weather/confirmation details as pending; did not assert guessed schemas or current compatibility. Clarified that grading performance targets are not automatically official pass thresholds.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared the existing PA2-style four-check workflow with PA3/PA4 requirements for fresh real-model output and the missing local evaluator/weather bundle. Reviewed output isolation, secrets/fork handling, complete-request coverage, no production publication and fake-versus-live evidence boundaries. No script, workflow, existing spec, test, dependency, dataset or protection change; no executable quality checks or model calls were run.
- **Evidence:** Local docs/Specs/feature-11-agent-cli-and-evaluation-gate.md on spec/feat-11. No commit, push, PR, merge, cost measurement, evaluator execution or CI result performed/claimed by the assistant.
- **Led to rules-file line:** none.

## 2026-12-04 — Local Vietnamese specification reading copies

- **Tool / model:** Codex.
- **Part of the work:** Learning documentation for the existing feature specifications.
- **Task given:** Provide Vietnamese versions of every specification in docs/Specs and store them under knowledge.
- **Sources read:** AGENTS.md, all 15 docs/Specs Markdown files and the existing specification AI log; checked that knowledge is already ignored by Git.
- **What the assistant produced:** Fifteen Vietnamese reading adaptations in knowledge/Specs, with a Vietnamese index/glossary, links to English sources, source fingerprints and unchanged fenced technical examples. Repeated prose is consolidated; these are explanatory reading copies rather than line-by-line translations. English specifications remain authoritative. Draft/proposed states, cross-spec reconciliation issues and F11 pending verification are retained.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Reviewed source-to-copy coverage and acceptance identifiers, preserved original code examples, checked local links/UTF-8 and corrected a PowerShell pipe encoding issue detected during inspection. No source specification, application, test, dependency, workflow or ignore rule changed. No executable application quality checks were needed for these local reading documents.
- **Evidence:** Local ignored knowledge/Specs/README.md and 15 matching \*.vi.md files. The files are not committed or pushed; no commit or PR was created for this task.
- **Led to rules-file line:** none.

## 2026-12-05 — Vietnamese odd-feature spec and operation-contract review drafts

- **Tool / model:** Codex.
- **Part of the work:** Local review drafts for F1, F3, F5, F7, F9 and F11 before approval of English changes.
- **Task given:** Restructure the six Vietnamese specs using the agreed template plus Dependencies / Integration and Decisions / Open Questions; separate each API operation into a Request / Responses / Errors / Lists / Retries / Versions contract. Use Nhan as feature owner and wait for review before changing English specifications/contracts.
- **Sources read:** AGENTS.md; the existing English F1/F3/F5/F7/F9/F11 specs and PA2 Places contract; current Vietnamese reading copies and prior review decisions. Existing dirty AI log content was preserved.
- **What the assistant produced:** Six ten-section Vietnamese specs in ignored knowledge/Specs; 24 unique HTTP-operation drafts and two CLI-command drafts in knowledge/contract/endpoints; shared schema/business-rule references and a contract review index. Replaced the former multi-endpoint local F1 draft with migration-only notes. Marked newly concrete wire fields, type mappings, integration guards and unresolved official evaluator details as proposals/open questions rather than approved behavior. HTTP and CLI contracts distinguish applicable headers/statuses from process exit behavior.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Checked the new structure against all source acceptance identifiers and reviewed shared ownership so F5/F7 reuse draft/Save contracts instead of defining competing APIs. Preserved observability and evaluation rules in shared references. Local document checks verified section order, happy-path numbering, unique operations, response/error status coverage, relative links/anchors and UTF-8. No executable application checks, live model calls, dependency, migration, workflow, protection or implementation changes were performed. These drafts still require human/content review and are not claimed implementation-ready in pending areas.
- **Evidence:** Local ignored knowledge/contract/README.md, six Vietnamese spec paths and 26 operation/command documents. English docs/Specs and docs/contract have no task diff. No commit, push, PR or merge was performed.
- **Led to rules-file line:** none.

## 2026-12-05 — Falsifiable acceptance examples for Vietnamese odd-feature specs

- **Tool / model:** Codex.
- **Part of the work:** Acceptance sections of the local Vietnamese F1/F3/F5/F7/F9/F11 review drafts.
- **Task given:** Replace vague acceptance descriptions with concrete scenarios that can fail, following the user's examples of exact arithmetic, preserved failure state and concurrent-request outcomes.
- **Sources read:** AGENTS.md; all six current Vietnamese Acceptance sections; the existing per-operation/shared contracts and prior design decisions; supplied dataset counts and optional-field values used in F1 examples; the existing AI log.
- **What the assistant produced:** Rewrote 55 numbered AC groups with controlled initial fixtures, explicit requests/actions, exact IDs/amounts/times/statuses where defined, and assertions about persisted/private/shared state. Included simultaneous cap writes and Save/report retries, fixed pagination, code-only costs, SLO sample/boundary arithmetic, provider/scorer failure injection and actual Required-check evidence conditions. Official F11 schemas and unresolved integration status mappings remain explicitly conditional rather than invented.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The previous ACs listed coverage topics without consistently specifying observable outcomes. Compared revised cases with the draft contracts, checked fixture totals and supplied dataset facts, and verified all changes in the six files are confined to Acceptance while AC numbering remains contiguous. No English spec, API contract, assertion in executable tests, validator, implementation, dependency or workflow changed; no application tests or live model/evaluator/CI runs were performed.
- **Evidence:** Local ignored knowledge/Specs/feature-{1,3,5,7,9,11}-\*.vi.md files, with 11/10/9/9/8/8 numbered AC groups respectively. Documentation checks passed; no commit, push, PR or merge performed.
- **Led to rules-file line:** none.

## 2026-12-05 — Concise Vietnamese acceptance criteria before English review

- **Tool / model:** Codex.
- **Part of the work:** Acceptance wording for the six odd-numbered feature review drafts.
- **Task given:** Express acceptance as concise observable pass/fail conditions, revising Vietnamese F1/F3/F5/F7/F9/F11 before any English conversion; work on a spec/contract branch.
- **Sources read:** AGENTS.md; current branch/status; the six Vietnamese Acceptance sections and their reviewed contract context; existing specification AI log.
- **What the assistant produced:** Reused docs/odd-features-contract-review, already created for this work. Replaced the 55 long AC groups with short behavior/outcome criteria, retaining exact examples for filters, time boundaries, budgets, conflicts, retries and metrics. Preserved the earlier fixture/procedure details separately in ignored knowledge/test-plans/odd-features-acceptance-details.vi.md as non-authoritative draft test notes. Explicitly distinguished a failed criterion from permission to waive requirements, and kept F11 official-format prerequisites pending.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The user clarified that the previous wording resembled a test plan rather than feature acceptance. Compared pre/post files to confirm that only Acceptance changed in the six specs, checked contiguous AC identifiers, local links and UTF-8, and verified no task changes in English docs/Specs or docs/contract. No application check, executable test, model call, CI/dependency or implementation change was performed.
- **Evidence:** Local ignored knowledge/Specs files with 11/10/9/9/8/8 criteria, the linked local test-plan notes and branch docs/odd-features-contract-review. No commit, push, PR or merge performed.
- **Led to rules-file line:** none.

## 2026-12-05 — English odd-feature specs and separate operation contracts

- **Tool / model:** Codex.
- **Part of the work:** Replace English F1/F3/F5/F7/F9/F11 specifications with the reviewed structure and concise acceptance criteria; add their referenced English contract drafts.
- **Task given:** Continue on the spec/contract branch, translate the reviewed Vietnamese version into English, replace the six older specs, keep review work open and provide a commit name without automatically committing, pushing or opening a PR.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; current branch/status; six Vietnamese review specs and per-operation/shared contract drafts; existing English odd-feature specs, PA2 Places contract and prior review decisions; existing AI log, whose prior uncommitted entries were preserved.
- **What the assistant produced:** Replaced six docs/Specs files with the ten-section template, owner Nhan, dependency/decision sections and 55 concise observable acceptance criteria. Added 24 HTTP-operation and two CLI-command contracts under docs/contract/endpoints, with shared schemas, observability/evaluation rules, a PA2 migration record and an English index. Contracts retain explicit proposals/open questions for cross-feature mappings and official evaluator compatibility. Existing PA2 contract/code/tests and even-feature specs were not rewritten.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Verified section order, AC counts, happy-path numbering, unique method/path pairs, response/error status coverage, relative links/anchors, English prose, UTF-8 and whitespace across 37 English documents. Inspection caught PowerShell pipe punctuation substitutions; corrected those before the checks passed. These are document checks, not executable API/agent tests. No application, test, dependency, migration, workflow, branch-protection or deployment change and no live model/evaluator call was made.
- **Evidence:** Working tree on docs/odd-features-contract-review; six docs/Specs/feature-{1,3,5,7,9,11}-\*.md files and docs/contract/README.md with 26 operation/command links. Documentation checks passed. No commit, push, PR or merge was performed; no future CI or implementation success is claimed.
- **Led to rules-file line:** none.

## 2026-12-05 - F1 incremental database design and menu-rule alignment

- **Tool / model:** Codex.
- **Part of the work:** Feature-by-feature database design, starting with F1 only.
- **Task given:** Explain each feature's storage needs, accumulate proposed tables/fields in one Markdown document, and resolve or identify decisions and cross-spec inconsistencies before continuing to another feature.
- **Sources read:** AGENTS.md and AI-PERMISSIONS.md; current F1 spec and list/detail/filter contracts, shared API rules and migration proposal; F4 menu contract and related feature integration sections; knowledge/project brief/feature requirements; atp-data-export README and places/menu/matrix structures; current Domain, project references and WebApi catalog configuration; PostgreSQL official constraint/locking documentation.
- **What the assistant produced:** Added docs/database/schema.md with F1 requirements-to-storage mapping, ten proposed table dictionaries, ERD, keys/types/nullability, derived API projections, opening-day/extended-minute examples, read/import transaction boundaries, initial index candidates, decision statuses and future implementation checks. Explicitly separated existing product rules from storage proposals and API schemas from database schemas. Linked the design from F1 and the contract index. Aligned F4 get_menu with the existing PO attraction minimum-one exception without changing the PA2 contract or executable tests.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Existing shared schemas describe wire objects rather than persistent tables. Inspection found no DbContext, EF/Npgsql package or migration to treat as implemented storage. Found and corrected the F4 universal 3-8 menu wording using the PO README. Local document verification passed for ten table dictionaries, thirteen sections, relative links and UTF-8; independently checked 150 places, 602 unique menu item IDs, valid place associations, twelve categories and twenty district labels. git diff --check passed. These are documentation/data checks, not executed API/database/CI tests.
- **Evidence:** docs/database/schema.md, docs/Specs/feature-1-places-search-and-details.md, docs/Specs/feature-4-agent-through-seven-tools.md and docs/contract/README.md on docs/odd-features-contract-review. No application/test/dependency/workflow changes, migrations, database operations, live model calls, commit, push or PR were performed for this task. Later features and new storage proposals remain pending review.
- **Led to rules-file line:** none.

## 2026-12-05 - Separate F1 schema and Vietnamese reading version

- **Tool / model:** Codex.
- **Part of the work:** F1 database-design documentation and local learning copy.
- **Task given:** Provide a Vietnamese version, rename schema.md to identify F1, and defer project-wide consolidation until feature reviews are complete.
- **Sources read:** Existing docs/database/schema.md, F1/index references, current specification AI log, Git status and knowledge ignore rule.
- **What the assistant produced:** Renamed the English design to docs/database/schema-f1.md; updated its title/scope and F1/contract-index links to use separate feature reviews before consolidation. Added a Vietnamese reading adaptation in ignored knowledge/database/schema-f1.vi.md, retaining all ten table dictionaries, columns, technical identifiers, thirteen main sections and twelve decision IDs. Prior log entries retain their historical paths; this entry records the rename.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The previous cumulative-document framing differed from the user's preferred feature-by-feature review. Documentation checks passed for the renamed path, section/table/column coverage, matching decision IDs, UTF-8 and local links; git check-ignore confirmed the Vietnamese copy is ignored, and git diff --check passed. No application/database/CI tests ran because this task only changes documentation.
- **Evidence:** docs/database/schema-f1.md, local knowledge/database/schema-f1.vi.md, docs/Specs/feature-1-places-search-and-details.md and docs/contract/README.md. Existing working-tree changes, including .vscode, were preserved. No code, tests, dependencies, migrations, workflow, commit or push were changed/performed for this task.
- **Led to rules-file line:** none.

## 2026-12-05 - F6 cross-feature consistency review

- **Tool / model:** Codex.
- **Part of the work:** Read-only specification review, with this log entry as the only task edit.
- **Task given:** Assess F6 and identify conflicts with the odd-numbered feature specifications before changing behavior.
- **Sources read:** F6 backend-validator specification; F1/F3/F5/F7/F9/F11 specifications; F5 update-draft and F6 Save operation contracts; shared schemas and contract review index; current workflow and F11 rules read in the preceding explanation.
- **What the assistant produced:** Vietnamese review distinguishing aligned owner/retry/budget/atomic-publication rules from unresolved origin/confirmation/content guards, previous-day opening coverage, submitted order/window guards, individual visibility and F9 event integration. Identified incomplete F1 eligibility coverage, an internal hourly-weather ambiguity, broad structural-limit status wording, overlapping access-denial conditions and a forged-field acceptance alternative inconsistent with strict unknown-field rejection. Proposed review directions without selecting new error mappings or rewriting specifications.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared explicit F6 rules and acceptance wording with linked operation/shared contracts and odd-feature scenarios. Findings are document-level conflicts or gaps, not observed implementation failures; no application/database/CI tests ran.
- **Evidence:** docs/Specs/feature-6-backend-validator.md, related specs and docs/contract/endpoints/f6-save-schedule.md. Existing working-tree changes were preserved; no spec, contract, code, test, workflow, dependency or migration changed and no commit/push was performed.
- **Led to rules-file line:** none.

## 2026-12-06 - Align F6 and F8 before draft database design

- **Tool / model:** Codex.
- **Part of the work:** Schedule Save and collaborative-editing behavioral specifications.
- **Task given:** Defer separate contracts, align F6/F8 first, then use the specifications as input to draft database design.
- **Sources read:** Current F6/F8 specs, prior cross-feature review and F1/F3/F5/F7/F9/F11 integration context; current Git status and existing AI log.
- **What the assistant produced:** Updated only F6/F8 specs plus this entry. Replaced embedded detailed HTTP examples with behavioral rules while retaining operation identity and existing outcome/limit semantics. Clarified private/working/saved separation, personal visibility, owner-only publication, origin/pin/context guards, exact persisted content, F1 eligibility/carry-over, submitted order and hourly forecast overlap. Aligned monotonic revisions, authorized retry receipts, both Save/edit race orders, source/membership change checks, durable deduplicated event intent and dirty-editor polling recovery. Added seven F6 and six F8 acceptance cases. New storage coordination choices and unresolved mappings remain explicitly reviewable.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Applied the preceding consistency review, distinguished structural validation from Save-time business validation, and corrected the hard polling-delivery promise. Documentation checks cover AC numbering, links, section placement, UTF-8 and whitespace. These are spec edits, not implemented/tested concurrency, API or database behavior.
- **Evidence:** docs/Specs/feature-6-backend-validator.md and docs/Specs/feature-8-collaborative-schedule-editing.md. Separate contract files and all pre-existing changes were preserved; no code, executable test, dependency, migration, workflow, database operation, commit or push was performed. Physical draft database design is the next step, not completed in this task.
- **Led to rules-file line:** none.

## 2026-12-06 - Simplify the F1 schema for a fixed current catalog

- **Tool / model:** Codex.
- **Part of the work:** English F1 database proposal and local Vietnamese learning copy.
- **Task given:** Adopt a simpler current-place model, simplify other unnecessary F1 storage, and update both language versions.
- **Sources read:** Current English/Vietnamese F1 schemas, F1 Data/spec context, previous F6/F8 review and specification AI log; current Git status.
- **What the assistant produced:** Replaced the ten-table proposal with four tables: places, menu_items, place_photos and catalog_metadata. Merged current details into places, stored seven-day hours/source attribution as validated JSONB, removed historical import/version/issue tables from the design and reduced redundant validity states. Preserved typed linked menu prices, invalid-whole-menu protection, source identity, licensed optional photos and an atomic current manifest. Documented current-only limitations, failed-import rollback, conservative handling of referenced removals and future saved-price evidence responsibilities. Explained that PO supplies one inspected snapshot, not the illustrative A/B historical prices. Separate API contracts remain deferred and unchanged.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The user identified version history as unnecessary complexity for the current fixed-dataset project scope. Verified that both documents have four matching table dictionaries and identical column identifiers, seven main sections, valid local links, UTF-8 and balanced fences. git check-ignore confirms the Vietnamese copy remains local; git diff --check passed. No application/database/CI tests ran.
- **Evidence:** docs/database/schema-f1.md and ignored knowledge/database/schema-f1.vi.md. Existing working-tree edits were preserved. No code, executable tests, migrations, dependencies, database operations, workflow, contract edit, commit or push was performed in this task. Schedule snapshots and concrete source-change coordination are explicitly future design work.
- **Led to rules-file line:** none.

## 2026-12-06 - Integrated F2-F9 database review draft

- **Tool / model:** Codex.
- **Part of the work:** Shared storage design for accounts, groups, agent/manual planning, Save/collaboration and observability.
- **Task given:** Expand the interrupted F2-only investigation to all F2-F9 schemas, defer F10 to PA5 and clarify whether F11 needs database storage.
- **Sources read:** AGENTS.md, AI-PERMISSIONS.md, F2-F9 specs including F6/F8 alignment, simplified F1 schema, prior observability rules, supplied project brief/feature notes, current code searches for existing auth/persistence and Git status. No implementation of the proposed storage was found in those searches.
- **What the assistant produced:** docs/database/schema-f2-f9.md and a local Vietnamese explanation in knowledge/database/schema-f2-f9.vi.md, plus docs/database/README.md. Proposed nineteen new shared tables, twenty-three including F1, with columns/types/keys, feature mappings, relationship diagrams, JSON validation boundaries, Save evidence, concurrency/transaction plans, query-index candidates and planned verification. Simplified profile/interests, bounded candidate and itinerary content; reused schedule revisions across F5-F8 and events as durable outbox. F10 remains out of scope and current file-based F11 needs no new application table. Thirteen explicit decisions retain unresolved review-update, participant-change, auth/worker/telemetry/interface questions without silently changing contracts or specs.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** Compared feature storage responsibilities and removed duplicate draft/profile/visited/candidate storage where bounded JSON or derivation suffices. Documentation checks passed for nineteen matching English/Vietnamese table dictionaries and column lists, ten main sections, thirteen decision IDs, total count with F1, relative links, UTF-8 and balanced fences. git check-ignore confirmed the Vietnamese copy is local; git diff --check passed. An initial oversized shell write was rejected by the Windows command-length limit before execution; the document was then created with apply_patch. No application/database/CI tests or live model/provider calls ran.
- **Evidence:** docs/database/schema-f2-f9.md, docs/database/README.md and ignored knowledge/database/schema-f2-f9.vi.md. Existing working-tree edits were preserved. No code, executable test, migration, dependency, workflow, contract/spec behavior, database operation, commit or push was changed/performed by this task. This is a review draft, not production-readiness or executed concurrency evidence.
- **Led to rules-file line:** none.

## 2026-12-06 - Consolidated initial schema and complete Mermaid ERD

- **Tool / model:** Codex.
- **Part of the work:** Single F1-F9 database design baseline and diagram.
- **Task given:** Consolidate and complete the initial schema design and provide Mermaid diagram code.
- **Sources read:** Existing English/Vietnamese F1 and F2-F9 schema drafts, database index, decision lists and current Git status. Retained all pre-existing work.
- **What the assistant produced:** docs/database/schema.md combining twenty-three table dictionaries, a complete Mermaid ERD, explicit composite-key/uniqueness registry, transaction/privacy plan, actual-column index candidates and unresolved decisions/verification checklist. Added standalone docs/database/schema-erd.mmd and ignored knowledge/database/schema.vi.md; updated the database index to identify the consolidated review baseline. Scope remains F1-F9, F10 deferred and no new F11 application table. Kept per-feature rationale files and did not invent approval of open decisions.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The preceding feature drafts needed one navigable design and an ERD that distinguishes same-schedule composite revision references from globally unique revision numbers. Static checks passed for twenty-three entities, 208 column attributes matching both language dictionaries, thirty-five relationship endpoints, primary-key presence, identical standalone/embedded Mermaid, matching decision IDs, relative links and UTF-8. git check-ignore confirms the Vietnamese file is local; git diff --check passed. A whitespace assumption in the temporary static checker was corrected before rerunning it. Mermaid rendering, migrations, database constraints and application/concurrency behavior were not executed or claimed verified.
- **Evidence:** docs/database/schema.md, docs/database/schema-erd.mmd, docs/database/README.md and ignored knowledge/database/schema.vi.md. No application/test, package, migration, workflow, separate contract/spec behavior, database operation, model call, commit or push changed/performed for this task. This completes the initial documentation artifact, not deployment or production-readiness approval.
- **Led to rules-file line:** none.

## 2026-12-06 - Feature-specific Mermaid database views

- **Tool / model:** Codex.
- **Part of the work:** Readable database diagrams for each feature.
- **Task given:** Add Mermaid diagrams corresponding to individual features.
- **Sources read:** Consolidated schema/ERD, database index, prior F1-F9 feature mappings and current Git status.
- **What the assistant produced:** Nine standalone docs/database/features/f1.mmd through f9.mmd files and an English feature guide with embedded diagrams; a Vietnamese guide in ignored knowledge/database/feature-diagrams.vi.md; navigation links from the database index and consolidated language versions. Each view preserves full baseline column definitions and exact relationships whose endpoints are both visible. Notes explain shared tables, omitted external FK targets, JSON/read dependencies and separate SLO aggregation. No F10 schema or F11 application table was invented.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** A complete twenty-three-table ERD is difficult to review feature by feature. Static checks passed for nine embedded/source diagrams, exact baseline entity/attribute/relationship subsets, coverage of all twenty-three baseline tables, manual view without agent_runs, local links, UTF-8 and fenced blocks. git check-ignore confirmed the Vietnamese guide remains local; git diff --check passed. Mermaid rendering and application/database tests were not executed.
- **Evidence:** docs/database/features/README.md, nine adjacent f\*.mmd files and ignored knowledge/database/feature-diagrams.vi.md. Schema structure, baseline ERD, contracts, specs, code, dependencies, migrations and workflows were not changed by this task; prior working-tree edits were preserved. No commit, push or database/model operation was performed.
- **Led to rules-file line:** none.

## 2026-12-06 - Retain two self-contained English database documents

- **Tool / model:** Codex.
- **Part of the work:** Database documentation consolidation and authorized auxiliary-file removal.
- **Task given:** Keep the two consolidated documents corresponding to the knowledge versions in English under database, and delete the other database files.
- **Sources read:** Existing consolidated schema, feature diagram guide, full and per-feature Mermaid sources, navigation references, current Git status and AI log.
- **What the assistant produced:** Retained docs/database/schema.md and created docs/database/feature-diagrams.md as the only two files in docs/database, embedding the complete ERD and all nine feature diagrams. Preserved all Mermaid source before removing fourteen auxiliary files and their empty features directory as explicitly requested. Updated navigation-only references in F1 spec, contract index and local knowledge copies; repaired heading anchors. Historical log entries remain unchanged. Knowledge learning copies remain local; the deletion scope was docs/database.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The user wanted two self-contained documents instead of duplicated per-feature drafts and external Mermaid files. Verified every auxiliary deletion target resolved inside docs/database, and compared all ten embedded Mermaid blocks with their original source before deletion. Final static checks passed for exactly two remaining files, twenty-three entities, one full/nine feature diagrams, exact entity subsets, relative links/anchors and UTF-8; git diff --check passed. No renderer, application or database tests ran.
- **Evidence:** docs/database/schema.md and docs/database/feature-diagrams.md. No schema behavior, code, executable test, dependency, migration, workflow, database operation, commit or push changed/performed in this task. Existing unrelated working-tree changes were preserved.
- **Led to rules-file line:** none.

## 2026-12-06 - Remove deferred contract drafts and preserve PA2

- **Tool / model:** Codex.
- **Part of the work:** Authorized documentation cleanup while prioritizing database design.
- **Task given:** Remove contract files for a cleaner repository while retaining the two PA2 files.
- **Sources read:** Contract directory contents, PA2/readme/evidence references, six affected feature specs, current database navigation, historical log and Git status.
- **What the assistant produced:** Retained docs/contract/get-places.md and docs/contract/get-places-implementation-plan.md; removed thirty-one deferred endpoint/shared/index/migration/evaluation/observability draft files and the empty endpoints directory. Preserved docs/CONTRACT_IA#3.md outside the cleanup directory. Replaced deleted-file links in F1/F3/F5/F7/F9/F11 Contract sections with explicit deferred-contract notes and plain planned-operation lists, retaining existing feature behavioral requirements. Historical log entries and PA2 evidence remain unchanged.
- **Changed:** TODO(human)
- **Rejected:** TODO(human)
- **How we found the problem:** The user deferred detailed contracts until after schema review and requested removal. Verified every deletion target resolved under docs/contract before removal. SHA256 checks confirm both PA2 files and IA#3 template remain byte-identical. Static checks passed for exactly two remaining contract files, active spec/database links, UTF-8 and git diff --check; database still contains only its two consolidated documents. No executable tests, CI run or API behavior verification occurred.
- **Evidence:** docs/contract/get-places.md, docs/contract/get-places-implementation-plan.md and working-tree deletions of the thirty-one deferred drafts, with six spec navigation updates. No code/test, package, migration, workflow, branch protection, database/model operation, commit or push changed/performed. Contract reauthoring remains future work; this cleanup does not approve new endpoint behavior.
- **Led to rules-file line:** none.

## 2026-12-06 - Add catalog and personal-place entities with Guid IDs

- **Tool / model:** Codex.
- **Part of the work:** Domain persistence entities, EF Core mappings, and the F1/F2 schema documentation.
- **Task given:** Use Guid primary keys and `BaseEntity` for persisted domain entities; retain catalog source identifiers; keep account profile data on Identity `User` without a separate accounts table; update the schema and feature diagrams.
- **Sources read:** docs/database/schema.md, docs/database/feature-diagrams.md, the domain entity classes, `BaseEntity`, `User`, `AppDbContext`, and the existing contract tests.
- **What the assistant produced:** Persisted `Place`, `MenuItem`, `PlacePhoto`, `Session`, `WantToGo`, `CheckIn` and `Review` now inherit `BaseEntity`; its parameterless constructor assigns a new Guid. `Place.SourcePlaceId` and `MenuItem.SourceItemId` preserve external catalog identifiers while their `Id` values are UUIDs. Personal-place foreign keys now use Guid place IDs. `User` remains `IdentityUser<Guid>` and maps to `AspNetUsers` with its key column named `id`; no `accounts` table was added. Updated EF key/FK/index/audit mappings and both schema documents.
- **Changed:** Replaced persisted entity-specific key properties with inherited `Id`; changed place references from source strings to Guid FKs; changed the `want_to_go` primary key from `(account_id, place_id)` to `id` while retaining a unique constraint on `(account_id, place_id)`. Updated the model tests to check Guid keys, the Identity mapping, and that uniqueness constraint.
- **Removed:** The separate `Account` table/entity, source-string place/menu primary keys, and entity-specific `PhotoId`, `SessionId`, `CheckInId`, and `ReviewId` keys. No migration or database operation was performed.
- **How we found the problem:** The persisted entities and schema still used source strings or separate key properties, and `WantToGo` used a composite primary key, while the requested model uses Guid `Id` values from `BaseEntity`.
- **Evidence:** Full solution tests passed (142 tests); Release build with warnings treated as errors succeeded with 0 warnings. Updated docs/database/schema.md and docs/database/feature-diagrams.md. The separate catalog API read model was left unchanged.
- **Rejected:** No separate accounts entity/table; no migration or live database change.
- **Led to rules-file line:** none.

## 2026-12-08 — F1 endpoint contract drafts

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Drafting one contract per Feature 1 endpoint.
- **Task given:** Create endpoint-specific contracts for F1 place filters, place
  search and place details, with one contract corresponding to each endpoint.
- **Sources read:** F1 specification, PA2 Places contract, current Places API
  implementation and the existing persistence model/migration.
- **What the assistant produced:** Added proposed contracts for
  `GET /places/filters`, `GET /places` and `GET /places/{placeId}` under
  `docs/contract/feature-1/`; linked them from the F1 specification and clarified
  that the PA2 contract remains the implementation baseline pending F1 review.
- **Changed:** Added the three F1 contract drafts and updated the F1
  specification's contract links and migration note. The drafts remain proposals
  for team review, not approved or implemented API behavior.
- **Rejected:** No replacement of the PA2 contract or implementation was included;
  the same-route F1 transition remains a proposal pending team review.
- **Not changed:** The PA2 contract, endpoint implementation, tests, database
  schema and migrations were not changed as part of contract drafting.
- **Evidence:** `docs/contract/feature-1/get-places-filters.md`,
  `docs/contract/feature-1/get-places.md`,
  `docs/contract/feature-1/get-place-detail-placeId.md` and
  `docs/Specs/feature-1-places-search-and-details.md`. No executable tests or
  migrations were run for the documentation-only contract work.

## 2026-12-08 — Align F1 storage docs with the single PO dataset

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Aligning the F1 specification and shared database
  diagrams with the current three-table F1 model.
- **Task given:** Remove `catalog_metadata` from the F1 diagram because F1 uses
  one PO dataset, and correct the F1 specification's Data section so it does not
  present speculative tables as current storage.
- **Sources read:** `AppDbContext`, current F1 schema and feature diagrams, F1
  specification, and the existing AI log. `AppDbContext` exposes `Places`,
  `MenuItems` and `PlacePhotos` as F1 DbSets.
- **What the assistant produced:** Removed the proposed `catalog_metadata`
  entity from the consolidated schema and feature diagrams, updated the
  consolidated table count from 23 to 22, and revised the F1 Data section to
  distinguish the three relational tables from PO source files and the
  downstream travel-time matrix. The earlier four-table schema-log entry is
  retained as historical design context; this entry records the subsequent
  user-directed change.
- **Changed:** F1 now documents `places`, `menu_items` and `place_photos` only;
  catalog/import-manifest/version metadata is not represented as a separate
  table. Updated affected schema numbering and F6's catalog-consistency note.
- **Rejected:** A separate catalog-metadata table, persisted import manifest or
  catalog-version history is not part of the one-dataset F1 storage boundary.
- **Not changed:** No application code, tests, database migration, live
  database, PO source file, endpoint contract or PA2 tag was changed. No
  migration or database operation was run.
- **How we found the problem:** The existing F1 diagram and consolidated schema
  included a fourth singleton table, while the current `AppDbContext` exposes
  only the three F1 tables. The F1 Data section also listed publication,
  manifest and photo metadata as separate storage proposals despite the
  single-dataset scope.
- **Evidence:** `docs/database/schema.md`, `docs/database/feature-diagrams.md`,
  `docs/Specs/feature-1-places-search-and-details.md` and
  `src/Infrastructure/Persistence/Contexts/AppDbContext.cs`. Documentation
  checks are recorded in the task response; no application/database tests were
  run.

## 2026-12-08 — Finalize F1 PA3 contract review decisions

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Reviewing and reconciling the F1 endpoint contracts
  before implementation.
- **Task given:** Explain the open F1 contract decisions, capture the user's
  choices, update the related specifications/contracts/schema notes, and record
  the work after the review was complete.
- **Sources read:** F1 specification and its three endpoint contracts, shared
  database schema, F4 agent/tool specification, F6 backend-validator
  specification, `AGENTS.md`, and the existing PA3 activity log.
- **Human decisions recorded:** F1 replaces the PA2 assignment behavior on the
  same routes for PA3; the PA2 tag/snapshot remains unchanged. Availability
  windows match any positive overlap with opening hours and have no
  product-level maximum; F6 still validates actual stops for continuous
  coverage. Inactive places are hidden. Known query-error keys are canonical
  and unknown/disallowed keys use the generic `query` key. Planning requires
  usable hours, a nonnegative ticket/admission price, a complete valid menu,
  and known indoor/outdoor classification; incomplete public places remain
  browsable. Only `planningEligible=true` filters the list. The user also
  accepted the `{value,label}` price-level shape, optional photo wire shape
  with no images until licensed sourcing is approved, and 406 Problem Details
  for unacceptable `Accept` headers.
- **What the assistant produced:** Updated F1's target semantics and examples,
  clarified cross-feature eligibility and stop-validation boundaries, and
  aligned error, visibility, content-negotiation, and wire-format rules.
- **Changed:** `docs/Specs/feature-1-places-search-and-details.md`,
  `docs/contract/feature-1/get-places.md`,
  `docs/contract/feature-1/get-places-filters.md`,
  `docs/contract/feature-1/get-place-detail-placeId.md`,
  `docs/database/schema.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/Specs/feature-6-backend-validator.md`, and this append-only log.
- **Rejected:** A separate `/v2` route, continuous-opening coverage as the
  F1 search-window rule, a `planningEligible=false` list filter, and reflecting
  arbitrary query keys in error responses.
- **Not changed:** No endpoint implementation, tests, database migration,
  live database, PO dataset, current PA2 implementation, PA2 contract/tag, or
  root README was changed. Photo acquisition remains subject to licensed-source
  approval. No test suite was run because this was documentation-only work.
- **Evidence:** The F1 spec and contracts listed above, `docs/database/schema.md`,
  and the directly dependent F4/F6 specifications. `git diff --check` was run
  after the documentation edits.

## 2026-12-08 — Create Feature 1 implementation plan

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Planning the implementation of Feature 1 places search
  and details.
- **Task given:** Create a detailed implementation plan based on the reviewed
  Feature 1 specification/contracts and current repository structure; keep the
  plan scoped to Feature 1 and record the planning work here.
- **Sources read:** Feature 1 specification and its three endpoint contracts,
  database schema, current Places API/catalog/application code, EF entities and
  migration, PO dataset README, frontend routes, existing Places HTTP contract
  tests, repository test scripts, and architecture documentation.
- **Human decision recorded:** Keep the plan and filename specific to Feature 1.
  The next implementation sequence is contract tests first, then implementation
  against those tests.
- **What the assistant produced:** A phased plan covering contract tests,
  catalog/read-model and eligibility, PO data import/read adapter, all three
  F1 endpoints, anonymous frontend flow, acceptance checks, and focused commit
  boundaries.
- **Changed:** Added
  `docs/implementation/feature-1-places-implementation-plan.md` and appended
  this entry.
- **Rejected:** Expanding this plan to implementation work outside Feature 1.
- **Not changed:** No endpoint implementation, tests, database, migration,
  live data import, deployment, commit, or push. No tests were run because this
  work was documentation-only.
- **Evidence:** The new Feature 1 implementation plan and the referenced F1
  specification/contracts. The plan was checked for milestone/other-feature
  framing and trailing whitespace.

## 2026-12-08 - Write Feature 1 HTTP contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Test-first HTTP contract coverage for Feature 1 places.
- **Task given:** Add contract tests for the three reviewed F1 places endpoints
  before beginning endpoint implementation.
- **Sources read:** The three F1 endpoint contracts, existing Places HTTP test
  host and fake catalog, current Places domain model, and existing HTTP
  contract tests.
- **What the assistant produced:** Added
  `tests/AITravelPlanner.ContractTests/Feature1PlacesHttpContractTests.cs`.
  The tests cover the F1 list, filter-options, and detail response contracts;
  source IDs; public incomplete records and planning eligibility; filtering
  and pagination; nondisclosing detail 404s; query errors; Accept handling;
  cache/media-type headers; and catalog-read failures.
- **Changed:** Fixed a compile-time xUnit attribute conflict by retaining
  `[Theory]` on the parameterized test. The targeted test project compiled and
  ran 18 F1 cases; all 18 currently fail against the existing PA2-shaped
  implementation, so this is red test-first evidence, not a passing
  implementation result.
- **Not changed:** No endpoint or domain implementation, existing test,
  database migration, live database, or dataset was changed. Opening-window
  overlap and boundary cases are deferred: the current fake/domain seam only
  exposes placeholder string hours and cannot represent the contract's weekly
  hours object without inventing a storage format. The long-window request
  test checks acceptance of a multi-day query against an empty catalog; it
  does not claim overlap behavior is tested.
- **Evidence:** The new test class and the targeted
  `dotnet test` run filtered to `Feature1PlacesHttpContractTests` (18 failed,
  0 passed). No implementation or full-suite result is claimed.

## 2026-12-08 — Implement Feature 1 Places search and details

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Implemented the reviewed Feature 1 places API and
  anonymous browse/detail experience.
- **Task given:** Implement F1 against the approved specification, three HTTP
  contracts, implementation plan, and tests-first decision.
- **Sources read:** F1 specification and endpoint contracts, implementation
  plan, current minimal API/application/EF model, PO dataset and README,
  frontend routing and package configuration, and repository check scripts.
- **What the assistant produced:** Added the F1 list, filter-options, and
  source-ID detail endpoints; typed catalog/response models; public visibility
  and planning-eligibility evaluation; query validation, pagination, and
  recurring weekly-hours overlap; an EF-backed catalog adapter; and an
  explicit validated/transactional PO dataset importer. Added anonymous React
  list/detail pages, typed API calls, filter and error states, and a local Vite
  proxy. Updated F1 HTTP contract coverage and replaced the superseded
  PA2-fixture registration test with a check for the persistent catalog and
  explicit importer registrations.
- **Changed:** Updated
  `docs/implementation/feature-1-places-implementation-plan.md` with the
  implementation and verification status. No F1 behavior or contract was
  revised during implementation.
- **Validation:** The repository type, lint, format, and full test scripts
  passed. The full suite passed 4 architecture tests and 132 contract tests.
  The frontend production build passed; frontend lint reported one existing
  warning in `PrototypeStateContext.tsx`. The explicit PO validator accepted
  the shipped 150-place/602-menu datasets. A local browser smoke check rendered
  the anonymous Places page and unavailable-service state while the API was
  not running.
- **Not changed:** No migration, database import, database access, deployment,
  commit, or push was performed. The PostgreSQL importer transaction/read
  integration and catalog-backed browser flow remain unverified; they require
  an approved database setup and import.
- **Evidence:** `src/Application/Places/`, `src/Domain/Places/`,
  `src/Infrastructure/Places/`, `src/WebApi/Places/`,
  `src/WebFrontend/src/apis/places.ts`,
  `src/WebFrontend/src/pages/PlacesPage.tsx`,
  `src/WebFrontend/src/pages/PlaceDetailPage.tsx`,
  `tests/AITravelPlanner.ContractTests/Feature1PlacesHttpContractTests.cs`,
  and `docs/implementation/feature-1-places-implementation-plan.md`.
- **Led to rules-file line:** none.

## 2026-12-08 — Align group-only planning docs with reusable groups

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Updated planning-flow, architecture, and database
  documentation after the user clarified that a group can be reused across
  plans, including solo plans.
- **Task given:** Reconcile the earlier “new group per plan” interpretation
  with the intended flow: accounts can join an invited group or create a
  one-member group, select a group for planning, and reuse it for later plans.
  Also clarify whether the project defines a per-account plan limit.
- **Sources read:** F3–F8 specifications, `docs/ARCHITECTURE.md`,
  `docs/database/schema.md`, the translated F4 copy and UI prompt under
  `knowledge/Specs/`, `knowledge/plan.md`, and the translated project brief.
- **What the assistant produced:** Updated F3–F7 planning/group rules and
  architecture wording; revised the planning-session schema so `group_id` is
  required but not unique; updated the Mermaid relationship to one group per
  planning session and multiple sessions per group; removed legacy
  `budget_mode` and `personal_budget_vnd` fields from that diagram; and revised
  the local Vietnamese F4 translation, UI prompt, and personal plan.
- **Changed:** Replaced the previous new-group-per-plan assumption with group
  reuse across distinct planning sessions. The documented project requirements
  do not specify a one-plan-per-account limit or a maximum group size. The
  scope-conflict note remains because the course brief describes both
  individual and group budgeting, while this proposed product flow is
  group-only.
- **Not changed:** No source code, tests, official course brief/rubric,
  database migration, database contents, or deployment was changed. The
  `knowledge/` files are local working copies and are ignored by Git.
- **Validation:** `git diff --check` passed. Targeted searches confirmed the
  schema diagram no longer contains the legacy budget-mode fields or a unique
  group binding, and the reviewed documents no longer require a new group for
  each plan. No tests were run because this was documentation-only work.
- **Evidence:** `docs/ARCHITECTURE.md`,
  `docs/Specs/feature-3-groups-invitations-and-budgets.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`,
  `docs/Specs/feature-6-backend-validator.md`,
  `docs/Specs/feature-7-manual-planning.md`,
  `docs/Specs/feature-8-collaborative-schedule-editing.md`,
  `docs/database/schema.md`, and the local `knowledge/` files noted above.
  No commit, push, or PR was created.
- **Led to rules-file line:** none.

## 2026-12-10 — F3 groups and invitations UI preview

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Frontend UI for the three supplied F3 HTML mockups:
  My groups, group detail/budgets, and invitation acceptance.
- **Task given:** Build the F3 UI from the provided mockup files before
  reviewing the feature specification or drafting endpoint contracts.
- **Sources read:** The three HTML mockups in the user's Downloads folder,
  existing React Router/authentication and signed-in page patterns, frontend
  styles, and the previously clarified group-reuse behavior.
- **What the assistant produced:** Added protected `/groups`,
  `/groups/:groupId`, and `/group-invitations/:token` routes; a group list with
  active-group selection and create-group dialog; group detail with creator
  versus member budget permissions, cap editing, invitation controls, and
  loading/error/conflict preview states; and an invitation preview with
  explicit join, already-joined, expired, revoked, and failed-join states.
  Added signed-in navigation links to Groups. The screens state that sample
  data and changes are local-only; a group can be reused across multiple
  plans.
- **Changed:** None.
- **Rejected:** None.
- **Not changed:** No F3 API client, backend endpoint, contract, specification,
  persistence, or database migration was implemented. The invitation token and
  all group/member/budget data are samples; joining and edits are not persisted.
  No AI log was written before the user pointed out this omission; this entry
  records the UI task afterward.
- **Validation:** `npm ci` installed declared frontend dependencies.
  `npm run build` passed with `VITE_API_BASE_URL=https://localhost:7204`.
  `npm run lint` passed with the existing
  `PrototypeStateContext.tsx` Fast Refresh warning. Browser smoke checks used
  a mocked `/api/me/profile` response and verified group listing, member-only
  cap editing, one-member group creation, invitation join confirmation, and
  the role-specific hidden group-total editor. `git diff --check` passed.
- **Evidence:** `src/WebFrontend/src/App.tsx`,
  `src/WebFrontend/src/components/GroupsHeader.tsx`,
  `src/WebFrontend/src/pages/GroupsPage.tsx`,
  `src/WebFrontend/src/pages/GroupDetailPage.tsx`,
  `src/WebFrontend/src/pages/GroupInvitationPage.tsx`,
  `src/WebFrontend/src/pages/groups.css`,
  `src/WebFrontend/src/pages/MyPlacesPage.tsx`, and
  `src/WebFrontend/src/pages/ProfilePage.tsx`. No commit, push, or PR was
  created.
- **Led to rules-file line:** none.

## 2026-12-10 — F3 decisions, specification alignment, and API contracts

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** F3 groups, invitations, and budget contract preparation.
- **Task given:** Update the F3 specification files, write the endpoint contracts,
  and record the user's decisions and the assistant's work in this AI log.
- **Sources read:** The English F3 specification, local Vietnamese F3 knowledge
  specification, F1/F2 endpoint-contract patterns, F4/F6/F7 specifications,
  consolidated database schema and feature diagrams, existing F3 UI preview,
  and repository documentation conventions.
- **User-selected decisions recorded:** Group-only planning; solo planning uses
  a one-member group; groups can be reused across plans; maximum 8 memberships
  including creator; members see display name/role/cap but not email or joined
  time; invitation links are multi-use for 7 days with one active link per
  group; revision starts at 1 and changes only for real membership/cap/total
  changes; `expectedRevision` for budget writes; block F4/F7 creation until
  total and all caps are configured; VND 0–1,000,000,000 with zero distinct
  from null; recheck account/membership on protected requests; clear invalid
  active-group selection; no automatic creator transfer; mutations use
  `Idempotency-Key`.
- **Additional choices confirmed in this task:** Put the invite secret in a URL
  fragment and POST it in JSON after preview/explicit action; use
  `/groups/{groupId}/members/me/cap` so clients cannot choose another member;
  keep idempotency receipts for 24 hours; preserve a ready group for its active
  members if its creator is disabled, without transferring creator; encrypt
  receipt response bodies so a same-key retry can replay an invitation URL
  without storing the token in plaintext.
- **What the assistant produced:** Aligned the English F3 spec and local
  Vietnamese F3 copy; added shared F3 contract conventions plus contracts for
  11 operations (including a read-only invitation-preview operation needed for
  the explicit-join flow); updated the database schema and F3 diagram for
  encrypted 24-hour mutation receipts; aligned F4/F7 not-ready responses and
  F6 membership-change behavior with F3.
- **Assistant-derived contract details to review before implementation:**
  1–80-character trimmed group names (matching the existing UI limit);
  invitation preview is unauthenticated/read-only and does not expose budgets or
  members; cap `null` explicitly unsets that member's cap; a full group cannot
  create/rotate an invitation; group lists are unpaginated; unknown/nonmember
  group detail is nondisclosing `404`; malformed/unknown invitation tokens are
  nondisclosing `404`. The course-brief mismatch for group-only planning remains
  pending product-owner/instructor approval.
- **Changed:** Replaced the stale F3 “contracts deferred” text and unresolved
  technical proposals with the selected decisions and endpoint references.
  Added ACs for capacity/member privacy and token/idempotency handling. F4/F7
  reject an unready group before creating a run/draft with
  `422 budget-not-configured`; F6 returns `409 planning-context-changed` when
  membership differs from the planning-session start snapshot, while cap/total
  changes are checked against current values.
- **Rejected:** Did not put invitation secrets in path/query URLs or accept a
  caller-supplied member ID for cap edits. No creator transfer, leave/kick/
  delete workflow, or claim of full course-brief compliance was added.
- **Not changed:** No frontend/backend source code, tests, live database,
  migration, deployment, commit, push, or PR. The `knowledge/` Vietnamese spec
  is Git-ignored and remains a local working copy. The existing sample UI route
  still needs reconciliation with the fragment-based URL before API integration.
- **Validation:** `git diff --check` and relative Markdown-link checks passed.
  Stale deferred-contract markers were not found in the updated F3 documents.
  Documentation only; no automated product tests were run. No commit, push,
  or PR was created.
- **Evidence:** `docs/Specs/feature-3-groups-invitations-and-budgets.md`,
  local `knowledge/Specs/feature-3-groups-invitations-and-budgets.vi.md`,
  `docs/contract/feature-3/`, `docs/database/schema.md`,
  `docs/database/feature-diagrams.md`, and the F4/F6/F7 specification files.
- **Led to rules-file line:** none.

## 2026-12-10 — Create Feature 3 implementation plan

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Planning the implementation of Feature 3 groups,
  invitations, and budgets.
- **Task given:** Create a detailed F3 implementation plan based on the
  reviewed specification, contracts, and existing repository patterns.
- **Sources read:** The F3 specification and endpoint contracts, consolidated
  database schema, F1 implementation plan, backend persistence/authentication
  and API patterns, F3 frontend pages/API client, existing contract-test
  patterns, and repository validation scripts.
- **Human decisions recorded:** No new product decision was made. The plan
  marks unresolved assistant-derived contract details, the group-only scope
  mismatch with the course brief, receipt-encryption key lifecycle, isolated
  PostgreSQL test strategy, and migration review/application as gates before
  implementation.
- **What the assistant produced:** A phased plan covering repository baseline
  and review gates; tests-first HTTP and application coverage; domain and EF
  persistence; commands, queries, idempotency, and API endpoints; F4/F6/F7
  integration; frontend API integration; verification; and suggested commit
  boundaries.
- **Changed:** Added
  `docs/implementation/feature-3-groups-implementation-plan.md` and appended
  this entry.
- **Rejected:** Starting F3 implementation or applying a database migration
  before the documented review gates are resolved.
- **Not changed:** No source code, tests, database, migration, deployment,
  commit, push, or PR. No automated tests were run because this was
  documentation-only work.
- **Validation:** The plan's trailing-whitespace scan and relative
  Markdown-link check passed. `git diff --check` passed for tracked changes;
  the newly added, untracked plan was separately scanned for trailing
  whitespace.
- **Evidence:** `docs/implementation/feature-3-groups-implementation-plan.md`,
  the F3 specification/contracts, and the repository patterns listed above.
- **Led to rules-file line:** none.

## 2026-12-10 — LangGraph worker and planning JSON formats

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Documenting the Python LangGraph worker, RabbitMQ
  boundary, candidate proposal JSON, itinerary JSON, and human review formats.
- **Task given:** The user asked for the Python functions to build for a
  LangGraph service listening to RabbitMQ messages from ASP.NET, and then
  requested JSON formats for scored candidates, itinerary planning, candidate
  confirmation, and the draft before and after the user's Save edits.
- **Human decisions recorded:** The user chose to store the candidate proposal
  in a JSON file managed by the Python service and requested that all group
  members receive the same selected item at each stop.
- **What the assistant produced:** Added a Python worker function inventory
  and RabbitMQ responsibilities; candidate output with per-member scores,
  reasons, and a day framework; an itinerary example with uniform item
  selections for all members; a post-confirmation JSON fragment; and before/
  after JSON examples for review and Save.
- **Changed:** Updated `docs/ai-travel-planner-langgraph-flow.md` with the
  requested contracts and examples. The documentation keeps run metadata and
  confirmation state in the database while describing the candidate proposal
  JSON file in private durable storage.
- **Not changed:** No Python service, RabbitMQ configuration, database schema,
  migrations, or runtime code was implemented or changed.
- **Validation:** The candidate and itinerary examples, including the
  before/after Save payloads, parsed as JSON. Checks confirmed day-framework
  references point to candidate places and selected item IDs are the same for
  all example travelers at each stop. `git diff --check` passed. No test suite
  was run because these changes were documentation-only.
- **Evidence:** `docs/ai-travel-planner-langgraph-flow.md`.
- **Led to rules-file line:** none.

## 2026-12-11 — Unify the Feature 1 Places UI with the shared design system

- **Tool / model:** Cursor Agent / Claude Opus 4.6.
- **Part of the work:** PA3 interface polish for Feature 1 (Places catalog
  and place detail) so it matches the Profile/Groups screens.
- **Task given:** The user asked to fix the F1 interface to be consistent with
  the other features, to open Google Maps when a location is clicked, to
  correct the app being stuck on `/profile` with no way back to Places, and to
  use the `/profile` color theme.
- **Sources read:** `App.tsx`, `PlacesHeader.tsx`, `BrandHeader.tsx`,
  `GroupsHeader.tsx`, `SignOutButton.tsx`, `ProfilePage.tsx`, `PlacesPage.tsx`,
  `PlaceDetailPage.tsx`, `App.css`, `pages/groups.css`, `pages/places.css`,
  and `index.css` (design tokens).
- **What the assistant produced:** Rewrote `PlacesHeader` to reuse the shared
  `profile-header` structure and pill navigation (route-aware active item,
  Sign out when authenticated, Sign in otherwise). Changed the root route from
  `/profile` to `/places`. Replaced the non-clickable "Places" placeholder in
  the Profile navigation with a real link. Converted every hard-coded hex color
  in `places.css` to the shared design tokens from `index.css`, normalized page
  width and padding, wrapped the place detail content in a white sheet panel,
  and removed the now-unused legacy header CSS. The existing "View on map"
  Google Maps link in the detail sidebar was kept.
- **Changed:** `src/WebFrontend/src/components/PlacesHeader.tsx`,
  `src/WebFrontend/src/pages/PlacesPage.tsx`,
  `src/WebFrontend/src/pages/PlaceDetailPage.tsx`,
  `src/WebFrontend/src/pages/places.css`, `src/WebFrontend/src/App.tsx`, and
  `src/WebFrontend/src/pages/ProfilePage.tsx`.
- **Rejected:** The bespoke dark Places header with a gold-underline nav and
  separate Register/Sign in buttons was not kept, and the root redirect to
  `/profile` was removed. No existing test, validator, or API contract was
  changed to make the work pass.
- **Not changed:** No backend, API contract, database, migration, dependency,
  or test change. No commit or push was performed for this task.
- **Validation:** `npm run lint` (oxlint) passed with one pre-existing Fast
  Refresh warning in `PrototypeStateContext.tsx`; `npx tsc -b` passed;
  `scripts/check-lint.sh` and `scripts/check-types.sh` both exited 0. There are
  no automated frontend UI tests in the repository, so the visual result was
  not verified by an executable test.
- **Evidence:** The six changed frontend files, `index.css` token definitions,
  and the lint/type-check output.
- **Led to rules-file line:** none.

## 2026-12-11 — Import the PO dataset for local testing

- **Tool / model:** Cursor Agent / Claude Opus 4.6.
- **Part of the work:** Local test data for Feature 1 (Places).
- **Task given:** The user asked whether the `atp-data-export/` dataset from the
  Project Owner should be imported for testing, then asked to import it and
  record this work in the AI log.
- **Sources read:** `src/WebApi/Program.cs` dataset command handling,
  `src/Infrastructure/Places/PlaceDatasetImporter.cs`, `atp-data-export/places.json`,
  and `atp-data-export/menu_items.json`.
- **Human decision recorded:** The user explicitly approved importing the PO
  dataset into the local database after being told this writes to the database.
- **What the assistant produced:** Validated the dataset read-only, imported
  150 places and 602 menu items, and verified the result through the running API.
- **Changed:** Local PostgreSQL data only: places and menu items from the PO
  export were inserted or updated. No source code, test, migration, or
  configuration file was changed by this task.
- **Rejected:** No migration was run and no schema change was made. Importing
  was not done without the user's approval.
- **Not changed:** `atp-data-export/` files were read only. The importer is
  idempotent (it matches places by source ID and updates existing rows), so it
  can be rerun safely, but it was run once here.
- **Validation:** `--validate-po-dataset` reported "The PO place and menu
  datasets are valid for import." The import command reported success. A
  temporary local API instance returned `200` with `"totalItems":150`, place
  `p001` (War Remnants Museum), and populated category/district filter options;
  it was stopped after the check. The developer frontend and backend servers
  were not running at verification time, so the browser page itself was not
  rechecked; `--no-build` was used because the running backend had locked the
  build output earlier.
- **Evidence:** The import command output, `/places` and `/places/filters`
  responses, and `atp-data-export/places.json` plus `menu_items.json`.
## 2026-12-11 - RabbitMQ event infrastructure and PlannerAgent foundation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Adding RabbitMQ infrastructure to the ASP.NET backend,
  then creating and integrating the initial Python PlannerAgent service.
- **Task given:** The user requested one RabbitMQ direct exchange with routing
  keys, clarified that the outbox job should dispatch domain events to MediatR
  handlers (where RabbitMQ publication can be handled), and asked for a retry
  policy. The user then requested an infrastructure-only Python service using
  FastAPI, aio-pika, LangGraph, Docker Compose, OpenTelemetry, and tests; asked
  to move it to `src/PlannerAgent`; requested that its tests be added to CI;
  and requested commit and push.
- **Human decisions recorded:** The user selected a Quartz outbox job publishing
  domain events through MediatR rather than having the outbox job publish to
  RabbitMQ. For handler failures, the user selected up to three retries per job
  execution with backoff, leaving exhausted messages pending for the next run.
  The user requested that the Python service remain a foundation only, without
  travel-planning behavior or unreviewed Core System contracts.
- **What the assistant produced:** Added an `IEventBus` RabbitMQ publisher for a
  single durable direct exchange and event-type routing keys. Replaced the
  hosted outbox dispatcher with a non-concurrent Quartz job that deserializes
  outbox events and publishes them to MediatR; added capped Polly retries with
  exponential backoff for handler failures. Created the Python project as
  `src/PlannerAgent` with FastAPI health/readiness endpoints, Pydantic settings,
  aio-pika connection/publisher/consumer infrastructure, placeholder routing
  keys and event schemas, a placeholder LangGraph, a configuration-only
  `CoreClient`, OpenTelemetry setup, Docker Compose, documentation, and tests.
  Updated CI to lint the Python project and run its tests with a RabbitMQ
  service container, including the publish/consume integration test.
- **Changed:** Added the .NET RabbitMQ event bus and Quartz/MediatR outbox
  processing; added the Python project under `src/PlannerAgent`; updated
  `.github/workflows/ci.yml` and the PlannerAgent README.
- **Not changed:** No consumer business handler, travel-planning behavior,
  prompts, LangGraph planning nodes, Core API calls, or final Core event
  payload contracts were implemented. RabbitMQ event payloads remain
  placeholders. No database migration or live database change was made.
- **Validation:** The .NET Release build passed with warnings as errors and
  all 165 solution tests passed. The repository Bash wrappers were unavailable
  in the Windows environment (`/bin/bash` was missing); direct .NET build and
  test commands were used. In the Python 3.12 Docker environment, Compose
  started RabbitMQ and PlannerAgent healthy, `/health` and `/health/ready`
  returned successfully, Ruff lint and format checks passed, and all 7 Python
  tests passed with the RabbitMQ integration test enabled. The validation
  containers were stopped afterward; the RabbitMQ data volume was preserved.
- **Evidence:** `src/Infrastructure/EventBus/`,
  `src/Infrastructure/BackgroundJobs/OutboxProcessingBackgroundService.cs`,
  `src/PlannerAgent/`, and `.github/workflows/ci.yml`. The implementation
  commits `a1ca432` and `138ec8a` were pushed to `spec/feat-4` and are included
  in merge commit `0485980` on `main` (PR #48).
- **Led to rules-file line:** none.

## 2026-12-11 - Single-endpoint F4 MCP tool contract

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Drafting one HTTP endpoint contract for four
  run-scoped Feature 4 MCP functions.
- **Task given:** The user requested contracts for `get_travel_time`,
  `get_weather`, `compute_cost`, and a plan-validation function, specifying
  that all functions should be exposed through one endpoint. The user chose a
  body-discriminator request shape and confirmed the existing canonical tool
  name `validate_plan`.
- **Human decisions recorded:** One `POST /mcp/tools` endpoint dispatches one
  tool per request using `toolName` in the JSON envelope. The canonical
  validation tool name remains `validate_plan`; `validation_plan` is not an
  accepted alias.
- **What the assistant produced:** Added a draft contract with a shared request
  envelope, per-tool argument/result examples, authenticated run-context
  requirements, processing and response rules, Problem Details errors,
  collection ordering, retry/idempotency behavior, security constraints,
  compatibility guidance, and implementation decisions still requiring
  confirmation.
- **Changed:** Added `docs/contract/feature-4/post-mcp-tools.md` and linked it
  from the seven-tool section of
  `docs/Specs/feature-4-agent-through-seven-tools.md`.
- **Not changed:** No endpoint, MCP server, tool implementation, authentication
  mechanism, weather provider mapping, or runtime behavior was added. The
  Python-to-Core authentication mechanism and exact weather/result mappings
  remain unresolved for implementation review.
- **Validation:** `git diff --check` passed. No tests were run because this was
  documentation-only work.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md` and
  `docs/Specs/feature-4-agent-through-seven-tools.md`.
- **Led to rules-file line:** none.

## 2026-12-12 - PlannerAgent event dispatcher replacement

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Python PlannerAgent RabbitMQ integration-event handling.
- **Task given:** The user requested removing Diator and the custom mediator in
  favor of an `EventDispatcher` that registers an event name, Pydantic event
  model, and handler class, then validates and dispatches the message body.
- **Human decisions recorded:** Keep three concrete planning event routes and
  use the requested class-based dispatcher. The completed-event handler's
  email/notification actions remain sample `print` callbacks, not real
  integrations.
- **What the assistant produced:** Added `EventDispatcher`; converted the
  planning events to Pydantic models validated from the RabbitMQ body; wired
  three route/model/handler registrations in FastAPI startup; removed Diator
  and the custom mediator; retained the sample completed-event handler.
- **Changed:** `src/PlannerAgent/app/messaging/event_dispatcher.py`,
  `events.py`, `integration_event_handlers.py`, `main.py`,
  `pyproject.toml`, `tests/test_events.py`,
  `tests/test_integration_events.py`, and `README.md`. The related Python
  messaging/configuration changes in this worktree are included in the same
  implementation scope.
- **Not changed:** No real email or notification provider, confirmed
  event-specific business payload contract, database write, or database
  migration was added. The live RabbitMQ integration test was not run.
- **Validation:** PlannerAgent tests passed (11 passed, 1 skipped); Ruff check,
  Ruff format check, and `git diff --check` passed.
- **Evidence:** The listed PlannerAgent dispatcher, event, handler, startup,
  test, and README files.
## 2026-12-12 — Split the three Graph 1 MCP tool contracts

- **Tool / model:** Claude / Cursor Agent mode.
- **Part of the work:** Feature 4 MCP tool contracts for the three Graph 1
  candidate-discovery tools, extracted from the shared endpoint contract.
- **Task given:** Write three separate contract files under
  `docs/contract/feature-4` for `get_profile`, `search_places`, and `get_menu`
  instead of editing `post-mcp-tools.md`; record the decisions and amendments at
  the end of each file; add three Vietnamese translations under
  `knowledge/contract/feature-4`; then record this log entry and name the
  commit.
- **Sources read:** `docs/contract/feature-4/post-mcp-tools.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/ai-travel-planner-langgraph-flow.md`,
  `docs/contract/feature-1/get-place-detail-placeId.md` and `get-places.md`,
  `docs/database/schema.md` (`planning_sessions`, `planning_members`,
  `agent_runs`), `knowledge/travel-eval/eval.mjs` and its `README.md` (the
  tool-log structure table and the 80% correct-structure target),
  `atp-data-export/places.json`, and the existing entry format in this log.
- **Human decision recorded:** Three decisions were settled before writing.
  (1) Tool arguments adopt the evaluation's tool-log vocabulary — `place`,
  `type`, `setting`, `date`, `time` — instead of the catalog vocabulary
  `placeId`, `category`, `indoorOutdoor`, and `openDuring`. (2) Run identity is
  resolved through the already designed chain `agent_runs.run_id ->
  agent_runs.planning_session_id -> planning_sessions.planning_session_id ->
  planning_sessions.owner_account_id`, so no new table is designed for run
  ownership. (3) The candidate count stays 8–12 and menus are fetched in one
  pooled call instead of one call per place.
- **What the assistant produced:** Three normative per-tool contracts, each with
  purpose, closed arguments, result schema, eligibility or completeness rules, a
  full error table, list ordering, call accounting and log format, retries,
  versions, and a dated decisions-and-amendments section.
  `get_profile` takes a required `member` string where `"group"` returns the
  whole frozen member set read from `planning_members.profile_snapshot`.
  `search_places` accepts only `type`, `district`, `setting`, `priceLevel`,
  `date`, and `time`, returns up to 50 eligible matches sorted by place ID, and
  drops `openDuring`, `pageSize`, and `cursor`. `get_menu` takes `place`, accepts
  the reserved value `"all"` to return the whole candidate pool in one call, and
  always answers with a `places` array.
- **Changed:** Added
  `docs/contract/feature-4/post-mcp-tools-get-profile.md`,
  `post-mcp-tools-search-places.md`, and `post-mcp-tools-get-menu.md`, plus the
  Vietnamese mirrors `knowledge/contract/feature-4/post-mcp-tools-get-profile.vi.md`,
  `post-mcp-tools-search-places.vi.md`, and `post-mcp-tools-get-menu.vi.md`. Added
  a scope note at the top of section 3 in `post-mcp-tools.md` pointing those
  three tools at their new files and marking the old subsections as history. The
  four remaining tools in that document were not rewritten. Introduced one new
  stable error code, `409 no-candidate-pool`, used only by `get_menu`.
- **Rejected:** No catalog vocabulary was kept in the three argument schemas. No
  pagination, page size, or cursor was retained for `search_places`. No
  per-place `get_menu` call pattern was specified. No new persistence table was
  designed for run ownership. No member name, email, account or group
  identifier, price, or secret was placed in a model-visible surface or a log
  example.
- **Not changed:** No endpoint, MCP controller, EF entity, migration, planner
  graph, Python client, or test was written. `PlanningSession`,
  `PlanningMember`, and `AgentRun` remain unimplemented, so the `runId` ownership
  check required by the contracts cannot run yet.
- **Validation:** Checked that the three English contracts and three Vietnamese
  mirrors exist, that the mirror section counts match their English sources, and
  that every relative Markdown link in the six new files resolves to an existing
  file. `grep` found no trailing whitespace in the six files and
  `git diff --check` passed. Documentation only: no build, lint, test, migration,
  or database operation was run.
- **Evidence:** The three English contracts and three Vietnamese mirrors listed
  above, `docs/contract/feature-4/post-mcp-tools.md` section 3, the tool-log
  structure table in `knowledge/travel-eval/README.md`, and the F4 persistence
  design in `docs/database/schema.md`.
- **Led to rules-file line:** none.

## 2026-12-12 — Implementation plan for the three Graph 1 MCP tools

- **Tool / model:** Claude / Cursor Agent mode.
- **Part of the work:** Implementation planning for the Feature 4 MCP tools
  `get_profile`, `search_places`, and `get_menu`, written in the same style as
  the Feature 1 and Feature 3 implementation plans.
- **Task given:** Write an implementation plan for the three tools following
  `docs/implementation/feature-3-groups-implementation-plan.md` and
  `docs/implementation/feature-1-places-implementation-plan.md`, add a
  Vietnamese version with tables under `knowledge`, record this log entry, and
  wait for approval before writing code.
- **Sources read:** The three F4 tool contracts and the shared
  `post-mcp-tools.md`, the F4 specification, `docs/database/schema.md`,
  `docs/implementation/feature-1-places-implementation-plan.md` and
  `feature-3-groups-implementation-plan.md`, `src/Application/Places/ListPlaces.cs`,
  `IPlaceCatalog.cs`, `src/Infrastructure/Places/EfPlaceCatalog.cs`,
  `src/Domain/Entities/Place.cs`, `src/WebApi/Program.cs`,
  `src/WebApi/Abstractions/ApiController.cs`, `src/WebApi/appsettings.json`,
  `src/PlannerAgent/app/integrations/core_client.py`, the contract-test project
  inventory, and the evaluation's `notCandidate` rule in
  `knowledge/travel-eval/eval.mjs`.
- **Human decision recorded:** None yet. The plan is submitted for review and
  deliberately stops before implementation. Six decisions are listed as gates:
  the `search_places` eligibility correction, where the candidate pool is
  stored, migration approval, the run-creation boundary, the MCP secret's
  lifecycle, and the tool-call counter lifetime.
- **What the assistant produced:** Added
  `docs/implementation/feature-4-mcp-tools-implementation-plan.md` with scope
  and invariants, an observed-baseline table, six review gates, a seven-phase
  delivery sequence with a gate per phase, suggested commit boundaries, a
  completion checklist, and out-of-scope items. Added
  `knowledge/implementation/feature-4-mcp-tools-implementation-plan.vi.md`,
  a Vietnamese reading copy built around tables for scope, baseline, gates,
  phases, commits, and checklist.
- **Findings recorded in the plan:** (1) The `search_places` contract requires
  only usable hours and one menu item for eligibility, but the evaluation's
  `notCandidate` rule also requires a known ticket price, and the existing
  Feature 1 policy already requires hours, ticket price, menu, and a known
  indoor/outdoor classification; reusing Feature 1 is the only way to keep one
  definition, so the contract needs a correction first. (2) `get_menu` with
  `place: "all"` must return the last successful search's pool, but no schema
  column or table stores it, so a decision is required before implementation.
  (3) `PlanningSession`, `PlanningMember`, and `AgentRun` exist in the design
  document but not in code, so the migration is a prerequisite. (4)
  `POST /agent/runs` is unimplemented, so the tools can only run behind a fake
  run context until run creation exists.
- **Changed:** Added the English plan and the Vietnamese reading copy only.
- **Rejected:** No controller, application handler, entity, migration,
  configuration key, Python client, or test was written. No existing contract
  was edited, including the eligibility paragraph that gate 1 asks to correct;
  that change waits for approval. No migration was generated or applied, and no
  secret value was added anywhere.
- **Not changed:** The three F4 tool contracts, `post-mcp-tools.md`, the F4
  specification, the database design documents, the Feature 1 implementation,
  and the PlannerAgent placeholder remain as they were.
- **Validation:** Checked that every relative Markdown link in the plan resolves
  to an existing file, that no line in either new document has trailing
  whitespace, and that both files are valid UTF-8. Documentation only: no build,
  lint, test, migration, or database operation was run.
- **Evidence:** `docs/implementation/feature-4-mcp-tools-implementation-plan.md`,
  `knowledge/implementation/feature-4-mcp-tools-implementation-plan.vi.md`,
  `src/Application/Places/ListPlaces.cs` for the existing eligibility policy,
  `docs/database/schema.md` for the unimplemented planning tables, and
  `knowledge/travel-eval/eval.mjs` for the `notCandidate` rule.
- **Led to rules-file line:** none.

## 2026-12-12 — Settle the six MCP tool decisions and align contracts with the plan

- **Tool / model:** Claude / Cursor Agent mode.
- **Part of the work:** Closing the six review gates of the three-tool MCP
  implementation plan and applying the contract corrections they require.
- **Task given:** Record the six settled decisions, re-check the contracts and
  the implementation plan against them, update both, append this log entry, and
  name the commit.
- **Sources read:** The three F4 tool contracts, `post-mcp-tools.md`, the F4
  specification, `docs/database/schema.md` for `agent_runs.candidates` and
  `agent_runs.confirmed_selection`, the F4 implementation plan and its
  Vietnamese copy, `src/Application/Places/ListPlaces.cs` for the existing
  eligibility policy, and `knowledge/travel-eval/eval.mjs` for the
  `notCandidate` rule.
- **Human decision recorded:** Six decisions were settled.
  1. Planning eligibility reuses the Feature 1 policy unchanged — usable hours,
     known nonnegative ticket price, a valid menu with at least one item, a known
     indoor/outdoor classification, and no planning restriction. No second
     eligibility rule is created for F4.
  2. `get_menu` reads the run's confirmed selection, not the search result and
     not the catalog. The candidate pool and the selection are both recorded on
     `agent_runs`, and an ineligible confirmed place returns an explicit error
     instead of being dropped silently.
  3. Create the required tables, review one additive migration, and do not apply
     it without separate approval.
  4. Scope stays at the three tools and `/mcp/tools`. `POST /agent/runs` and
     LangGraph are not implemented, tests use a fake run context, and the plan
     states that no real planning run can execute end to end yet.
  5. Python sends `X-MCP-Secret-Key`; Core reads `Mcp:SecretKey` and Python reads
     `MCP_SECRET_KEY`. The value stays outside source control, never reaches the
     browser, and production fails closed when it is unset. The secret
     authenticates the service only; Core still resolves the run and checks the
     owner from stored data.
  6. The 12-call counter lives in `agent_runs.tool_calls`, is shared by Graph 1
     and Graph 2 for the whole run, counts every attempt including malformed
     arguments, does not execute call 13, and never retries automatically.
- **What the assistant produced:** Rewrote the `get_menu` contract around the
  confirmed selection: `place` now accepts the reserved value
  `"confirmed-selection"` instead of `"all"`, the scope is read from
  `agent_runs.confirmed_selection`, a call before confirmation returns the new
  stable code `409 no-confirmed-selection`, and a selected place that is no
  longer plannable fails the whole call with `422` instead of being omitted.
  Corrected `search_places` section 4 so eligibility requires a known ticket
  price and the Feature 1 policy, and recorded the earlier eligibility decision
  as superseded rather than deleting it. Updated both Vietnamese tool mirrors to
  match. Replaced the plan's review-gate section with a settled-decisions table,
  removed the proposed `search_place_ids` column because `agent_runs.candidates`
  and `agent_runs.confirmed_selection` already exist, rewrote the `get_menu`
  tests and the Phase 3 step, corrected the call budget to 2 calls in Graph 1 and
  up to 9 in Graph 2, and updated the checklist. Regenerated the Vietnamese plan
  copy with the decision table and the `get_menu` case table. Aligned the
  three tool rows in the F4 specification table and added a note that the
  contract files are normative where the summary table differs.
- **Changed:** `docs/contract/feature-4/post-mcp-tools-get-menu.md`,
  `docs/contract/feature-4/post-mcp-tools-search-places.md`,
  `knowledge/contract/feature-4/post-mcp-tools-get-menu.vi.md`,
  `knowledge/contract/feature-4/post-mcp-tools-search-places.vi.md`,
  `docs/implementation/feature-4-mcp-tools-implementation-plan.md`,
  `knowledge/implementation/feature-4-mcp-tools-implementation-plan.vi.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md`, and
  `knowledge/Specs/feature-4-agent-through-seven-tools.vi.md`.
- **Rejected:** No new argument named `scope` was added, because an extra
  argument lowers tool-structure score; the scope stays a reserved value of
  `place`. No `"all"` scope remains in the contracts. No new `search_place_ids`
  column was added once the existing `candidates` and `confirmed_selection`
  columns were confirmed in the design document. No silent omission of an
  ineligible confirmed place was kept. No `POST /agent/runs`, LangGraph node,
  entity, migration, controller, secret value, or test was added.
- **Not changed:** The `get_profile` contract was already consistent with the
  decisions and was not edited. `post-mcp-tools.md` was not rewritten, and the
  four remaining tools keep that document. No Feature 1 implementation was
  touched, including the private eligibility methods the plan proposes to
  extract later.
- **Validation:** Checked that every relative Markdown link in the edited
  contracts and plan resolves to an existing file, and searched the three
  contracts and the plan for leftover `no-candidate-pool`, `"all"`, and
  `search_place_ids` references; the only remaining matches are decision entries
  that intentionally record the superseded design. Documentation only: no build,
  lint, test, migration, or database operation was run.
- **Evidence:** The two corrected contracts, the two Vietnamese mirrors, the
  updated plan and its Vietnamese copy, the aligned F4 specification rows,
  `docs/database/schema.md` for the two existing `agent_runs` columns, and
  `knowledge/travel-eval/eval.mjs` for the `notCandidate` rule.
- **Led to rules-file line:** none.

## 2026-12-12 — Merge origin/main and review the four-tool MCP implementation

- **Tool / model:** Claude / Cursor Agent mode.
- **Part of the work:** Bringing the teammate's `get_travel_time`,
  `get_weather`, `compute_cost`, and `validate_plan` implementation into the
  three-tool branch so it can serve as the code template for the remaining
  contracts.
- **Task given:** Merge the branch that contains the four remaining tools into
  `feature/f4-agent-tools-profile-search-menu`, then inspect it as a template
  for later documentation and code changes.
- **Sources read:** `origin/main` after PR #53
  (`feat-4/weather_traveltime_computeCost_validatePlan`), the MCP controller
  and service, the MCP application contracts and options, the three new
  entities and their configurations, both migrations, the MCP HTTP contract
  tests and the planning-context persistence test, `post-mcp-tools.md`, the F4
  specification, and the F6 validator rule table.
- **What the assistant produced:** Merged `origin/main` into the branch. The
  merge auto-resolved; the only overlapping hunks were the three-tool rows and
  the contract-file paragraph in the F4 specification, where the settled
  decisions were kept, alongside the incoming `compute_cost` and `validate_plan`
  rows and the MCP configuration paragraph. Removed one accidental
  whitespace-only line that the incoming commit added inside the `schema.md`
  ER diagram.
- **Findings recorded for the follow-up doc/code pass:** (1) The endpoint
  implements exactly the four incoming tools; `get_profile`, `search_places`,
  and `get_menu` return `501 tool-not-implemented`, which matches the settled
  three-tool scope. (2) Wire behavior matches `post-mcp-tools.md`: constant-time
  secret comparison, closed envelope, `200 {toolName, result}`, RFC 9457
  errors, `422` for a missing matrix pair, `429` at the call limit, `no-store`,
  and a 256 KB body limit. (3) Attempt accounting increments
  `agent_runs.tool_calls` through a conditional `ExecuteUpdateAsync` with
  `tool_call_count < 12` before argument validation, so malformed attempts count
  and the thirteenth attempt is rejected without executing. (4) V1–V5 codes and
  the strictly-greater-than-60 outdoor rain rule match the F6 validator table,
  and unknown weather coverage fails outdoor stops closed. (5) Three gaps:
  the endpoint authenticates only the shared service secret and never proves the
  run belongs to an authorized owner, although section 1 and section 4 of
  `post-mcp-tools.md` require an owner check; `500 internal-error` is mapped but
  no catch-all exists, so an unexpected exception escapes the problem+json
  shape; and `AddAgentRuns` creates an `agent_runs` shape that
  `AddPlanningBudgetContext` immediately renames and drops, so the history
  describes a model that never existed. (6) Documentation that the incoming
  branch leaves stale: section 7 of `post-mcp-tools.md` still lists the
  `compute_cost` over-limit flags as an open decision; Phase 2 of the
  implementation plan still says the planning entities and migration are
  missing; and the plan's proposed Phase 1 test file name differs from the
  incoming `McpToolsHttpContractTests.cs`.
- **Changed:** The merge itself, `docs/database/schema.md` (one whitespace-only
  line removed), this entry, and the root `AI-LOG.md` summary entry.
- **Rejected:** No contract, plan, specification, or test was rewritten to make
  the incoming code look correct; no migration was generated or applied; no
  secret value was added, committed, or printed; the incoming test assertions
  were left untouched.
- **Validation:** `dotnet build` succeeded with 0 warnings and 0 errors;
  `dotnet test --no-build` passed 176 tests (4 architecture, 172 contract);
  `bash scripts/check-format.sh`, `bash scripts/check-types.sh`, and
  `bash scripts/check-lint.sh` passed, with one pre-existing frontend
  fast-refresh warning in `PrototypeStateContext.tsx` that this merge does not
  touch. `git diff --cached --check` reports no whitespace errors after the
  cleanup. No database was contacted.
- **Evidence:** `src/WebApi/Controllers/McpToolsController.cs`,
  `src/Infrastructure/Mcp/McpToolService.cs`, `src/Application/Mcp/`,
  `src/Infrastructure/Persistence/Migrations/20261212000000_AddAgentRuns.cs`,
  `src/Infrastructure/Persistence/Migrations/20261212082918_AddPlanningBudgetContext.cs`,
  `tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4PlanningContextPersistenceTests.cs`,
  `docs/contract/feature-4/post-mcp-tools.md`, and
  `docs/Specs/feature-6-backend-validator.md`.
- **Led to rules-file line:** none.

## 2026-12-13 — Reuse shortlist menus after confirmation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Align the plan and contracts with the decision that menu
  retrieval happens once for the candidate shortlist; after user confirmation,
  Graph 2 filters the saved menu snapshot instead of calling `get_menu` again.
- **Decision recorded:** Remove `"confirmed-selection"` and single-place modes
  from the planned `get_menu` contract and implementation. Retain
  `ConfirmedSelection` as user-choice state; it is not a menu-fetch mode.
  Graph 2 uses this selection to filter the saved shortlist menu snapshot.
- **Changed:** F4 specification, LangGraph flow, MCP contract, implementation
  plan, and the local Vietnamese MCP contract reading copy. No application
  code, tests, database, or migrations were changed.
- **Implementation still required:** The current C# handler still uses
  `ConfirmedSelection` for menu retrieval; the candidate-shortlist retrieval,
  proposal persistence, Graph 1 flow, confirmation writer, and Graph 2 snapshot
  filtering are not implemented. Update existing contract tests to the new
  behavior and add handler/graph coverage before removing the old code path.
- **Validation:** `git diff --check` passed. No repository build or test suite
  was run for this documentation/contract decision. No database was contacted.
- **Led to rules-file line:** none.

## 2026-12-13 — Choose JSONB for candidate run state

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Complete the storage-design step for shortlist retrieval and
  explain durable JSONB storage before implementation.
- **Decision:** The user chose PostgreSQL JSONB per run. Design separate
  nullable `candidates` and `candidate_menu_snapshot` fields, alongside the
  existing candidate pool and confirmed selection. Publish candidates for
  confirmation only when the complete snapshot is saved against the same
  proposal; use the confirmed selection to filter it for Graph 2.
- **Changed:** Database design, Graph 1 flow, MCP contract, implementation
  plan, F5 specification, and local Vietnamese Graph 1 reading notes.
- **Remaining:** EF mapping, migration source, persistence, the menu handler,
  confirmation and graph integration, and tests are not implemented. How
  Graph 2 selects menu IDs without exposing menu data to the model needs
  separate resolution.
- **Validation:** Documentation-only change; no application tests were run.
  No database was contacted and no migration was applied.

## 2026-12-13 — Add first shortlist contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Begin the test-first step for shortlist menu retrieval and
  run-scoped JSONB persistence, without modifying the shared database.
- **Changed:** Added a fake-service HTTP test for the shortlist request and
  response shape, a `candidate-proposal-not-ready` HTTP error-mapping test,
  and EF model metadata tests for the two nullable JSONB properties. Existing
  assertions and application behavior were not changed.
- **Validation:** `dotnet build --no-restore` passed without warnings or
  errors. A targeted `dotnet test --no-build` run reported one pass and three
  expected failures: the two EF properties are absent, and the HTTP controller
  maps the new conflict code to 400 rather than 409.
- **Remaining:** The HTTP host uses a fake service and the EF tests inspect
  metadata without a database connection. They do not prove actual menu lookup,
  proposal/snapshot persistence, authorization, confirmation, or Graph 2
  filtering. Those behaviors require further focused tests and implementation.
  Existing tests for the prior contract remain unchanged and need review when
  the intentional contract change is implemented. No database was contacted.

## 2026-12-13 — Implement shortlist menu handler

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Implement the revised `get_menu` behavior and update contract
  tests after the decision to reuse a shortlist menu snapshot.
- **Changed:** Added nullable JSONB EF mappings and migration source, a
  shortlist-only MCP handler and HTTP validation/error mapping, and tests for
  proposal ID validation and all-or-nothing menu construction. Replaced the
  old HTTP expectations for confirmed-selection and single-ID menu modes with
  rejection cases, reflecting the explicitly changed contract. Updated related
  documentation and local reading notes.
- **Validation:** `dotnet build --no-restore` passed with no warnings or errors;
  targeted tests passed 55 cases; `dotnet test --no-build` passed 224 cases.
  `bash scripts/check-format.sh` passed using Git Bash after the default `bash`
  failed due to unavailable WSL. EF reported no pending model changes; its
  10.0.3 tool reported an older-tools warning against runtime 10.0.16.
- **Limitations:** No database was contacted and the new migration was not
  applied. HTTP tests fake the tool service; direct tests cover the shortlist
  and menu-building logic, not the database-backed handler. A trusted proposal
  writer, snapshot persistence, run-owner authorization across orchestration,
  Graph 1/2, and confirmation flow are not implemented or verified end-to-end.

## 2026-12-13 -- Apply candidate menu migration and resolve CI lint

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Apply the candidate proposal/menu snapshot migration, then
  address the CA1861 analyzer finding reported for a candidate-menu test.
- **User review:** The user explicitly approved applying the migration. The
  assistant checked the configured database and pending EF migrations first.
- **Changed:** Applied `20261213101034_AddCandidateProposalAndMenuSnapshot` to
  the configured Supabase database and updated the implementation plan. Reused
  a static expected item-ID array in the test without changing its assertions.
- **Validation:** EF reported successful migration application and listed it
  without the pending marker. Repository lint passed through Git Bash with an
  unrelated frontend Fast Refresh warning. Backend build passed without warnings
  or errors; six focused candidate-menu tests passed.
- **Limitations:** The migration check did not validate the full Graph 1 flow
  or database-backed tool integration. These earlier changes were made before
  the current Graph 1 documentation work.

## 2026-12-13 -- Design Graph 1 and save-only confirmation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Explain the existing agent and RabbitMQ scaffold, propose
  Graph 1 design decisions, document the selected scope, and begin reviewing
  run creation and trusted context.
- **Sources read:** PlannerAgent graph, state, messaging and configuration;
  Feature 4 and 5 specifications; the LangGraph flow and MCP contract; planning
  entities, persistence mappings and group authentication patterns; and
  Google's Gemini model and terms documentation.
- **User decisions:** Use Gemini temporarily for research; persist the user's
  selected and pinned candidates and report them saved without starting Graph 2;
  require a UUID `Idempotency-Key` header for run creation; return `409` with
  `runId` when the same request is already in progress.
- **Changed:** Updated the F4/F5 specifications and LangGraph flow for the
  Graph 1 confirmation boundary and creation idempotency. Corrected the
  LangGraph tool-table examples to match the MCP contract. Added a tracked
  Graph 1 decisions document for the team.
- **Privacy and implementation status:** Gemini Free is restricted to
  synthetic data for this work; no real user profile or secret was sent to the
  model. The design is not an implemented graph. Run creation, trusted context
  snapshot, proposal/snapshot persistence and confirmation remain unimplemented.
- **Validation:** `git diff --check` passed for the documentation changes. No
  tests were run for this documentation work. An existing local change to
  `src/PlannerAgent/app/main.py` was not modified.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`,
  `docs/ai-travel-planner-langgraph-flow.md`, and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Plan Graph 1 implementation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Create an implementation plan for Graph 1 after the design
  and save-only confirmation decisions.
- **Sources read:** Graph 1 decisions, F4 specification and MCP contract,
  existing MCP implementation plan, PlannerAgent scaffold and messaging,
  planning persistence entities, and repository validation scripts.
- **Changed:** Added a plan covering contract reconciliation, run/context
  creation, proposal/snapshot and confirmation persistence, Python/Core and
  Gemini boundaries, graph implementation, messaging/API integration, and
  end-to-end verification. Linked it from the Graph 1 decisions document.
- **Validation:** Checked referenced plan links and `git diff --check`.
  Documentation-only change; no application tests or database operations ran.
- **Limitations:** The plan describes future work, not implemented behavior.
  Graph 1 and its run, proposal/snapshot and confirmation flows remain
  unimplemented.
- **Evidence:** `docs/implementation/feature-4-graph1-implementation-plan.md`
  and `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Align candidate score field

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Begin resolving Graph 1 contracts before writing contract
  tests, and clarify whether contract tests should precede implementation.
- **Sources read:** F4 specification, LangGraph flow, Graph 1 decisions and
  implementation plan, and existing MCP HTTP contract tests.
- **User decision:** Use `scores` for each candidate's member scores in both
  the model proposal and public response, matching the F4 specification.
- **Changed:** Updated the LangGraph response examples and score description,
  documented the chosen field in the decisions file, and updated the plan.
- **Validation:** `git diff --check` passed and the updated documents no longer
  contain `memberScores`. Documentation only; no tests or database operations
  were run. The complete proposal and response contracts remain to be defined
  before their contract tests are written.
- **Evidence:** `docs/ai-travel-planner-langgraph-flow.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Draft Graph 1 candidate data contract

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue contract reconciliation before writing Graph 1
  contract tests, focusing on proposal, stored data and user-facing response.
- **Sources read:** F4 specification, MCP contract, LangGraph flow, Graph 1
  decisions and implementation plan, and the existing candidate-menu validator.
- **User decision:** Use `dayFramework` as the single representation of
  suggested dates and times of day, rather than a separate
  `suggestedTimeOfDay` field on each candidate.
- **Changed:** Added a draft candidate data contract with abbreviated examples
  and open validation questions; updated F4, LangGraph examples, decisions and
  implementation plan. Aligned candidate menu example field names with the MCP
  response and removed an ineligible mixed-setting example.
- **Validation:** The two new JSON examples and the F4 candidate response
  example parsed successfully; referenced contract links and `git diff --check`
  passed. Documentation only; no application tests or database operations ran.
- **Limitations:** Framework coverage/duplication rules, exact closed schemas
  and the model-input allowlist remain open. No contract tests or Graph 1
  implementation were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/ai-travel-planner-langgraph-flow.md`.

## 2026-12-13 -- Define day framework rules

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Apply the approved Graph 1 day framework recommendations to
  the candidate contract and related documentation.
- **User decision:** Include every trip date once with all three slot arrays;
  allow empty slots and unassigned candidates; require at least one assignment;
  reference only proposed candidates and place each at most once.
- **Changed:** Updated the working candidate contract, F4 specification,
  LangGraph flow, Graph 1 decisions and implementation plan, including focused
  test cases for the new rules.
- **Validation:** Documentation-only change; no application tests or database
  operations were run. `git diff --check` was used to verify the changes.
- **Limitations:** The complete closed candidate schemas and model-input
  allowlist still need review before implementation and contract testing.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Limit Graph 1 model inputs

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by resolving the conflict
  over opening data and considering `priceLevel` in model prompts.
- **User decision:** Exclude opening data, including derived opening
  information, and `priceLevel` from Graph 1 prompts.
- **Changed:** Reconciled the candidate and MCP contracts, F4 specification,
  LangGraph flow, decisions and implementation plan. Recorded a proposed
  remaining projection as pending review and clarified that trusted tool
  responses and filters are unchanged.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations were run.
- **Limitations:** The complete model-input allowlist and exact candidate
  schemas remain open. No Graph 1 implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/contract/feature-4/post-mcp-tools.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define Graph 1 planning-data projection

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by proposing the structure
  of the planning data supplied to the model.
- **User decision:** Approved the illustrated trip, member and place fields;
  excluded visited-place history from prompts, without filtering visited places.
- **Changed:** Added the approved projection and its sources to the candidate
  contract; aligned the MCP contract, flow, decisions and implementation plan.
  Distinguished planning data from instructions and repair feedback.
- **Validation:** Documentation-only change; the JSON example was parsed and
  `git diff --check` was used. No application tests or database operations ran.
- **Limitations:** Field bounds and scoring with empty interests remain open;
  no Graph 1 implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/contract/feature-4/post-mcp-tools.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define neutral scores and reason bounds

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue resolving Graph 1 contract decisions.
- **User decision:** Use score `5` and an explanation when a member has no
  interests; require reasons of 1-300 Unicode characters after trimming.
- **Changed:** Recorded the scoring and reason rules, validation limitations
  and focused future tests. Updated an F4 example that referred to a catalog
  description excluded from Graph 1 prompts.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Other schema bounds and exact repair semantics remain open;
  no Graph 1 implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define Graph 1 error format

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing the error
  representation for HTTP failures and failed run reads.
- **User decision:** Use MCP-style Problem Details for HTTP failures and a safe
  `error.code` in a `200` GET of a failed run.
- **Changed:** Documented the error fields, safe details and authorized
  `run-in-progress` extension. Distinguished the public tool-budget error from
  the MCP endpoint's own limit response.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Error type URIs and remaining code mappings are open; no
  implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/contract/feature-4/post-mcp-tools.md`.

## 2026-12-13 -- Define Graph 1 GET schemas

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by completing the run GET
  response shapes and failure-state persistence behavior.
- **User decision:** Approve state-specific closed server schemas, null Graph 1
  warnings, `repairCount` from 0 to 2 and persisted safe failure codes.
- **Changed:** Documented each Graph 1 state, client handling of additive
  fields and explicit reporting if failure-state persistence fails.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Crash recovery and Graph 2 schemas remain open; no
  implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define Graph 1 crash recovery

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing behavior for
  RabbitMQ redelivery and a worker crash during graph execution.
- **User decision:** Use transactional outbox and worker lease/fencing; fail
  an interrupted claimed run instead of automatically rerunning it.
- **Changed:** Documented durable ACK, stale-write rejection, the
  `worker-interrupted` failure code and focused integration-test expectations.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Lease duration, transactions, envelopes and failure HTTP
  mapping remain open; no implementation or contract tests were added.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/implementation/feature-4-graph1-implementation-plan.md` and
  `docs/ai-travel-planner-langgraph-flow.md`.

## 2026-12-13 -- Define Graph 1 concurrency invariants

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by addressing concurrent
  group, profile, catalog and duplicate-request changes.
- **User decision:** Approve consistent context creation, atomic readiness
  checks, protected authorization and consistent catalog/menu capture.
- **Changed:** Documented invariants, the same-key loser behavior and
  integration-test expectations without assuming existing locks are enough.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Exact isolation, locking or versioning and writer coverage
  need design and PostgreSQL race tests; no implementation was added.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/implementation/feature-4-graph1-implementation-plan.md` and
  `docs/contract/feature-4/graph1-candidates.md`.

## 2026-12-13 -- Define worker authorization boundary

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing how PlannerAgent
  is authorized to access a particular run.
- **User decision:** Require service authentication, a time-limited
  run-scoped capability and active lease/fencing for writes.
- **Changed:** Documented trusted identity resolution, capability isolation,
  safe handling and focused future authorization tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Token issuance/renewal, operation scopes and endpoints remain
  open; no implementation or security verification was performed.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/implementation/feature-4-graph1-implementation-plan.md` and
  `docs/contract/feature-4/post-mcp-tools.md`.

## 2026-12-13 -- Bound Graph 1 model input

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing a resource limit
  for model planning-data input.
- **User decision:** Limit the serialized UTF-8 projection to 262,144 bytes;
  return `503 model-input-too-large` without truncation or a model call.
- **Changed:** Recorded the byte measurement scope, existing source bounds and
  boundary-test expectations.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** The byte limit does not prove provider token/context
  compatibility; no implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define Graph 1 error codes

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing remaining
  validation, access, confirmation and worker failure codes.
- **User decision:** Approved the proposed HTTP status and code mappings,
  including insufficient candidates and worker interruption.
- **Changed:** Documented the selected codes and distinguished public Graph 1
  errors from MCP-specific errors.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Problem type URIs and any remaining mappings need review;
  no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define Graph 1 HTTP conventions

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing shared public
  HTTP security, caching and problem-type conventions.
- **User decision:** Approve CSRF and Origin checks for both POST endpoints,
  no-store for all responses and the existing placeholder MCP type URI pattern.
- **Changed:** Documented those conventions, confirmation's lack of a
  required idempotency key and focused HTTP test expectations.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** No endpoint, security check or contract test was added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define confirmation schema

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by completing the
  confirmation request and response rules.
- **User decision:** Require both selection and pin arrays, permit empty pins,
  preserve their order and allow only one concurrent valid confirmation.
- **Changed:** Documented the closed request/response and validation and
  concurrency rules, plus focused future tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Graph 2 behavior and implementation remain future work; no
  confirmation endpoint or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define Graph 1 internal responsibilities

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by assigning responsibilities
  across PlannerAgent, Core and the existing MCP tools.
- **User decision:** Keep internal run operations separate from the seven MCP
  tools; Core validates proposals and controls trusted menu/catalog data.
- **Changed:** Documented lease/context operations, trusted completion,
  monotonic counters and the single `get_menu` call.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Endpoint payloads and trusted result staging still need
  design; no implementation or contract tests were added.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/implementation/feature-4-graph1-implementation-plan.md` and
  `docs/contract/feature-4/graph1-candidates.md`.

## 2026-12-13 -- Define Graph 1 message envelope

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing a minimal
  RabbitMQ command and result notification envelope.
- **User decision:** Approve existing `id` and `creationDate` naming with
  version, correlation and run identifiers, and a safe result outcome.
- **Changed:** Documented message contents, deduplication, durability and
  exclusion of private planning data and credentials.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Capability delivery, message name and broker/outbox details
  remain open; no implementation or contract tests were added.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/ai-travel-planner-langgraph-flow.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define worker claim bootstrap

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing how a worker
  obtains a run-scoped capability without embedding credentials in messages.
- **User decision:** Approve service-authenticated claim of a pending command,
  followed by atomic lease and run/lease-bound capability issuance.
- **Changed:** Documented the initial claim exception, expiration and renewal,
  the trusted worker-role assumption and future authorization tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Role authentication, capability format and duration remain
  open; no implementation or security verification was performed.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md`,
  `docs/ai-travel-planner-langgraph-flow.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define trusted candidate staging

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing how trusted
  menu and catalog values survive the interval before the ready commit.
- **User decision:** Stage both data sets in Core during the only `get_menu`
  call; fail on a relevant catalog change instead of calling it again.
- **Changed:** Documented staging durability, protected completion, the public
  `candidate-catalog-changed` error and catalog race-test expectations.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Exact storage and catalog version/locking remain open; the
  existing `get_menu` handler does not yet implement staging.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define worker lease timing

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing initial worker
  lease and heartbeat timing.
- **User decision:** Use a 30-second lease and roughly 10-second heartbeats;
  capabilities cannot outlive the lease.
- **Changed:** Documented database-clock checks, expiration, recovery and
  separation from the 90-second active-run budget.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Values need infrastructure validation and transaction/race
  tests; no implementation or migration was added.
- **Evidence:** `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define asynchronous run acceptance

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing initial POST
  behavior when the worker does not finish within the HTTP wait.
- **User decision:** Wait up to 20 seconds after durable run/outbox creation;
  return `202` with run ID and GET location if still collecting.
- **Changed:** Documented the closed acceptance body, readiness distinction,
  unchanged in-progress replay and future timeout tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Unclaimed-command deadline remains open; no implementation
  or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Bound command claim wait

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by preventing unclaimed
  commands from leaving accepted runs collecting indefinitely.
- **User decision:** Use a five-minute unclaimed deadline and a
  `candidate-dispatch-timeout` failure.
- **Changed:** Documented database-clock checks, claim/timeout exclusivity,
  late-message behavior and the distinction from lease/active-time limits.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Watchdog implementation and operational timing validation
  remain open; no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define run key lifetime

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing the lifetime
  of the run creation idempotency key.
- **User decision:** Keep the owner/key binding while the planning session is
  retained instead of expiring it after 24 hours.
- **Changed:** Documented the binding lifetime and the separation from session
  retention and key reuse after deletion.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Session deletion policy remains outside this decision; no
  implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `src/Infrastructure/Persistence/Configurations/PlanningSessionConfiguration.cs`.

## 2026-12-13 -- Define run creation request

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by completing the public
  run creation request schema.
- **User decision:** Approve required closed request fields, ascending
  consecutive dates, same-day times through `23:59` and exact place lookup.
- **Changed:** Documented request validation and focused future tests without
  adding a past-date restriction.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** No public run endpoint or contract tests were implemented.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `src/Domain/Entities/PlanningSession.cs`.

## 2026-12-13 -- Draft Graph 1 internal operations

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing internal
  run-management operation paths.
- **User decision:** Approve separate claim, renewal, context, proposal,
  completion and failure operations.
- **Changed:** Added a working internal contract and linked it from the
  decisions and implementation plan.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** Wire schemas, authentication details and accounting remain
  open; no endpoints or contract tests were implemented.
- **Evidence:** `docs/contract/feature-4/graph1-internal-operations.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define run budget reservations

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing how to reserve
  and persist tool-call and repair budgets.
- **User decision:** Count authorized malformed tool attempts and each
  reserved repair, but audit blocked requests separately at the tool limit.
- **Changed:** Reconciled MCP and internal contract language and documented
  authorization, atomicity and future budget tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Repair wire operation and active-time accounting remain open;
  no implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/post-mcp-tools.md`,
  `docs/contract/feature-4/graph1-internal-operations.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define active-time accounting

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by defining what counts
  toward the shared 90-second active execution budget.
- **User decision:** Count active processing and provider wait, exclude
  queue/user/client waits, and reject results arriving after the deadline.
- **Changed:** Documented durable non-overlapping accounting, crash behavior
  and focused future timing tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, broker or database operations ran.
- **Limitations:** Cross-process clock synchronization and accounting protocol
  need design; no implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-internal-operations.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define candidate data fields

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue resolving candidate proposal and response contracts.
- **User decision:** Approve the closed proposal with the same stored JSON
  structure and seven catalog display fields in successful responses.
- **Changed:** Documented the approved fields and sources; updated candidate
  response examples and removed example model reasons based on unseen menu data.
- **Validation:** Documentation-only change; updated JSON examples were parsed
  and `git diff --check` was used. No application tests or database operations
  ran.
- **Limitations:** Full response schema, catalog consistency and repair
  semantics remain open; no implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/ai-travel-planner-langgraph-flow.md`.

## 2026-12-13 -- Snapshot candidate catalog fields

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by deciding how catalog data
  behaves when an existing candidate result is read after catalog changes.
- **User decision:** Store the approved catalog fields as a snapshot associated
  with the proposal and menu snapshot, and reuse it for authorized reads.
- **Changed:** Documented atomic readiness, historical snapshot semantics and
  future tests for changed catalog data and inconsistent capture.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, migrations or database operations ran.
- **Limitations:** The precise snapshot transaction and concurrency mechanism
  remains open; no Graph 1 implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define candidate repair behavior

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by defining what happens
  when the model produces an invalid candidate proposal.
- **User decision:** Use bounded repair with sanitized feedback and return
  `502 candidate-repair-limit` if available repairs are exhausted.
- **Changed:** Documented validation before persistence and menu retrieval,
  explicit failure, shared limits and the distinction between a stored
  proposal and a ready candidate result. Added focused future test cases.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Timeout mapping and run recovery remain open; no Graph 1
  implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define candidate-stage limit errors

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing error mappings
  when the provider or run limits prevent a ready candidate result.
- **User decision:** Approve explicit `503 provider-unavailable`,
  `504 candidate-time-limit` and `503 candidate-tool-limit` mappings.
- **Changed:** Documented the mappings, retained MCP-specific tool errors and
  clarified that completing with exactly 12 calls is allowed; call 13 is not.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** The complete error envelope, other mappings and run recovery
  remain open; no implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define completed run replay

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing behavior for
  repeated run creation with the same idempotency key and request.
- **User decision:** Return `303 See Other` to the run GET endpoint once
  processing ends; GET reports a safe failure code for failed runs.
- **Changed:** Documented replay for ready, confirmed and failed runs, repeated
  authorization and the use of a new key to start a new attempt after failure.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Exact GET response, canonical fingerprint and stuck-run
  recovery remain open; no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define run request fingerprint

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by defining semantic request
  comparison for run creation with an idempotency key.
- **User decision:** Fingerprint validated dates, daily window and exact
  starting-place ID; replay uses the original group even after an active-group
  change and rechecks authorization.
- **Changed:** Documented canonical values, validation before normalization
  and the distinction between replay and a new-key run for another group.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Atomic fingerprint storage and concurrent same-key handling
  remain open; no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define Graph 1 read states

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by defining the run GET
  response at each stage of the candidate flow.
- **User decision:** Approve common fields and state-specific collecting,
  awaiting-confirmation, confirmed and failed fields.
- **Changed:** Documented candidate visibility, confirmed selection, safe
  failure codes and the meaning of GET `200`; aligned decisions and plan.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Full error/warning shapes, response closure and access after
  group-membership changes remain open; no implementation or tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Define run owner access

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by deciding access when the
  run owner is no longer a member of the original group.
- **User decision:** Require original-group membership on reads, confirmation
  and replay; use `401`, `404` and `403` for the specified access failures.
- **Changed:** Documented authorization order, active-group independence and
  owner-scoped replay keys, with focused future authorization tests.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Changes to other group members and worker behavior remain
  open; no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Handle changed run membership

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by deciding what happens
  when the original group's member set differs from the frozen run context.
- **User decision:** Return `409 planning-context-changed` without candidate
  data for reads, confirmation and replay; use a new key to start a new run.
- **Changed:** Documented member-set comparison after owner authorization and
  added focused future tests. Interest and budget edits do not alter the
  existing snapshot.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** Concurrent membership changes and worker publication still
  require design; no implementation or contract tests were added.
- **Evidence:** `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define candidate 201 response schema

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by defining the exact
  successful candidate response structure.
- **User decision:** Approve required root, candidate, score, framework, menu
  and hours fields; use `warning: null` for ordinary `201`.
- **Changed:** Documented a closed server schema and client handling of
  additive response fields; aligned F4, decisions and implementation plan.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** GET/error schemas and list ordering remain open; no
  implementation or contract tests were added.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Define candidate response ordering

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Graph 1 contract review by choosing the order of
  candidate response lists.
- **User decision:** Preserve model candidate and slot order, use stable alias
  order for scores, chronological framework days and tool/source order for
  menus and opening hours.
- **Changed:** Documented consistent ordering across initial and later reads
  and clarified that ordering does not validate a ranking or itinerary.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests or database operations ran.
- **Limitations:** The implementation and corresponding contract tests remain
  future work.
- **Evidence:** `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md` and
  `docs/implementation/feature-4-graph1-decisions.md`.

## 2026-12-13 -- Review Graph 1 implementation contracts

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Apply the user's approval to Graph 1 project contracts,
  prepare for the contract-test step, record the work and suggest a commit.
- **User decision:** Approved the proposed claim/renewal, payload, error,
  reservation, message, fingerprint, concurrency and operational directions.
- **Changed:** Documented worker credentials and capabilities, selected
  internal payloads and errors, repair reservation invariants, the active-time
  ledger approach, result event, fingerprint and per-place revision approach.
  Updated F4, MCP, candidate and flow documents and the test-first plan.
- **Validation:** Documentation-only change; `git diff --check` was used.
  No application tests, database operations or migrations were run.
- **Limitations:** This does not implement the target behavior or add contract
  tests. Repair-reservation and failure-operation wire details, terminal
  duplicate response, ledger transactions, retention and concurrency
  mechanisms still require specification or environment verification.
- **Evidence:** `docs/contract/feature-4/graph1-internal-operations.md`,
  `docs/contract/feature-4/post-mcp-tools.md`,
  `docs/contract/feature-4/graph1-candidates.md`,
  `docs/Specs/feature-4-agent-through-seven-tools.md`,
  `docs/ai-travel-planner-langgraph-flow.md`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Add Graph 1 HTTP security contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Begin writing Graph 1 contract tests before implementation.
- **Changed:** Added HTTP tests through the real application pipeline for
  unauthenticated public requests, missing/invalid CSRF, disallowed Origin,
  missing/invalid internal worker credentials and MCP calls without a run
  capability. The MCP test uses a fake tool service to check that unauthorized
  calls must not reserve a slot or execute a tool.
- **Validation:** `dotnet build --no-restore` in the contract-test project
  succeeded with no warnings. A filtered `dotnet test --no-build` run of the
  new tests and existing MCP HTTP tests produced 46 passing and 22 failing
  cases. Of the new failures, 21 received `404` because the Graph 1 endpoints
  are absent; one MCP request returned `200` with the fake tool service even
  though it lacked the newly required run capability.
- **Limitations:** This is the security subset, not the complete Graph 1
  contract suite. No application code, existing tests, database or migrations
  were changed. Existing MCP tests assume the older shared-secret-only
  boundary; their fixtures and assertions will need review as that contract
  evolves, without removing their tool behavior coverage.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4Graph1SecurityHttpContractTests.cs`,
  `docs/implementation/feature-4-graph1-implementation-plan.md`,
  `docs/contract/feature-4/graph1-internal-operations.md` and
  `docs/contract/feature-4/post-mcp-tools.md`.

## 2026-12-13 -- Add Graph 1 create contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue writing Graph 1 contract tests before implementation.
- **User decision:** Chose an isolated PostgreSQL container and authorized
  applying existing migrations to that test database only.
- **Changed:** Added a disposable PostgreSQL fixture with a real synthetic
  session, budget-ready group and eight eligible places. Added create HTTP
  cases for invalid bodies and idempotency keys, exact starting-place lookup,
  and one- and seven-day pending-run responses. The fixture verifies its
  prerequisites and removes hosted services from the test host.
- **Validation:** `dotnet build --no-restore` in the contract-test project
  succeeded with zero warnings. A filtered `dotnet test --no-build` run
  executed 29 cases: 25 expected `400` and two expected `202` but received
  `404`; two expected a structured `404` but the response lacked `no-store`.
  The container was removed after the run. The failures are expected while
  the endpoint is absent, and later assertions were not reached.
- **Limitations:** Docker and the PostgreSQL image are required for these
  tests, including when running the full contract suite in CI. The tests do
  not yet prove outbox durability/atomicity or the 20-second wait. Replay,
  `201`, budget failure, concurrency and other Graph 1 contracts remain to be
  tested. No application behavior or existing tests were changed; migrations
  ran only in the disposable test container, not on a shared database.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs`,
  `tests/AITravelPlanner.ContractTests/Graph1PostgresFixture.cs`,
  `tests/AITravelPlanner.ContractTests/AITravelPlanner.ContractTests.csproj`
  and `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Add replay, outbox and wait contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Write tests for replay, outbox and the initial wait.
- **Changed:** Added eight cases for semantically equivalent in-progress replay,
  four changed request fields, concurrent same-key requests, visibility of
  pending outbox data correlated to a run and a wall-clock pending response.
  The outbox checks reuse the current scaffold without defining its final
  schema or requiring that unrelated outbox messages be absent.
- **Validation:** `dotnet build --no-restore` in the contract-test project
  succeeded with zero warnings. A focused `dotnet test --no-build` run
  executed eight cases: all failed before their later assertions because the
  missing creation endpoint returned `404`. The temporary PostgreSQL
  container was removed after the run.
- **Limitations:** The outbox checks assume the existing table stores a JSON
  object containing `runId`; they do not prove command type, envelope,
  uniqueness or atomic rollback. The timing check allows 0.5 seconds for
  observing the run and permits up to 25 seconds after observation, so it
  does not establish an exact 20-second post-commit deadline and may be
  sensitive to delayed observation. Terminal `303` replay, authorization and
  deterministic early-completion/timing tests remain to be written. Later
  assertions remain unverified until the endpoint is implemented.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs`
  and `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Add group and replay authorization contract tests

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Complete the remaining group/budget, replay authorization,
  outbox/transaction and timing test groups before Step 1.
- **Changed:** Added seven cases for missing total, missing owner cap, missing
  another member's cap, absent active-group membership, replay after the owner
  leaves or the member set changes, and replay after switching active group.
  Synthetic group mutations are restored in the isolated fixture.
- **Validation:** `dotnet build --no-restore` in the contract-test project
  succeeded with zero warnings. A focused `dotnet test --no-build` run
  executed seven cases; four received `404` instead of `403` or `422`, and
  three replay setups received `404` before a run could be observed.
- **Limitations:** Later assertions are not yet reached. Valid terminal-state
  replay, atomic rollback and envelope checks, and exact post-commit timing
  remain pending; their test mechanisms require the unresolved storage,
  terminal-state and clock boundaries. No production code was changed.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs`
  and `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Test terminal replay, outbox and the post-commit deadline

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue the four test groups before implementing Step 1.
- **User decision:** Selected the existing outbox table, an injectable fake
  clock with post-commit synchronization, and a valid failed-state fixture.
- **Changed:** Added a no-active-group case, terminal replay after 24 hours,
  outbox failure/rollback and command-envelope checks, and a fake-clock
  deadline test. The test host's EF commit observer advances fake time before
  the caller resumes; a fixture smoke test checks that this wiring works.
  Documented direct command storage in the existing outbox and a future
  `agent_runs.failure_code` column. Added the fake-time testing dependency.
- **Validation:** `dotnet build --no-restore` in the contract-test project
  succeeded with zero warnings. Running the complete create-test class gave
  1 passing fixture check and 49 failing contract cases. The outbox failpoint
  probe successfully raised its synthetic error, but the actual request never
  reached the failpoint; the absent endpoint returned `404`. The remaining
  failures likewise occur before the intended deep behavioral assertions.
- **Limitations:** The failed-state fixture expects the future `failure_code`
  migration; no production code or migration was added. The clock test depends
  on the selected injected clock and EF transaction seam. Early completion
  through a worker result, published RabbitMQ envelope/ACK, ready/confirmed
  replay and real cross-process races remain untested. Migrations and fault
  injection ran only in the disposable PostgreSQL test container.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs`,
  `tests/AITravelPlanner.ContractTests/Graph1PostgresFixture.cs`,
  `tests/AITravelPlanner.ContractTests/AITravelPlanner.ContractTests.csproj`,
  `docs/implementation/feature-4-graph1-decisions.md` and
  `docs/database/schema.md`.

## 2026-12-13 -- Start Graph 1 creation foundations

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Begin implementing Step 1 after the test-first work.
- **Changed:** Added closed JSON and canonical UUID validation, consecutive
  dates and daily-window checks, exact starting-place ID handling, versioned
  canonical fingerprint generation, group membership and budget readiness
  validation, and an active-group reader registered in dependency injection.
  The reader checks the server-provided session/account and requires a
  repeatable-read or serializable transaction. Added focused validation and
  PostgreSQL reader tests, including a concurrent budget update.
- **Validation:** In the contract-test project, `dotnet build --no-restore`
  succeeded with zero warnings and `dotnet test --no-build --filter
  'FullyQualifiedName~Feature4Graph1ValidationTests|FullyQualifiedName~Feature4Graph1ActiveGroupReaderTests'`
  passed all 38 cases. Only existing migrations were applied to the disposable
  PostgreSQL test container; no new migration was created or applied.
- **Limitations:** The components have no production caller or HTTP endpoint.
  Catalog/matrix lookup, frozen profile/alias snapshots, atomic creation/outbox,
  replay and the authenticated run-context boundary are not implemented. A
  consistent read alone does not establish race-safe authorization or group
  membership at creation commit. Existing HTTP create tests remain blocked by
  the missing endpoint; Step 1 and its gate remain incomplete.
- **Evidence:** `src/Application/Graph1/Graph1CreateRequestValidator.cs`,
  `src/Application/Graph1/Graph1GroupValidator.cs`,
  `src/Infrastructure/Graph1/Graph1ActiveGroupReader.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1ValidationTests.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1ActiveGroupReaderTests.cs`
  and `docs/implementation/feature-4-graph1-implementation-plan.md`.

## 2026-12-13 -- Read Graph 1 member context

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue implementing Step 1.
- **Changed:** Extended the existing transactional active-group reader to
  assemble the validated budget, per-member cap, stable run-context alias,
  ordered interests and distinct place IDs from nondeleted check-ins. Invalid
  profile JSON fails explicitly. The resulting context is in memory only and
  retains account IDs for trusted server-side persistence, not model input.
- **Validation:** In the contract-test project, `dotnet build --no-restore`
  succeeded with zero warnings and focused Graph 1 validation and reader
  tests passed, including profile changes during a repeatable-read transaction.
  Existing migrations ran only in a disposable PostgreSQL test container.
- **Limitations:** No production caller, profile persistence, catalog/matrix
  lookup, creation/outbox transaction, replay or internal capability boundary
  was added. Snapshot consistency is not commit-time authorization or a proof
  against membership races. Step 1 remains incomplete; the transaction and
  recovery mechanics need to be specified and verified against actual writers.
- **Evidence:** `src/Infrastructure/Graph1/Graph1ActiveGroupReader.cs`,
  `src/Application/Graph1/Graph1CreationContext.cs` and
  `tests/AITravelPlanner.ContractTests/Feature4Graph1ActiveGroupReaderTests.cs`.

## 2026-12-13 -- Implement Graph 1 creation services

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Complete Step 1 and its verification.
- **User decision:** Approved applying new Step 1 migrations only to disposable
  PostgreSQL test containers with synthetic data, not shared databases.
- **Changed:** Extracted the existing travel-matrix parser for reuse; added
  exact catalog/matrix starting-place lookup; stored frozen member context,
  run and command in a single transaction; added original-group replay
  authorization and bounded retries for database transaction conflicts. Added
  a database-maintained membership revision guard, worker lease fields and a
  capability-checked internal context endpoint with a separate worker secret.
- **Validation:** `dotnet build --no-restore` succeeded without warnings.
  The combined Graph 1, MCP HTTP and group HTTP filtered run passed 121 cases;
  MCP/group HTTP suites use fake services. Isolated PostgreSQL tests covered
  duplicate submissions, rollback, one insertion race and a seeded-lease
  context read; OpenAPI was checked in the test host. `dotnet ef migrations
  has-pending-model-changes` reported none. Two new migrations ran only in
  the approved disposable test databases.
- **Limitations:** The focused MCP capability security test failed: a request
  with only the old shared secret returned `200` rather than `401`. Capability
  issuance/claim, MCP fencing, public create/read/confirmation, broker
  integration and the worker remain unfinished. The new creator has no
  production caller and the context test seeds lease data. Existing HTTP create
  tests still target a missing endpoint; the full Step 1 gate is not met.
  Tests do not yet prove every group writer, delete/race or outbox publication.
- **Evidence:** `src/Infrastructure/Graph1/Graph1RunCreator.cs`,
  `src/Infrastructure/Graph1/Graph1RunContextReader.cs`,
  `src/Infrastructure/Persistence/Migrations/20261213170143_AddGraph1MembershipGuard.cs`,
  `src/Infrastructure/Persistence/Migrations/20261213170735_AddGraph1WorkerLease.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1RunCreatorTests.cs` and
  `tests/AITravelPlanner.ContractTests/Feature4Graph1RunContextHttpTests.cs`.

## 2026-12-14 -- Start Graph 1 MVP proposal validation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Implement a runnable Graph 1 MVP while keeping essential
  security and validation.
- **Changed:** Added a Core validator for the closed proposal, candidate-pool
  references, per-member scores, neutral scores for empty interests, reason
  length and day-framework references.
- **Validation:** `dotnet build --no-restore` succeeded without warnings;
  10 focused proposal-validator cases passed.
- **Limitations:** The validator is not yet connected to a proposal writer.
  Graph 1 is not yet runnable; snapshots, confirmation, worker and public APIs
  are still required.
- **Evidence:** `src/Application/Graph1/Graph1ProposalValidator.cs` and
  `tests/AITravelPlanner.ContractTests/Feature4Graph1ProposalValidatorTests.cs`.

## 2026-12-14 -- Stage and complete Graph 1 candidates

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **User decisions:** Approved Graph 1 MVP migrations in disposable PostgreSQL
  test containers only, plus the minimal internal failure/repair protocol.
- **Changed:** Added a versioned proposal writer and a staging migration.
  `get_menu` stages trusted catalog/menu snapshots under a catalog lock.
  Candidate completion rechecks the fingerprint and atomically publishes
  snapshots and ready status, with a matching-proposal repeat handled
  idempotently under a still-current lease.
- **Validation:** Build succeeded without warnings; 58 selected cases passed,
  including a real temporary PostgreSQL claim, proposal, staging and
  completion. The migration ran only in the approved disposable container.
- **Limitations:** Catalog-change race tests, public endpoints, confirmation,
  failure/repair operations and the real worker are not finished.
  The selected cases do not prove an end-to-end Graph 1 run.
- **Evidence:** `src/Infrastructure/Graph1/Graph1ProposalWriter.cs`,
  `src/Infrastructure/Graph1/Graph1CandidateCompletion.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1RunContextHttpTests.cs`.

## 2026-12-14 -- Renew worker leases

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Changed:** Added a lease renewal endpoint requiring the worker credential,
  run capability, current lease and fence; expired leases cannot be revived.
- **Validation:** Build succeeded without warnings and 58 selected cases
  passed, including valid renewal and stale-fence rejection against a
  disposable PostgreSQL container.
- **Limitations:** The worker does not yet send heartbeats; timeout recovery
  and the full Graph 1 flow remain incomplete.

## 2026-12-13 -- Add initial claim and MCP lease boundary

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task given:** Continue Step 1 and the approved dependent work without
  exposing a success-shaped placeholder.
- **Changed:** Persisted an immutable dispatch intent in the creation
  transaction. Initial claim checks its commit timestamp, issues a capability
  and exclusive lease, and records the late-claim timeout. MCP now requires a
  separate worker credential, capability, lease and fence; it reserves a slot
  before argument validation and protects tool execution with a database
  transaction. Updated the existing tool test fixtures for the new boundary.
- **Validation:** `dotnet build --no-restore` succeeded with zero warnings.
  The combined focused run passed 66 tests. Real PostgreSQL tests covered
  concurrent claims, invalid capability, stale fence, malformed arguments and
  concurrent reservation of the final slot. MCP tool-only tests use a test
  guard; they are not evidence of real authorization. New migrations were
  applied only in approved disposable PostgreSQL containers.
- **Limitations:** Public create/read/confirmation, lease renewal, proactive
  timeout and expired-worker recovery, broker integration and the worker
  remain incomplete. The legacy shared-secret-only MCP clients must be
  updated; the new boundary is not yet end-to-end verified. Enabling
  `track_commit_timestamp` on shared databases requires separate approval.
- **Evidence:** `src/Infrastructure/Graph1/Graph1WorkerClaims.cs`,
  `src/Infrastructure/Graph1/Graph1McpGuard.cs` and
  `tests/AITravelPlanner.ContractTests/Feature4Graph1RunContextHttpTests.cs`.

## 2026-12-14 -- Graph 1 synthetic MVP implementation (working branch)

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task:** Implement an urgently needed Graph 1 MVP, with Gemini restricted to
  synthetic data and migrations applied only to isolated test PostgreSQL.
- **Produced:** Core create/read/confirmation, claim and lease, capability and
  tool guards, bounded repair reservations, proposal validation, catalog/menu
  staging, failure and timeout recovery; a synthetic-only Python LangGraph
  worker; additive EF migrations and focused tests.
- **Validation:** PostgreSQL contract tests use a disposable container with
  `track_commit_timestamp=on`. A separate synthetic end-to-end test passed from
  public create through outbox, RabbitMQ, Python worker and confirmation with
  a fake model; the standalone RabbitMQ round-trip also passed. The .NET build
  passed without warnings; 182 selected Graph 1/MCP contract cases passed, plus
  a separate ownership/membership test. Python Ruff passed and 16 tests passed
  with its opt-in RabbitMQ test skipped in the regular run.
- **Limitations:** A live synthetic Gemini call has not been verified. The
  wall-clock worker cap is not the full
  active-time ledger and standalone fixture setup remain incomplete. No new
  migration or PostgreSQL setting was
  applied to a shared database.
- **Human feedback:** Synthetic-only Gemini, isolated test migration, and a
  90-second wall-clock bound from claim for the synthetic MVP were approved;
  further implementation review remains pending.
- **Suggested commit:** `feat(graph1): add synthetic candidate discovery mvp`.

## 2026-12-14 -- Run Graph 1 with a local model and shared development data

- **Tool / model:** Copilot SDK / VS Code coding assistant. Graph 1 used
  local Ollama with `qwen2.5:3b`; the separate Gemini test used synthetic data.
- **Task and human decisions:** The user requested a runnable Graph 1 against
  the team's development database, approved the database changes after
  confirming a restorable backup, and chose a local model for planning data.
  The user also requested step-by-step operation and approved the optional
  HTTPS frontend proxy configuration.
- **Produced:** Added an opt-in local model adapter with an allowlisted
  planning-data projection, structured output and context limits; expanded
  isolated tests and a synthetic/PO dataset test runner; documented setup and
  added a certificate-verified HTTPS proxy option for local frontend use.
- **Operational work:** Six already-existing Graph 1 migrations were applied
  to the approved Supabase development database. The database setting
  `track_commit_timestamp` was enabled with a restart after approval. The
  catalog remained at 150 places and 602 menu items after that operation.
  Local broker and worker credentials were configured without recording their
  values in this log.
- **Validation:** The Python suite passed 21 tests with one skipped; frontend
  lint passed with one existing Fast Refresh warning. Previous isolated
  end-to-end runs passed with a fake model and with the local model and PO
  dataset; the user reported a successful synthetic-only live Gemini test.
  In a manually driven development run, the public API returned eight
  candidates, accepted confirmation of all eight, and a subsequent read
  returned `candidates_confirmed`.
- **Limitations:** One shared-development run is not evidence that every
  profile, model response or deployment works. The local model can exceed
  context or time limits or produce invalid output; the 90-second limit is
  wall-clock after claim, not the full active-time ledger. Gemini remains
  restricted to synthetic input. Graph 1's dedicated frontend and Graph 2
  are not implemented by this work.
- **Evidence:** `src/PlannerAgent/app/agent/graph1_runtime.py`,
  `src/PlannerAgent/tests/test_graph1_local_model.py`,
  `scripts/test-graph1-synthetic.py`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1FullIntegrationTests.cs`,
  `src/WebFrontend/vite.config.ts` and `src/PlannerAgent/README.md`.

## 2026-12-14 -- Graph 1 review UI and RabbitMQ loop correction

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task and human decisions:** The user requested the Graph 1 setup and
  confirmation UI without UI tests. After a run stalled, the user approved
  a backend fix and isolated tests, then explicitly approved purging the two
  inactive old queues, accepting possible loss of pending messages.
- **Produced:** Connected trip setup, polling, candidate selection, pinning and
  confirmation to Core. Prevented Core from redispatching its own outbound
  Graph 1 command and added an isolated broker regression. The end-to-end host
  now includes the real Core consumer.
- **Validation:** Before the fix, one command produced 870 observed messages
  in two seconds in a temporary broker. After the fix, the regression and
  local-model end-to-end flow with the PO dataset passed together. Build and
  type checks passed; frontend lint passed with one existing Fast Refresh
  warning. The user manually created and confirmed a new run in the UI;
  no UI test suite was run.
- **Operations:** Purged 627,697 messages from the inactive old agent queue and
  14 from the inactive old Core queue. Separate active queues were not purged.
  The user switched to a new local exchange; its terminal environment is not
  persistent. No database migration or catalog change was performed.
- **Limitations:** The earlier isolated test removed all hosted services and
  therefore did not exercise the Core consumer. The new tests do not prove
  every Graph 1 input, recovery scenario or multi-instance deployment.
  Graph 2 is not implemented. Shared database instances need coordinated
  outbox and broker ownership; no distributed outbox claim is provided.
- **Evidence:** `src/Infrastructure/EventBus/RabbitMqIntegrationEventConsumer.cs`,
  `tests/AITravelPlanner.ContractTests/Feature4Graph1FullIntegrationTests.cs`,
  `src/WebFrontend/src/pages/Graph1Page.tsx` and `src/PlannerAgent/README.md`.

## 2026-12-14 -- Fix Graph 1 CI checks

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Task:** Investigated the failed format, lint and test checks in PR #59.
- **Produced:** Switched default MCP data paths to the existing cross-platform
  fallback and resolved formatting and analyzer diagnostics. Test inputs and
  expectations remain unchanged; migration index columns remain the same.
- **Validation:** Repository format and lint passed on Windows; lint reported
  the existing frontend Fast Refresh warning. The repository test script
  passed 361 tests and skipped two opt-in end-to-end cases. A Linux container
  verified that both fallback data files exist and parse and that the previous
  Windows-style paths do not resolve.
- **Limitations:** The complete .NET test suite has not been run on Linux
  locally; the new GitHub Actions run must confirm the CI result. Test database
  migrations ran only in disposable PostgreSQL containers.
## 2026-12-14 — Correct PlacesConfirmed event name and trace RunId

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Explaining the PlannerAgent event contract and aligning
  the Python event type/routing key with the user's named
  `PlacesConfirmedIntegrationEvent`.
- **Task given:** The user asked how PlannerAgent behaves when a places
  confirmation message lacks `RunId`, corrected the event name from
  `PlacesConfirmedEventIntegrationEvent` to `PlacesConfirmedIntegrationEvent`,
  and asked whether `RunId` is passed to the handler.
- **What the assistant produced:** Renamed the event model, routing key,
  handler, registrations, tests, and README references. The required UUID
  `runId` is parsed into the event, the handler reads it and invokes Graph 2
  with `{"run_id": ...}`. A missing or invalid ID fails model validation before
  the handler runs; the RabbitMQ consumer applies its configured retry/dead
  letter policy.
- **Changed:** `src/PlannerAgent/app/messaging/events.py`,
  `src/PlannerAgent/app/messaging/integration_event_handlers.py`,
  `src/PlannerAgent/app/main.py`,
  `src/PlannerAgent/tests/test_events.py`,
  `src/PlannerAgent/tests/test_integration_events.py`, and
  `src/PlannerAgent/README.md`.
- **Validation:** The focused event tests passed (9/9) after the rename.
- **Evidence:** The event model, dispatcher registration, handler and tests in
  `src/PlannerAgent/`.
- **Led to rules-file line:** none.

## 2026-12-14 — Rework Graph 2 validation and completion flow

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Aligning Graph 2 orchestration with the user's requested
  tool-selection, generation/repair, validation and completion-event sequence.
- **Task given:** The user requested that Graph 2 select `compute_cost` and/or
  `get_travel_time` after weather, generate an initial schedule or revise it
  with validator feedback, validate it, loop back to tool selection on invalid
  results, and publish `PlanningCompletedIntegrationEvent` with `runId` only
  after a valid result. The user also required V1–V5 validation and that
  interests never override member, lowest-group and group-total budget caps.
- **What the assistant produced:** Changed graph routing so the initial
  schema-valid schedule proceeds through selected-tool execution to
  `validate_plan`; failed validation returns to `planning_tools` and supplies
  feedback to revision, within the shared repair limit. A successful
  `draft_ready` result is guarded by `validation_result.valid` before
  publishing an event with `id`, `creationDate` and `runId`. Model context and
  generation/revision instructions now include per-traveler caps, the lowest
  group cap, group budget and an explicit hard-budget rule. Final cost is
  refreshed after a repaired schedule passes validation. Reviewed the existing
  Core `McpToolService` implementation and confirmed it performs V1–V5 checks;
  that validator implementation was not changed.
- **Changed:** `src/PlannerAgent/app/agent/SchedulingGraph/graph.py`,
  `src/PlannerAgent/app/agent/SchedulingGraph/itinerary_nodes.py`,
  `src/PlannerAgent/app/agent/SchedulingGraph/gemini_provider.py`,
  `src/PlannerAgent/app/messaging/integration_event_handlers.py`,
  `src/PlannerAgent/app/main.py`,
  `src/PlannerAgent/tests/test_graph.py`,
  `src/PlannerAgent/tests/test_provider_adapters.py`,
  `src/PlannerAgent/tests/test_integration_events.py`,
  `src/PlannerAgent/README.md`, `docs/ai-travel-planner-langgraph-flow.md`,
  and `docs/graph-2-ai-travel.md`.
- **Not changed:** The C# V1–V5 validator was inspected but not modified.
  Draft persistence/response delivery remains outside the event handler.
- **Validation:** All PlannerAgent tests passed (29 passed, 1 skipped); Ruff
  passed; all .NET tests passed (215). The documented Bash wrapper could not
  run because `/bin/bash` is unavailable in this Windows environment, so its
  equivalent `dotnet test AITravelPlanner.sln --configuration Release --
  RunConfiguration.TreatNoTestsAsError=true` command was run directly. No
  database or migration was touched.
- **Evidence:** `src/PlannerAgent/app/agent/SchedulingGraph/graph.py`,
  `src/PlannerAgent/app/agent/SchedulingGraph/itinerary_nodes.py`,
  `src/Infrastructure/Mcp/McpToolService.cs`, the PlannerAgent tests, and the
  updated Graph 2 flow documentation.
- **Led to rules-file line:** none.

## 2026-12-14 — Explain Graph 2 inputs, contexts, limits and Gemini config

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Part of the work:** Answering follow-up questions about Graph 2 data flow,
  context JSON, model inputs, runtime limits and local service configuration.
- **Task given:** The user asked which JSON assets Graph 2 loads and their
  formats; how Cloudinary retrieves them; what is sent to the model; the
  itinerary output format; what happens after valid/invalid validation; how
  limits are enforced and whether counters start at zero; whether the
  PlannerAgent RabbitMQ exchange matches .NET; what the two OTEL settings do;
  and whether the Gemini key/model is configured and can be tested.
- **What the assistant produced:** Explained that Graph 2 loads the run context
  and confirmed-place asset through authenticated, short-lived Cloudinary
  download URLs; documented required and optional group-context fields, model
  context differences for initial selection versus repair, itinerary schema,
  V1–V5 validation, terminal outcomes and limits. Confirmed the configured
  exchange string matches the .NET setting and explained service-name/OTLP
  behavior.
- **Credential handling:** A local-only check confirmed that `GEMINI_API_KEY`
  is configured and non-empty, the configured model name is
  `gemini-3.8-flash`, and the SDK client initializes. No API request was sent,
  no credential value was printed or recorded, and the actual key/model
  availability was not verified against Google's service. The itinerary tests
  used fake model responses.
- **Validation:** The Graph and provider-adapter tests passed (12/12); the full
  PlannerAgent suite passed (29 passed, 1 skipped). The local configuration
  check did not make a network request.
- **Evidence:** `src/PlannerAgent/app/agent/SchedulingGraph/`,
  `src/PlannerAgent/app/config.py`,
  `src/PlannerAgent/app/observability/`,
  `src/PlannerAgent/.env` (configuration values were not copied to this log),
  `src/WebApi/appsettings.json`, and
  `src/Infrastructure/EventBus/RabbitMqOptions.cs`.
- **Led to rules-file line:** none.
