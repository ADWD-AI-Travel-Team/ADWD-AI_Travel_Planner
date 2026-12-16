# AI activity log

## PA#2 review summary

- **Tool / model:** Codex / GPT-6; the earlier teammate entries identify their
  own tools separately in the detailed log.
- **Parts assisted:** quality-check scripts and CI, GET /places contract,
  layered implementation, real HTTP contract tests, and submission evidence.
- **Changed through human review:** the user requested explicit hours/menu
  eligibility, safe nonfixed 400 detail versus fixed 500 detail, and framework
  query parsing. The assistant implemented those corrections. The user also
  required local/CI command parity after the initial script work was incomplete.
- **Rejected through human review:** deferring the required eligibility data,
  unnecessary custom raw-query decoding, and contradictory detail-stability
  rules in the initial contract draft. These are actual review decisions, not
  invented manual code changes.
- **Other manual changes/rejections:** no additional ones have been reported
  for the remaining assistant tasks. This is not a claim that the human edited
  source or that every historical task has a confirmed None response.
- **Evidence:** [detailed contract review and human addendum](docs/AI_LOG/AI_LOG_PA2.md),
  [check-parity PR #4](https://github.com/ADWD-AI-Travel-Team/ADWD-AI_Travel_Planner/pull/4),
  and [HTTP contract gate evidence](docs/evidence/pa2-contract-gate.md).

The team's append-only PA#2 activity log is maintained in
[docs/AI_LOG/AI_LOG_PA2.md](docs/AI_LOG/AI_LOG_PA2.md).
This root entry point makes the existing log discoverable without duplicating
or rewriting its historical entries.

The log distinguishes assistant output, observed validation and human feedback.
`TODO(human)` means human Changed/Rejected feedback has not been supplied for
that entry; it is not evidence of an action that occurred. Later human review
must be appended with references to the relevant entries rather than invented
or used to hide earlier mistakes. See
[the finalization guide](docs/evidence/pa2-submission-finalization.md) for the
remaining review questions and submission-tag evidence procedure.

The entry **2026-11-26 — Human review addendum for earlier PA2 tasks** records
the user's actual contract corrections and check-parity feedback. It separates
human-directed revisions from assistant-authored edits. For those covered
topics, consult the later addendum alongside the historical TODO fields.
For other tasks, no additional manual changes or rejections have been reported;
this is not a blanket claim that every task was manually reviewed or unchanged.

PA#3 Feature 1 contract-drafting and fixed-dataset documentation entries are
recorded in the append-only [PA#3 activity log](docs/AI_LOG/AI_LOG_PA3.md).

The current Graph 1 synthetic MVP work and its remaining verification gaps are
also recorded in the [PA#3 activity log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-14 — Local Graph 1 development run

- **Tool / model:** Copilot SDK / VS Code coding assistant; local Ollama
  `qwen2.5:3b` for the development run.
- **Parts assisted:** Local model integration, isolated test tooling, HTTPS
  proxy configuration and guided execution against the development database.
- **Human direction:** The user approved the development database changes,
  chose a local model and confirmed the candidate selection.
- **Validation and limitations:** One run returned eight candidates and the
  saved state `candidates_confirmed`. This does not establish correctness for
  all inputs; the dedicated Graph 1 frontend and Graph 2 remain future work.
- **Evidence:** [Detailed PA#3 entry](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-14 — Graph 1 UI and event-loop correction

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Graph 1 setup and candidate-confirmation UI, Core
  consumer loop fix, isolated broker regression and handoff documentation.
- **Human direction:** The user requested no UI tests, approved backend
  regression checks and explicitly authorized purging the two old queues.
- **Validation and limitations:** A local-model end-to-end run passed with
  the Core consumer active; the user confirmed a run through the UI. Graph 2
  and exhaustive input/recovery testing remain open.
- **Evidence:** [Detailed PA#3 entry](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-12 — Indoor/outdoor search filter

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Added an optional exact `indoorOutdoor` filter to the
  Feature 4 `search_places` specification.
- **Changed through human review:** The user requested an indoor filter.
- **Rejected through human review:** No implementation or mixed-classification
  value was added.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  and [LangGraph flow](docs/ai-travel-planner-langgraph-flow.md).

## 2026-12-12 — Day-based weather rain arrays

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Changed `get_weather` documentation to return 24 hourly
  rain percentages for each requested local date.
- **Changed through human review:** The user requested a day-oriented array
  response for hourly rain probability.
- **Rejected through human review:** No hourly timestamp object or partial
  forecast success shape was added.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  and [LangGraph flow](docs/ai-travel-planner-langgraph-flow.md).

## 2026-12-12 — R1-R5 specification consolidation

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Updated the Feature 4 agent/MCP specifications and linked
  R1-R5 requirements into the F5 confirmation and F6 Save-validator specs.
- **Changed through human review:** The user clarified that the task was
  specification-only and rejected implementation work for this prompt. The
  assistant added normative R1-R5 and PA#4 evidence wording to documentation
  only.
- **Rejected through human review:** No implementation or source-code changes
  were requested or made for this task.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F5 spec](docs/Specs/feature-5-human-confirmations-and-private-drafts.md),
  and [F6 spec](docs/Specs/feature-6-backend-validator.md).

## 2026-12-12 — Member-specific menu item allocations

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Updated the F4 MCP schedule example and the related F4/F6
  rules so members can choose different items at the same stop.
- **Changed through human review:** The user requested explicit support for
  independent member choices such as one member selecting Phở and another
  selecting Bún bò.
- **Rejected through human review:** No shared-item field or model-calculated
  money was introduced.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  and [F6 spec](docs/Specs/feature-6-backend-validator.md).

## 2026-12-12 — Batched travel-time array contract

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Changed `get_travel_time` documentation from singular
  origin/destination fields to equal-length index-paired arrays.
- **Changed through human review:** The user chose pairing by array index.
- **Rejected through human review:** No cartesian-product interpretation was
  added.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  and [LangGraph flow](docs/ai-travel-planner-langgraph-flow.md).

## 2026-12-12 — MCP endpoint secret-key protection

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Added server-to-server authentication requirements for
  `POST /mcp/tools` so only the Python PlannerAgent can invoke Core tools.
- **Changed through human review:** The user requested an MCP secret key
  protecting the endpoint.
- **Rejected through human review:** No secret value, browser credential,
  public fallback, or run-authorization bypass was added.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_Specs.md](docs/AI_LOG/AI_LOG_Specs.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md),
  [LangGraph flow](docs/ai-travel-planner-langgraph-flow.md),
  and [README.md](README.md).

## 2026-12-12 — Merge the four-tool MCP implementation into the three-tool branch

- **Tool / model:** Claude / Cursor Agent mode.
- **Parts assisted:** Merged `origin/main` after PR #53 so the branch holds both
  the three settled tool contracts and the incoming `get_travel_time`,
  `get_weather`, `compute_cost`, and `validate_plan` implementation, and then
  reviewed that code as the template for the remaining work.
- **Changed through human review:** The user asked for the merge so the incoming
  code could serve as a template for later documentation and code changes.
- **Rejected through human review:** No contract, plan, specification, or test
  was rewritten to excuse the incoming code; no migration was generated or
  applied; no secret value was added.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md);
  [MCP controller](src/WebApi/Controllers/McpToolsController.cs),
  [MCP service](src/Infrastructure/Mcp/McpToolService.cs),
  [MCP HTTP contract tests](tests/AITravelPlanner.ContractTests/McpToolsHttpContractTests.cs),
  and [MCP contract](docs/contract/feature-4/post-mcp-tools.md).

## 2026-12-13 -- Align candidate menu retrieval with the shortlist

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Updated the F4/MCP and Graph 1 docs for bulk menu
  retrieval from the validated candidate shortlist before confirmation, and
  refreshed the local Vietnamese Graph 1 reading notes.
- **Changed through human review:** The user requested that menus be fetched
  according to the agent's shortlist and asked for remaining code concerns and
  a commit name.
- **Rejected through human review:** No code, tests, database, or migrations
  were changed; no commit was created.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md);
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md),
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md),
  [LangGraph flow](docs/ai-travel-planner-langgraph-flow.md), and
  [implementation plan](docs/implementation/feature-4-mcp-tools-implementation-plan.md).
