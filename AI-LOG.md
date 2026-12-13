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
