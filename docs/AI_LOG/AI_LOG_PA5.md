# AI log - PA#5: final build and operations

This file records the assistant's work for PA#5. Entries are appended in order;
each one names the tool and model, the part of the rubric, the branch, what
changed and what was rejected. The PA#4 log is in
[`AI_LOG_PA4.md`](AI_LOG_PA4.md).

---

## 2026-12-20 - F7 spec and endpoint contracts

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope), the F7 contract documents.
- **Branch:** `feat/7-concurrent-edit` (the branch name predates the finding that F7 is manual planning, not concurrent editing).
- **Task given:** Translate the F7 spec into Vietnamese, then write one contract per endpoint in the style of features 1 and 4, put them in `docs/`, switch them to English, and log the work.
- **Sources read:** `docs/Specs/feature-7-manual-planning.md`, `knowledge/contract/feature-1/get-places.vi.md` (structure reference), `src/WebApi/Controllers/ScheduleDraftsController.cs`, `src/WebApi/Controllers/SchedulesController.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `src/Infrastructure/Schedules/ScheduleSave.cs`, `src/Application/Schedules/ScheduleSaveContracts.cs`.
- **How we checked it:** Every limit and error code in the contracts (262144-byte body, 1-7 days, 1-12 stops, `revision-conflict`, `draft-already-saved`, `already-saved`, `planning-context-changed`, `idempotency-key-reused`, `budget-not-configured`, `invalid-schedule`) was read from the code, not invented.
- **What the assistant produced:**
  - `knowledge/Specs/feature-7-manual-planning.vi.md`: Vietnamese translation of the F7 spec, keeping endpoint paths, error codes and field names untranslated.
  - `knowledge/contract/feature-7/`: Vietnamese contracts (README plus four endpoint files).
  - `docs/contract/feature-7/`: the English versions (README, `post-schedules-manual-drafts.md`, `get-schedule-draft.md`, `put-schedule-draft.md`, `post-schedule-save.md`).
- **Changed through human review:** The first pass had a single combined contract file; the user asked for the per-endpoint layout of the earlier features, so it was split and the combined file was deleted. The user then asked for the docs to be in English.
- **Rejected through human review:** Keeping the docs in Vietnamese; the single combined file.
- **Validation:** The three existing endpoints' contracts match the controllers and stores read above. No code was changed, so no tests were run.
- **Limitations:** `POST /schedules/manual-drafts` is a proposal, not in the code. The manual-drafts body, the 409 UI behavior and the `isPartial` cost label are still open decisions listed in the README.
- **Evidence:** `docs/contract/feature-7/`, `knowledge/contract/feature-7/`, `knowledge/Specs/feature-7-manual-planning.vi.md`.
- **Suggested commits:** `docs(contract): add the F7 manual-planning endpoint contracts`, `docs(spec): add the F7 spec in Vietnamese`.

---

## 2026-12-22 - F7 implementation plan

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope) and the AI log (criterion 6).
- **Branch:** `feat/7-concurrent-edit`.
- **Task given:** Write an implementation plan into the implementation folder and log it.
- **Sources read:** `docs/Specs/feature-7-manual-planning.md`, `docs/contract/feature-7/`, `src/Application/Abstractions/Storage/IScheduleDraftStore.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `src/WebApi/Controllers/SchedulesController.cs`, `knowledge/implementation/feature-4-mcp-tools-implementation-plan.vi.md` (format reference), `AGENTS.md`.
- **What the assistant produced:** `docs/implementation/feature-7-manual-planning-implementation-plan.md` (English, canonical) and `knowledge/implementation/feature-7-manual-planning-implementation-plan.vi.md` (Vietnamese reading copy). The plan covers scope, current repo state, five decisions to settle, five implementation steps starting with red contract tests, and a definition of done.
- **Changed through human review:** None in this entry; the user had previously asked for contracts in `docs/` in English, which this plan follows.
- **Rejected:** Using `CreateAsync(runId, days)` for manual drafts (it requires an AgentRun); changing V1-V5 or the existing tests; running migrations/deploy or committing code without approval; implementing F8/F9 under the name F7.
- **How we checked it:** The plan's current-state table was derived by reading the draft-store interface, draft store and Save controller. No code was changed, so no build/test command was run.
- **Limitations:** The schema's support for origin `manual` and `runId=null` is unverified; a migration may be needed but requires separate approval. The manual-draft request body remains a proposal.
- **Evidence:** `docs/implementation/feature-7-manual-planning-implementation-plan.md`, `knowledge/implementation/feature-7-manual-planning-implementation-plan.vi.md`.
- **Suggested commit:** `docs(implementation): add the F7 manual-planning implementation plan`.

---