- **Suggested commit:** `docs(f4): align candidate menu retrieval with shortlist flow`.

## 2026-12-13 -- Reuse shortlist menus after confirmation

- **Parts assisted:** Updated the contract/plan to remove the post-confirmation
  `get_menu` mode and reuse the saved shortlist menu snapshot after filtering by
  the user's selection.
- **Changed through human review:** The user chose not to call `get_menu` again
  after the shortlist menus have already been retrieved.
- **Rejected through human review:** No source code or tests were changed yet;
  implementation remains pending.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md);
  [MCP contract](docs/contract/feature-4/post-mcp-tools.md) and
  [implementation plan](docs/implementation/feature-4-mcp-tools-implementation-plan.md).

## 2026-12-13 -- Choose JSONB for candidate run state

- **Parts assisted:** Documented run-scoped PostgreSQL JSONB storage for the
  validated proposal and its matching menu snapshot.
- **Changed through human review:** The user chose the recommended JSONB approach
  after reviewing how it works and its use with Supabase.
- **Implementation status:** No application code or tests changed, and no
  database migration was created or applied.
- **Evidence:** Detailed entry in
  [docs/AI_LOG/AI_LOG_PA3.md](docs/AI_LOG/AI_LOG_PA3.md),
  [database design](docs/database/schema.md), and
  [implementation plan](docs/implementation/feature-4-mcp-tools-implementation-plan.md).

