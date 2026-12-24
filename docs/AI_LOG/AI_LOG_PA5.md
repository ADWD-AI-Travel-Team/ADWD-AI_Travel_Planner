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

---

## 2026-12-23 - F7 entry flow written into the docs

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope) and the AI log (criterion 6).
- **Branch:** `feat/7-concurrent-edit`.
- **Task given:** The user described the intended flow for a member who wants to create a plan: on "Plan a trip" pick Manual or Agent, then pick a group; in Manual, first see the group's saved plans or the member's own old drafts (or create new); then choose the number of days, add places from the catalog and edit dates, times, items and member quantities. They asked to update the related docs to match this flow.
- **Sources read:** `docs/Specs/feature-7-manual-planning.md`, `docs/contract/feature-7/README.md` and the four endpoint contracts, `knowledge/implementation/feature-7-manual-planning-implementation-plan.vi.md`, `src/WebFrontend/src/App.tsx`, `ManualPlanningPage.tsx`, `AIPlanningPage.tsx`, `ReviewPlanPage.tsx`, `apis/itinerary.ts`, `apis/groups.ts`, `src/WebApi/Controllers/ManualScheduleDraftsController.cs`, `src/Application/Abstractions/Storage/IScheduleDraftStore.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`.
- **What the assistant produced:**
  - `docs/Specs/feature-7-manual-planning.md`: the Flow section now states the mode-then-group order, the saved-plan/draft list before creating, choosing days before adding places, and reading members and caps from the group; the Contract section points at the real contract folder and lists `GET /planner (list)` as planned; three "Selected" decisions were added.
  - `docs/contract/feature-7/README.md`: a paragraph describing the entry flow, and the manual-drafts line no longer says the route is not in the code.
  - `docs/contract/feature-7/post-schedules-manual-drafts.md`: status changed to implemented, the day-before-place rule and the group-sourced members are described, entry-flow acceptance added.
  - `knowledge/implementation/feature-7-manual-planning-implementation-plan.vi.md`: an agreed user-flow section, decisions split into settled and open, and a rewritten frontend step (entry screen, real group/member data, mandatory setup before the place picker).
- **Changed through human review:** The user supplied the flow; the docs were written to it. The member-list question was answered as "read members from the group, do not add/remove them in the planner" instead of removing the section entirely.
- **Rejected:** Removing the member list because "everyone has a cap and goes anyway"; the planner cannot verify caps or show the lowest cap without it. Also not changed: V1-V5, the existing endpoint behavior and the existing tests.
- **How we checked it:** Each statement was checked against the code read above (routes in `App.tsx`, `createManualDraft` in `apis/itinerary.ts`, `getGroup` returning `members`/`capVnd`, the controller calling `CreateManualAsync`). Docs only, so no build or test command was run.
- **Limitations:** `ManualPlanningPage.tsx` is still a prototype with sample data and does not call the backend. The entry screen and the list of saved plans/drafts do not exist yet, and whether the number of days can be changed after the draft is created is unverified.
- **Evidence:** the four files listed under "What the assistant produced".
- **Suggested commit:** `docs(f7): record the entry flow in the F7 spec, contracts and implementation plan`.

---