## 2026-12-22 - F7 manual planning UI prototype

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope), UI preparation for F7.
- **Branch:** `feat/7-concurrent-edit`.
- **Task given:** Convert the supplied `f7_plan_manually_ai_travel_planner.html` design into the React/TypeScript frontend of this project.
- **Sources read:** `c:/Users/nhant/Downloads/f7_plan_manually_ai_travel_planner.html`, `src/WebFrontend/src/App.tsx`, `src/WebFrontend/src/components/PlacesHeader.tsx`, `src/WebFrontend/src/pages/AIPlanningPage.tsx`, `src/WebFrontend/src/pages/ReviewPlanPage.tsx`, `src/WebFrontend/src/pages/planning.css`, `src/WebFrontend/src/index.css`, `src/WebFrontend/tailwind.config.js`, `docs/contract/feature-7/`.
- **What the assistant produced:** `src/WebFrontend/src/pages/ManualPlanningPage.tsx` and `manual-planning.css`; a protected `/manual-plan` route and a "Plan manually" navigation item. The page keeps all eleven prototype states from the design and implements local interactions for setup, filters, day tabs, adding/removing/moving stops, catalog-item choice, per-member quantities, banners, Update draft and Save to group.
- **Changed through human review:** The standalone Tailwind/HTML prototype was turned into a project page using the shared header, project CSS variables, React state and accessible controls instead of DOM string assembly.
- **Rejected:** Calling draft/save APIs from this UI step; using a separate design system or CDN Tailwind; committing build output (`bin`, `obj`, `node_modules/.tmp`).
- **How we checked it:** `npm run lint` passed with one pre-existing warning in `PrototypeStateContext.tsx`; `npx tsc -b` passed; `bash scripts/check-types.sh` passed with 0 warnings and 0 errors. The page was not exercised in a browser in this step.
- **Limitations:** All data are prototype samples. The page does not create a real draft, call a model, use the backend validator or persist anything; API integration remains a later task. F7 is manual planning, while "editing together" belongs to F8/F9.
- **Evidence:** `src/WebFrontend/src/pages/ManualPlanningPage.tsx`, `src/WebFrontend/src/pages/manual-planning.css`, `src/WebFrontend/src/App.tsx`, `src/WebFrontend/src/components/PlacesHeader.tsx`.
- **Commit:** `feat(frontend): convert the F7 manual planning UI to React`.

---

## 2026-12-22 - F7 contract tests

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope), contract tests, and the AI log (criterion 6).
- **Branch:** `feat/7-concurrent-edit`.
- **Task given:** Write contract tests for F7 in the style of the existing HTTP contract suite.
- **Sources read:** `docs/contract/feature-7/README.md` and its four endpoint contracts, `docs/implementation/feature-7-manual-planning-implementation-plan.md`, `tests/AITravelPlanner.ContractTests/Graph1PostgresFixture.cs`, `ScheduleDraftHttpContractTests.cs`, `ScheduleSaveHttpContractTests.cs`, `src/WebApi/Controllers/GroupApiControllerBase.cs`, `ScheduleDraftsController.cs`, `SchedulesController.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `ScheduleSave.cs`, `src/Infrastructure/Graph1/Graph1GroupLock.cs`, `src/Application/Schedules/ScheduleSaveContracts.cs`, `src/Domain/Entities/*.cs`.
- **What the assistant produced:** `tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs` with 11 HTTP tests and private seed helpers on `Graph1PostgresFixture`. The suite covers session/CSRF/membership checks and the `budget-not-configured` rule for the proposed `POST /schedules/manual-drafts`; owner-only `GET`; stale revision conflict, structural limit and `draft-already-saved` on `PUT`; and idempotent replay, V1 rejection without publishing, and post-save draft refusal on `POST save`.
- **Changed through human review:** None in this entry. The tests follow the existing `WebApplicationFactory` plus Testcontainers pattern and the F7 contract documents.
- **Rejected:** Implementing the missing manual-draft endpoint just to make the new tests green; modifying existing tests or V1-V5; committing `bin`, `obj` and other build output.
- **How we checked it:** `dotnet build AITravelPlanner.sln --configuration Release --no-restore` passed with 0 warnings and 0 errors; `bash scripts/check-format.sh` passed. Runtime tests could not be executed here because the Docker daemon is unavailable (`npipe:////./pipe/dockerDesktopLinuxEngine`), so `Graph1PostgresFixture` cannot start its PostgreSQL container.
- **Limitations:** The five manual-draft tests are intentionally red until `POST /schedules/manual-drafts` is implemented, as required by the test-first plan; the other six exercise existing endpoints and were verified only by compilation, not execution. The manual-draft request body remains a proposal. Cases already covered by `ScheduleSaveHttpContractTests.cs` (missing `Idempotency-Key`, stale Save revision, invalid-save-request) are not duplicated.
- **Evidence:** `tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs`.
- **Commit for the tests:** `test(contract): add F7 manual planning HTTP contract tests` (`213178f`).
- **Suggested commit for the AI log:** `docs(ai-log): record the F7 contract tests`.