## 2026-12-13 -- Add first shortlist contract tests

- **Parts assisted:** Added fake-service HTTP contract tests and EF model
  metadata tests for shortlist menu retrieval and JSONB run state.
- **Validation:** Build passed; targeted tests have one pass and three expected
  failures for behavior not yet implemented. No database was contacted.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [implementation plan](docs/implementation/feature-4-mcp-tools-implementation-plan.md).

## 2026-12-13 -- Implement shortlist menu handler

- **Parts assisted:** Implemented shortlist menu validation and retrieval,
  added EF mappings and migration source, and updated the changed MCP tests.
- **Validation:** Backend build, 224 tests, and C# format check passed. The new
  migration was not applied; Graph 1 and snapshot persistence remain unfinished.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [implementation plan](docs/implementation/feature-4-mcp-tools-implementation-plan.md).

## 2026-12-13 -- Apply migration and fix test lint

- **Parts assisted:** Applied the candidate proposal/menu snapshot migration to
  the configured Supabase database with explicit user approval; fixed CA1861 in
  a candidate-menu test after CI reported the analyzer issue.
- **Validation:** EF migration history showed the migration applied. Repository
  lint passed with an unrelated frontend warning; build and six focused tests
  passed after the lint fix.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-13 -- Design Graph 1 and confirmation boundary

- **Parts assisted:** Documented Graph 1 planning, the save-only confirmation
  boundary and run-creation idempotency; reviewed the prerequisites for creating
  a run and trusted planning context.
- **User decisions:** Use Gemini temporarily for research, save confirmation
  without starting Graph 2, and use an `Idempotency-Key` header with `409` and
  `runId` for a matching run in progress.
- **Limitations:** Graph 1 and its run-creation, snapshot, and confirmation
  flows remain unimplemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md),
  [F4 spec](docs/Specs/feature-4-agent-through-seven-tools.md), and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Plan Graph 1 implementation

- **Parts assisted:** Created a phased Graph 1 implementation plan with
  dependencies, contract review gates and verification criteria.
- **Limitations:** Documentation only; the plan does not implement or verify
  the Graph 1 flow.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 implementation plan](docs/implementation/feature-4-graph1-implementation-plan.md).

## 2026-12-13 -- Align candidate score field

- **Parts assisted:** Reconciled the candidate score field name across the F4
  specification, LangGraph flow and Graph 1 planning documents.
- **User decision:** Use `scores` rather than `memberScores` in the proposal
  and public candidate response.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Draft Graph 1 candidate data contract

- **Parts assisted:** Documented proposed model, stored and user-facing
  candidate data, and aligned the F4 and LangGraph examples.
- **User decision:** Use `dayFramework` as the sole date/time-of-day
  representation instead of a separate per-candidate field.
- **Limitations:** The contract is a draft; framework validation and the
  complete closed schemas still require review before contract tests.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define day framework rules

- **Parts assisted:** Updated the Graph 1 candidate contract and related
  specification, flow, decisions and implementation plan.
- **User decision:** Approved the proposed date, slot, candidate uniqueness,
  optional assignment and minimum-assignment rules.
- **Limitations:** The complete candidate schema and model-input allowlist
  remain open; Graph 1 is not implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Limit Graph 1 model inputs

- **Parts assisted:** Reconciled Graph 1 prompt restrictions across the
  candidate and MCP contracts, specification, flow and implementation plan.
- **User decision:** Exclude opening data and `priceLevel` from Graph 1 prompts.
- **Limitations:** The rest of the model-input allowlist and exact schemas
  remain under review; no Graph 1 implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define Graph 1 planning-data projection

- **Parts assisted:** Documented the approved trip, member and place fields
  provided to Graph 1 and aligned the related planning documents.
- **User decision:** Approved the proposed structure and excluded visited-place
  history from model prompts without filtering visited places.
- **Limitations:** Input bounds and scoring for empty interests remain open;
  this is not an implemented model integration.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define neutral scores and reason bounds