## 2026-12-24 - F7 wiring, audit and bug fixes

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope), the F7 entry screen and manual editor, contract tests, and the AI log (criterion 6).
- **Branch:** `feat/7-concurrent-edit`.
- **Task given:** Finish the F7 implementation (entry screen, planning context, real manual editor), then review whether F7 is complete, record the fixed bugs in the AI log and provide a commit name for the pull request.
- **Sources read:** `docs/Specs/feature-7-manual-planning.md`, `docs/contract/feature-7/` (`README.md`, `get-planner.md`, `get-schedule-context.md`), `docs/implementation/feature-7-remaining-work-implementation-plan.md`, `src/WebApi/Controllers/PlannerListController.cs`, `ScheduleDraftsController.cs`, `ManualScheduleDraftsController.cs`, `SchedulesController.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `ScheduleSave.cs`, `src/Application/Schedules/ScheduleValidator.cs`, `src/WebFrontend/src/App.tsx`, `pages/PlanEntryPage.tsx`, `pages/ManualPlanningPage.tsx`, `pages/manual-planning.css`, `apis/itinerary.ts`, `apis/errors.ts`, `tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs`.
- **What the assistant produced:**
  - `GET /planner` (`PlannerListController`, `ScheduleDraftStore.ListAsync`) lists the bound group's saved plans plus the caller's private drafts, with day/stop counts; `GET /schedules/{id}/context` (`ScheduleDraftsController.Context`, `ScheduleDraftStore.ReadContextAsync`) returns dates, hours, starting place, group and members with aliases/caps. No new table or migration.
  - `PlanEntryPage.tsx` at `/plan`: mode (Manual/Agent) first, then group picker, then saved plans/own drafts and "Start a new manual plan"; `/manual-plan` redirects to `/plan`.
  - `ManualPlanningPage.tsx` at `/plan/manual` and `/plan/manual/:scheduleId`: real setup, F1 catalog, group members/caps, stop add/remove/reorder/drag, per-member quantities, private Update and Save to group, with 409 conflict handling and violation display.
  - `manual-planning.css` and `apis/itinerary.ts`: layout for the entry screen and editor, plus `getPlannerList` and `getScheduleContext`.
  - `Feature7ManualPlanningHttpContractTests.cs`: new tests for `/planner` visibility, `/context` owner-only read, and the Update-then-Save round trip.
- **Bugs found and fixed during the review:**
  1. **Draft revision JSON casing caused `500 An unexpected error occurred.` on Save.** `ScheduleDraftStore.CreateAsync`/`UpdateAsync` used `JsonSerializer.Serialize(days)` (PascalCase keys `Date`, `Stops`, `PlaceId`…), while `ScheduleSave.SaveOnceAsync` reads `schedule_revisions.Days` with `JsonSerializerOptions(JsonSerializerDefaults.Web)` + `UnmappedMemberHandling.Disallow` (camelCase only). The resulting `JsonException` surfaced as HTTP 500 `internal-error`. Reproduced against the running API with the exact stack trace, then fixed by serializing with `DaysJsonOptions = new(JsonSerializerDefaults.Web)` in both store methods. This also fixed `SummarizeDays` reading `"stops"` and the frontend reading camelCase fields after Update.
  2. **`Update draft` returned `400 invalid-draft-request` for an ordinary incomplete private draft.** The frontend sent days with zero stops (backend requires 1–12 stops/day) and filtered out all zero-quantity item rows (backend requires ≥1 item/stop). `toDays` now omits empty days and keeps zero-quantity item rows so partial drafts persist; a new blocker prevents Save until at least one member has quantity ≥1.
  3. **Save rejected with only the generic `Fix the listed schedule issues before saving.` message.** The backend returns a `violations` array in the Problem Details extension, but the manual page ignored it. The `Save rejected` banner now lists each `[Vx] message` from `readSaveViolations`, matching `ReviewPlanPage`.
  4. **An existing/reloaded draft lost catalog names and prices in the UI.** `toStops` filled `placeId`/`itemId` as labels and `priceVnd: null`, so cost summaries showed "Price unavailable" and the `hasUnavailablePrice` blocker made Save impossible after reload. An effect now hydrates `placeCache` and stop names/authoritative prices from `GET /places/{id}`; genuinely unavailable prices still stay `null` (AC8).
  5. **PostCSS build overlay `Unexpected }` in `manual-planning.css`.** A media-query edit left an extra closing brace; the four rules were moved back inside `@media (max-width: 820px)`.
  6. **Pre-existing broken test fixture `Save_rejects_a_manual_violation_without_publishing`.** Its Save request omitted the mandatory `Idempotency-Key` header, so it returned 400 before reaching the intended 422 V1 assertion. Added `Guid.NewGuid()` to the request while keeping all assertions unchanged.
- **Changed through human review:** The user reported the real browser errors (`An unexpected error occurred.`, then `Save rejected`), which directed the diagnosis to the running API instead of the prototype assumptions. The user restarted the backend to load the fixed DLL.
- **Rejected:** Weakening V1–V5 or the structural limits to make Save pass; adding a new migration or table; committing `bin`, `obj` or `node_modules/.tmp` build output; committing or pushing automatically.
- **How we checked it:** Reproduced the 500 via HTTP against the running backend and read the `JsonException` stack trace; after the fix, reproduced `PUT /draft` → 200 and `POST /save` → 201. Ran all documented checks: `bash scripts/check-lint.sh` (1 pre-existing warning in `PrototypeStateContext.tsx`), `check-format.sh`, `check-types.sh` (0 warnings, 0 errors), `check-tests.sh` (402 passed, 2 skipped Docker-dependent Feature4 integration tests, 0 failed).
- **Limitations:** F7's AC9 wall-time measurement and F8/F9 editing/collaboration belong to later features; changing the trip dates/daily window after draft creation is still unsupported. A few open decisions in the F7 spec (`isPartial` cost label, exact blocker schema, departure-leg validation) remain review items. No ten-request comparison experiment was run.
- **Evidence:** `docs/AI_LOG/AI_LOG_PA5.md`, `docs/contract/feature-7/get-planner.md`, `get-schedule-context.md`, the files listed above, and the passing repository checks.
- **Suggested commit:** `feat(f7): complete manual planning entry, editor and fix draft Save serialization`.