- **Parts assisted:** Documented how Graph 1 scores members without interests
  and validates candidate-score reason lengths.
- **User decision:** Use a neutral `5` with an explanation for empty interests;
  require reasons of 1-300 Unicode characters after trimming.
- **Limitations:** Other schema bounds and repair behavior remain under review.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define candidate data fields

- **Parts assisted:** Documented the closed model proposal, matching stored
  structure and approved catalog fields in successful candidate responses.
- **User decision:** Approved the proposed structure and seven catalog fields.
- **Limitations:** Response closure, catalog consistency and other contract
  details remain open; no implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Snapshot candidate catalog fields

- **Parts assisted:** Documented consistent catalog/menu snapshots for the
  initial candidate response and authorized later reads.
- **User decision:** Save the approved catalog fields with the matching proposal
  and menu snapshot rather than enriching each read from the live catalog.
- **Limitations:** Transaction and concurrency design remains open; no
  implementation or database changes were made.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define candidate repair behavior

- **Parts assisted:** Documented bounded Graph 1 candidate repair, sanitized
  feedback and explicit failure before readiness.
- **User decision:** Approved `502 candidate-repair-limit` when available
  candidate repairs are exhausted without a valid proposal.
- **Limitations:** Timeout mapping and run recovery remain open; no
  implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define candidate-stage limit errors

- **Parts assisted:** Documented candidate-stage provider, time and tool-limit
  error mappings and clarified the 12-call boundary.
- **User decision:** Approved explicit `503` provider/tool-limit and `504`
  timeout errors before readiness.
- **Limitations:** The complete error envelope and run recovery remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define completed run replay

- **Parts assisted:** Documented idempotent POST replay after processing ends.
- **User decision:** Return `303 See Other` to the authorized run GET endpoint,
  including for confirmed and failed runs, instead of creating or rerunning it.
- **Limitations:** Exact GET schema and stuck-run recovery remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define run request fingerprint

- **Parts assisted:** Documented which validated request fields determine
  idempotent run creation and how active-group changes affect replay.
- **User decision:** Fingerprint the validated trip request and authorize
  replay against the original run context without retargeting its group.
- **Limitations:** Atomic storage and concurrent same-key handling remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define Graph 1 read states

- **Parts assisted:** Documented state-specific fields in authorized Graph 1
  run reads and the distinction between a successful read and planning success.
- **User decision:** Approved common fields and collecting, ready, confirmed
  and failed response shapes.
- **Limitations:** Complete error/warning shapes and access behavior when group
  membership changes remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define run owner access

- **Parts assisted:** Aligned Graph 1 read, confirmation and replay access with
  current membership in the run's original group.
- **User decision:** Use `401` for no session, `404` for missing/non-owned run
  IDs and `403` when the owner has left the original group.
- **Limitations:** The effect of changes to other group members remains open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Handle changed run membership

- **Parts assisted:** Documented Graph 1 access when group membership differs
  from the run's frozen member set.
- **User decision:** Return `409 planning-context-changed` without candidate
  data on read, confirmation and replay; use a new key for a new run.
- **Limitations:** Worker publication races still require concurrency design.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define candidate 201 response schema

- **Parts assisted:** Documented the closed server-side candidate `201` schema,
  required fields and client forward-compatibility guidance.
- **User decision:** Approved the proposed successful response shape.
- **Limitations:** GET/error schemas and list ordering remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define candidate response ordering

- **Parts assisted:** Documented candidate, score, framework, menu and hours
  ordering for initial responses and authorized later reads.
- **User decision:** Approved preserving model candidate/slot order and
  deterministic ordering from the member snapshot and tool results.
- **Limitations:** Ordering is not a validated ranking or itinerary; no
  implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define Graph 1 error format

- **Parts assisted:** Documented Problem Details fields for Graph 1 HTTP errors
  and the separate failed-state representation returned by GET.
- **User decision:** Approved MCP-style Problem Details and a safe `error.code`
  in the successful read of a failed run.
- **Limitations:** Error type URIs and remaining code mappings are open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define Graph 1 GET schemas

- **Parts assisted:** Documented state-specific closed Graph 1 GET server
  schemas and persistence of safe failure codes.
- **User decision:** Approved `warning: null`, bounded `repairCount`, the
  state-specific fields and explicit handling of failure-state write errors.
- **Limitations:** Crash recovery and Graph 2 response schemas remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define Graph 1 crash recovery

- **Parts assisted:** Documented a transactional outbox, worker lease/fencing
  and fail-closed recovery for interrupted Graph 1 workers.
- **User decision:** Do not automatically rerun a claimed graph after worker
  crash; fail the run and require a new key for a new attempt.
- **Limitations:** Lease, transaction and message details remain to be designed;
  no implementation or migration was performed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define Graph 1 concurrency invariants

- **Parts assisted:** Documented consistent run context creation and protected
  readiness, authorization and catalog/menu snapshot transitions.
- **User decision:** Approved these invariants and real PostgreSQL race tests.
- **Limitations:** Exact isolation, locking or versioning remains to be proven;
  no implementation or migration was performed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define worker authorization boundary

- **Parts assisted:** Documented the selected run-scoped worker capability
  alongside service authentication and write fencing.
- **User decision:** Require scoped internal authority without trusting
  Python- or model-supplied owner/group identity.
- **Limitations:** Token and internal operation contracts remain open; the
  existing handler is not claimed to enforce the proposed boundary.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Bound Graph 1 model input

- **Parts assisted:** Documented existing trip/member bounds and an explicit
  UTF-8 byte limit for the planning-data projection.
- **User decision:** Limit the serialized projection to 262,144 bytes and
  fail explicitly without truncation before calling the model.
- **Limitations:** Provider token and context limits still need verification.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define Graph 1 error codes

- **Parts assisted:** Documented selected validation, authorization,
  confirmation and worker interruption error codes.
- **User decision:** Approved the proposed status/code mappings, including
  `422 insufficient-candidates` and `503 worker-interrupted`.
- **Limitations:** Problem type URIs and any remaining mappings need review.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define Graph 1 HTTP conventions

- **Parts assisted:** Documented CSRF, Origin, caching, confirmation header and
  Problem Details URI conventions for the public Graph 1 endpoints.
- **User decision:** Approved the proposed conventions consistent with existing
  Feature 3 and MCP patterns.
- **Limitations:** No endpoints or security checks were implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define confirmation schema

- **Parts assisted:** Documented required confirmation arrays, closed
  request/response shapes, ordering and concurrency behavior.
- **User decision:** Approved explicit empty pins and exactly one successful
  concurrent valid confirmation.
- **Limitations:** No confirmation endpoint or contract tests were implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define Graph 1 internal responsibilities

- **Parts assisted:** Documented worker/Core responsibilities for proposal
  validation, trusted menu/catalog capture and ready-state commit.
- **User decision:** Keep run-management operations separate from MCP tools
  and do not trust worker-supplied prices or snapshot values.
- **Limitations:** Internal endpoint payloads and trusted result staging remain
  open; no implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define Graph 1 message envelope

- **Parts assisted:** Documented minimal command and result message fields,
  correlation and durable notification principles.
- **User decision:** Approved messages without private planning data or
  capability credentials.
- **Limitations:** Secure capability delivery and broker details remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define worker claim bootstrap

- **Parts assisted:** Documented authenticated claim of a pending command and
  issuance of a run/lease-scoped capability without putting it on the broker.
- **User decision:** Approved claim as the initial capability exception and
  acknowledged the trusted worker-role boundary.
- **Limitations:** Role authentication, capability format and durations remain
  open; no implementation or security verification was performed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define trusted candidate staging

- **Parts assisted:** Documented Core-controlled staging during the single
  `get_menu` call and conditional commit of matching candidate snapshots.
- **User decision:** Reject relevant catalog changes before readiness with
  `409 candidate-catalog-changed` rather than calling the tool again.
- **Limitations:** Staging storage and catalog version/locking need design;
  no implementation or migration was performed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [working candidate contract](docs/contract/feature-4/graph1-candidates.md).

## 2026-12-13 -- Define worker lease timing

- **Parts assisted:** Documented worker lease, heartbeat and capability timing
  and their relationship to the active-run limit.
- **User decision:** Approved a 30-second lease and approximately 10-second
  heartbeats as initial design values.
- **Limitations:** Timing and recovery transactions need validation against
  actual infrastructure; no implementation was added.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Define asynchronous run acceptance

- **Parts assisted:** Documented a bounded initial POST wait and a durable
  `202` acceptance response when candidate collection is still running.
- **User decision:** Wait up to 20 seconds after run/outbox commit, then return
  `202` and a GET location instead of implying candidates are ready.
- **Limitations:** The deadline for an unclaimed command remains open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Bound command claim wait

- **Parts assisted:** Documented a deadline and race-safe failure for commands
  that are never claimed by a worker.
- **User decision:** Fail unclaimed runs after five minutes without resetting
  the separate lease or active-execution limits.
- **Limitations:** Recovery implementation and operational timing validation
  remain future work.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define run key lifetime

- **Parts assisted:** Documented how long a Graph 1 run creation
  idempotency key remains bound to its planning session.
- **User decision:** Keep the binding while the session is retained rather
  than expiring it after 24 hours.
- **Limitations:** Session deletion and post-deletion key reuse remain separate.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Define run creation request

- **Parts assisted:** Documented the closed run creation request, date/time
  validation and exact starting-place lookup.
- **User decision:** Approved ascending consecutive dates, same-day times
  through `23:59` and no new prohibition on past dates.
- **Limitations:** No public run endpoint or contract tests were implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [F4 specification](docs/Specs/feature-4-agent-through-seven-tools.md).

## 2026-12-13 -- Draft Graph 1 internal operations

- **Parts assisted:** Added a working contract for the selected internal
  run-management paths and responsibilities.
- **User decision:** Approved claim, renewal, context, proposal, completion and
  failure operations separate from model-facing MCP tools.
- **Limitations:** Wire schemas, authentication details and accounting remain
  open; no endpoints were implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [internal contract](docs/contract/feature-4/graph1-internal-operations.md).

## 2026-12-13 -- Define run budget reservations

- **Parts assisted:** Clarified atomic tool-call and model-repair reservation
  and auditing once the shared limit is reached.
- **User decision:** Count authorized malformed calls and failed repairs;
  audit blocked tool attempts without increasing the 12-slot counter.
- **Limitations:** Repair wire operation and active-time accounting remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [internal contract](docs/contract/feature-4/graph1-internal-operations.md).

## 2026-12-13 -- Define active-time accounting

- **Parts assisted:** Documented which work consumes the shared 90-second active
  budget and the required durable accounting and late-result rejection.
- **User decision:** Approved excluding queue/user/client waits and failing
  closed if a worker crashes mid-segment.
- **Limitations:** Cross-process clock and accounting details remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [internal contract](docs/contract/feature-4/graph1-internal-operations.md).

## 2026-12-13 -- Review Graph 1 implementation contracts

- **Parts assisted:** Updated the internal boundary, message, fingerprint,
  concurrency and test-first implementation documentation.
- **User decision:** Approved the proposed Graph 1 directions and requested
  their inclusion in the project contracts before contract testing.
- **Limitations:** No endpoints or tests were implemented. Remaining wire,
  accounting and transaction details are explicitly identified as open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [internal contract](docs/contract/feature-4/graph1-internal-operations.md).

## 2026-12-13 -- Add Graph 1 HTTP security contract tests

- **Parts assisted:** Added test-first coverage for public and internal HTTP
  authentication, CSRF/Origin and the MCP capability boundary.
- **User decision:** Requested contract tests before Graph 1 implementation.
- **Validation:** Build succeeded; the focused run had 46 passing existing MCP
  cases and 22 expected failing new cases against the current implementation.
- **Limitations:** Other Graph 1 contract cases remain to be written. No
  application behavior or existing tests were changed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [new HTTP tests](tests/AITravelPlanner.ContractTests/Feature4Graph1SecurityHttpContractTests.cs).

## 2026-12-13 -- Add Graph 1 create contract tests

- **Parts assisted:** Added test-first create-request and pending-run cases
  using an isolated PostgreSQL fixture with synthetic data.
- **User decision:** Requested further contract tests and approved applying
  existing migrations only to an isolated test database in a container.
- **Validation:** Build succeeded with no warnings; all 29 focused cases fail
  against the missing endpoint, before their later assertions are exercised.
- **Limitations:** Outbox durability, the 20-second wait, replay and other
  Graph 1 contracts still require tests; no application behavior was changed.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md),
  [create tests](tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs)
  and [implementation plan](docs/implementation/feature-4-graph1-implementation-plan.md).

## 2026-12-13 -- Add replay, outbox and wait contract tests

- **Parts assisted:** Added eight focused cases for in-progress replay,
  concurrent same-key requests, outbox visibility and the initial wait.
- **Validation:** Build succeeded without warnings. All eight new cases failed
  before their later assertions because the create endpoint returned `404`.
- **Limitations:** Atomic rollback, exact command/envelope and exact post-commit
  timing are not proved; terminal replay and authorization remain to test.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [create tests](tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs).

## 2026-12-13 -- Add group and replay authorization contract tests

- **Parts assisted:** Added seven cases for missing budgets, group membership
  and replay against the original group.
- **Validation:** Build succeeded without warnings; the seven focused cases
  failed before their later assertions because run creation returns `404`.
- **Limitations:** Terminal replay, atomic rollback, message envelope and
  deterministic post-commit timing remain open.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [create tests](tests/AITravelPlanner.ContractTests/Feature4Graph1CreateHttpContractTests.cs).

## 2026-12-13 -- Test terminal replay, outbox and the post-commit deadline

- **Parts assisted:** Added terminal replay, outbox rollback/envelope and
  controllable-clock tests, plus a no-active-group case.
- **User decision:** Reuse the existing outbox table, use a controllable clock
  and define a valid failed-state fixture before testing terminal replay.
- **Validation:** Build succeeded without warnings. The full create class
  produced 1 passing fixture check and 49 failing cases against the missing
  endpoint; deeper contract assertions have not yet been reached.
- **Limitations:** Worker notification, early completion, published messages
  and real concurrent races still require integration tests.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [Graph 1 decisions](docs/implementation/feature-4-graph1-decisions.md).

## 2026-12-13 -- Start Graph 1 creation foundations

- **Parts assisted:** Implemented request and group/budget validation, the
  versioned request fingerprint and a transactional active-group reader.
- **Validation:** Build succeeded without warnings; 38 focused validation and
  PostgreSQL reader tests passed using existing migrations in a disposable
  test container.
- **Limitations:** These components are not connected to an endpoint; run
  creation, snapshots, replay, outbox and the internal boundary remain open.
  Step 1 is not complete.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [implementation plan](docs/implementation/feature-4-graph1-implementation-plan.md).

## 2026-12-13 -- Read Graph 1 member context

- **Parts assisted:** Extended the transactional group reader to assemble
  member aliases, caps, interests and visited-place IDs in memory.
- **Limitations:** No snapshot is persisted and the remaining Step 1
  transaction, replay and worker authorization are not implemented.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-13 -- Implement Graph 1 creation services

- **Parts assisted:** Added starting-place validation, atomic run/context/outbox
  creation, replay authorization, membership race protection and an internal
  capability-checked context read.
- **Validation:** Build succeeded without warnings and 121 focused tests
  passed. The separate MCP capability security test still fails.
- **Limitations:** The public API, capability issuance and MCP fencing remain
  incomplete; Step 1's full gate is not met. New migrations were applied only
  to approved disposable test containers.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md) and
  [implementation plan](docs/implementation/feature-4-graph1-implementation-plan.md).

## 2026-12-13 -- Add initial claim and MCP lease boundary

- **Parts assisted:** Added immutable dispatch intent, initial claim, capability
  issuance and MCP lease/fence checks with atomic tool-slot reservation.
- **Validation:** Build succeeded without warnings; 66 focused tests passed,
  including PostgreSQL-backed concurrent claim and last-slot tests. MCP tool
  contract fixtures use a test guard and do not prove the real security boundary.
- **Limitations:** Step 1 is not complete. Public endpoints, lease renewal,
  watchdog, broker/worker integration and later-step dependencies remain open.
  Migrations ran only in approved disposable PostgreSQL test containers.
- **Evidence:** See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-14 -- Start Graph 1 MVP validation

- Added Core proposal schema and reference validation; build and 10 focused
  test cases passed.
- The validator is not yet wired to persistence; Graph 1 remains incomplete.
- See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-14 -- Stage and complete Graph 1 candidates

- Added versioned proposal storage and trusted snapshot staging/completion.
- Build and 58 selected tests passed; the new migration ran only in an
  approved disposable PostgreSQL container. The worker and public flow remain
  incomplete.
- See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).

## 2026-12-14 -- Fix Graph 1 CI checks

- Corrected cross-platform default data paths and addressed C# formatting and
  analyzer diagnostics without changing test expectations.
- Repository format and lint passed locally; tests passed with 361 successful
  and two opt-in end-to-end cases skipped. Linux paths were checked separately;
  the Linux CI run remains necessary.
- See [the detailed PA3 log](docs/AI_LOG/AI_LOG_PA3.md).
## 2026-12-14 — PlannerAgent Graph 2 event and validation flow

- **Tool / model:** Copilot SDK / VS Code coding assistant.
- **Parts assisted:** Corrected the `PlacesConfirmedIntegrationEvent` name and
  traced `runId` handling; changed Graph 2's selection, schedule repair,
  validation and successful completion-event flow; explained loaded contexts,
  model input/output, counters, RabbitMQ exchange and OTEL settings.
- **Changed through user direction:** The user specified the Graph 2
  tool-selection/repair/validation loop, required V1–V5 checks, hard budget
  caps that interests cannot override, and completion publication with `runId`
  only after a valid plan.
- **Validation and limits:** PlannerAgent tests passed (29 passed, 1 skipped),
  Ruff passed, and .NET tests passed (215). The Gemini key was only checked
  locally for presence and SDK initialization; no live Gemini API request was
  made and no key value was recorded.
- **Evidence:** [Detailed PA#3 activity log](docs/AI_LOG/AI_LOG_PA3.md),
  [Graph 2 flow](docs/ai-travel-planner-langgraph-flow.md),
  [Core MCP validator](src/Infrastructure/Mcp/McpToolService.cs), and
  [PlannerAgent](src/PlannerAgent/).

## 2026-12-16 -- Fix Graph 2 worker authentication against Core

- **Tool / model:** Claude / Cursor Agent mode.
- **Parts assisted:** Diagnosed a deployed `401 service-unauthenticated` on
  `POST /internal/agent/runs/{runId}/graph2-claims` that dead-lettered the
  `places-confirmed` message after three retries. Core's
  `Graph1InternalController.AuthenticateWorker` and `McpToolsController`
  compare `X-MCP-Secret-Key` with `Graph1:WorkerSecret`, but the Python
  `HttpPlanningToolClient` sent `MCP_SECRET_KEY`. Changed `from_settings` to
  read `graph1_worker_secret`, which fixes the Graph 2 claim, `/mcp/tools`
  calls and lease renewal because they share one stored secret. Updated the
  PlannerAgent README and `.env.example`, adjusted the existing CA-file test
  and added a test asserting the worker secret, not the MCP secret, is sent.
- **Changed through human review:** The user asked for the failure to be
  investigated and approved the recommended fix.
- **Rejected through human review:** No Core authentication rule was relaxed
  and no existing test expectation was rewritten to accept the old header
  value; `MCP_SECRET_KEY` stays configurable but unused.
- **Validation and limits:** PlannerAgent tests passed (68 passed, 1 skipped)
  and Ruff reported no issues using the project virtual environment. No live
  deployment was exercised; the fix takes effect only after the PlannerAgent
  image is redeployed with `GRAPH1_WORKER_SECRET` matching Core's
  `Graph1__WorkerSecret`.
- **Evidence:** [MCP client](src/PlannerAgent/app/agent/mcp_client.py),
  [MCP client tests](src/PlannerAgent/tests/test_mcp_client.py), and
  [Core internal controller](src/WebApi/Controllers/Graph1InternalController.cs).
- **Suggested commit:** `fix(graph2): send the Graph 1 worker secret to Core`.

## 2026-12-16 -- Bind the F5 private draft on the owner's first persist

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Parts assisted:** Followed the teammate's draft-first flow for F5 and
  removed the unapproved Graph 2 internal handoff.
- **Changed through human review:** The user asked to switch to the
  teammate's flow and approved deleting the unapproved
  `graph2-draft-handoff.md` contract.
- **Rejected through human review:** The internal worker handoff as the path
  that creates the schedule.
- **Validation and limits:** Build clean; backend 378 passed, 2 skipped;
  frontend lint has only a pre-existing warning and `tsc` reports no errors.
  The F5 draft endpoints still have no contract tests.
- **Evidence:** [Detailed PA4 log](docs/AI_LOG/AI_LOG_PA4.md),
  [F5 contract](docs/contract/feature-5/private-drafts.md).
- **Suggested commit:** `feat(f5): bind the private draft on the owner's first persist`.

## 2026-12-16 -- Edit and save the F5 private draft from the review page

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Parts assisted:** Completed the Review your plan page (editable stop
  times, item quantities, stop removal and Save draft), added the backend
  `POST /agent/runs/{runId}/draft` binding, fixed the index-based merge crash,
  added seven draft contract tests and documented each F5 endpoint.
- **Changed through human review:** The user asked to finish the review page,
  then to fix the crash and to write a detailed F5 contract.
- **Rejected through human review:** Matching stops by array position; no
  existing test or validator rule was changed.
- **Validation and limits:** Backend build clean; contract suite 385 passed,
  2 opt-in end-to-end skipped; frontend type check clean and lint has only a
  pre-existing warning. The dev server must be restarted to serve the new
  endpoint; no live deployment was exercised.
- **Evidence:** [Detailed PA4 entry](docs/AI_LOG/AI_LOG_PA4.md),
  [F5 contract](docs/contract/feature-5/private-drafts.md),
  [draft contract tests](tests/AITravelPlanner.ContractTests/ScheduleDraftHttpContractTests.cs).
- **Suggested commit:** `feat(f5): edit and save the private draft from the review page`.
