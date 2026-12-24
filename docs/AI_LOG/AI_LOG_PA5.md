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
# AI-LOG - PA5

Append-only activity log for PA5. Entries record assistant output, observed
validation and human direction. `TODO(human)` means human feedback has not been
supplied for that entry; it is not evidence of an action that occurred.

## 2026-12-23 - Share storage for moments and business promotions

- **Tool / model:** Codex agent; model identity varied during the conversation.
- **Part of the work:** PA5 F10.1 posts and F10.2 business promotion approval.
- **Task given:** The user asked whether promotional posts and moment posts
  could share a database schema with a few differences, then approved the
  proposal and requested specification/contract updates, implementation, and
  tests for posts.
- **Sources read:** F10.1/F10.2 feature specs, existing moment endpoint contract,
  moment entity/configuration/service/controller, Identity user and authentication
  code, database context, migrations, and existing persistence-model tests.
- **How we found the problem:** The initial moment slice used `moment_posts`,
  while the draft promotion spec described a separate `business_promotions`
  table. The referenced F10.2 line 63 described admin queue pagination rather
  than storage.
- **What the assistant produced:**
  - Shared `Post` entity and `posts` mapping, distinguished by `kind`, with
    nullable title/moderation/withdrawal fields and kind-dependent checks.
    `account_id` remains the common author/business account reference.
  - Separate `PromotionDecision` entity and audit table keyed by post ID.
  - Promotion DTOs, service, dependency registration, and business/admin
    submission, private read, queue, decision, and withdrawal endpoints.
  - Updated moment creation/feed to use shared storage and filter promotions
    by approval/withdrawal state.
  - Generated `AddSharedPostsAndPromotions`, then edited its initially destructive
    drop/recreate approach to rename the existing moment table and add columns.
  - Updated F10.1/F10.2 data descriptions and moment contract; added
    [promotion contract](../contract/feature-10/business-promotions-approval.md),
    HTTP examples, and two persistence-model tests.
- **Changed through human review:** The user accepted a shared post schema and
  explicitly requested implementation and tests.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** `dotnet build --no-restore` passed with zero warnings/errors.
  Both focused `PostPersistenceModelTests` passed. `git diff --check` passed.
  The broader contract test attempt encountered Docker named-pipe access denial
  and Windows Event Log access failures; no successful full-suite result was
  recorded.
- **Limitations:** Only model-mapping tests were added, not HTTP behavior or
  PostgreSQL approval/withdrawal race tests. Queue cursor pagination is not
  implemented. Concurrent decision/submission limits, migration round-trip
  behavior, and agent exclusion were not demonstrated by these two tests.
  No migration was applied to a database. Existing unrelated/uncommitted work
  was retained. This entry records implementation output, not full F10 acceptance.
- **Evidence:** [Post.cs](../../src/Domain/Entities/Post.cs),
  [Promotions.cs](../../src/Infrastructure/Social/Promotions.cs),
  [PromotionsController.cs](../../src/WebApi/Controllers/PromotionsController.cs),
  [post tests](../../tests/AITravelPlanner.ContractTests/PostPersistenceModelTests.cs),
  [shared migration](../../src/Infrastructure/Persistence/Migrations/20261223134945_AddSharedPostsAndPromotions.cs).

## 2026-12-23 - Create a separate promotion moderation frontend

- **Tool / model:** Codex agent.
- **Part of the work:** PA5 administrator promotion review UI.
- **Task given:** Create an `AdminFrontend` website for administrators to approve
  promotions.
- **Sources read:** Existing frontend dependency versions and Vite configuration,
  authentication controller, and promotion endpoints from the preceding work.
- **What the assistant produced:** A separate React + TypeScript application
  with administrator sign-in, pending/approved/rejected filters, submission
  preview, approval, rejection requiring a reason, refresh/sign-out, loading/error
  states, responsive CSS, and a development API proxy. Added setup documentation.
- **Changed through human review:** The user requested the separate frontend.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** `git diff --check` passed. Initial npm invocation failed because
  PowerShell blocked `npm.ps1`; retrying with `npm.cmd` in offline mode failed
  because required packages were not cached.
- **Limitations:** No successful dependency installation, frontend build, UI test,
  or browser verification was recorded. Backend Origin configuration must match
  the serving origin; simultaneous member/admin-origin operation was not verified.
  The UI displays up to 50 queue items, not cursor pagination. No administrator
  account or role was provisioned.
- **Evidence:** [AdminFrontend](../../src/AdminFrontend/),
  [setup instructions](../../src/AdminFrontend/README.md).

## 2026-12-23 - Clarify member/business post UI and role support

- **Tool / model:** Codex agent.
- **Part of the work:** PA5 implementation status clarification.
- **Task given:** The user asked whether the member frontend supports viewing
  and creating posts for businesses and normal users, then twice clarified
  whether the system already recognizes a business role.
- **Sources read:** `FeedPage.tsx`, `moments.ts`, frontend route/navigation
  references, and the previously inspected Identity/promotion implementation.
- **What the assistant produced:** Explained that `/feed` supports moment
  creation and feed viewing, but business promotion submission/status/withdrawal
  controls and promotional titles/labels are missing from the member UI.
  Confirmed that backend Identity checks recognize the `business` role, while
  role creation/assignment in the running database has not been verified and
  normal registration does not grant that role.
- **Changed through human review:** The repeated role question clarified that
  recognizing the role must be distinguished from automatic provisioning.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** Read-only source inspection; no UI or role provisioning changes.
- **Limitations:** The running database was not queried. No business-role account
  was created or assigned. The persistence tests do not verify posting/UI behavior.
- **Evidence:** [FeedPage.tsx](../../src/WebFrontend/src/pages/FeedPage.tsx),
  [moments API client](../../src/WebFrontend/src/apis/moments.ts),
  [promotion controller](../../src/WebApi/Controllers/PromotionsController.cs).

## 2026-12-23 - Record PA5 requests and outcomes

- **Tool / model:** Codex agent / GPT-6.1.
- **Part of the work:** PA5 AI assistance traceability.
- **Task given:** Log this conversation's requests in `AI_LOG_PA5.md`, using
  `AI_LOG_PA4.md` as the format sample.
- **Sources read:** PA4 log introduction/sample entries and this conversation.
- **What the assistant produced:** This log, separating requested work,
  implementation output, user direction, observed validation, and unfinished work.
- **Changed through human review:** User explicitly selected the PA5 destination
  and PA4 format reference.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** Documentation whitespace check; no application changes in this
  logging step.
- **Limitations:** TODO(human): review the recorded outcomes. No commits, pushes,
  deployments, migrations, or role assignments were performed by this logging step.


## 2026-12-23 - Redesign Travel moments feed and add Moments nav link

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 F10.1 member feed UI and navigation consistency.
- **Task given:**
  1. Replace the minimal `/feed` header with the shared app header bar, replace the raw Place ID input with a place selector, and redesign the page (attaching a screenshot showing `"An unexpected error occurred."`).
  2. Add the missing **Moments** navigation link when viewing **My places**.
- **Sources read:** `FeedPage.tsx`, `moments.ts`, `places.ts`, `PlacesHeader.tsx`, `GroupsHeader.tsx`, `MyPlacesPage.tsx`, `ProfilePage.tsx`, `places.css`, `groups.css`, `App.css`, `index.css`, `index.html`, `PlacesQueryParser.cs`, `EfPlaceCatalog.cs`, `MomentsController.cs`, `MomentPosts.cs`, `MomentContracts.cs`, and `docs/contract/feature-10/moments-initial-slice.md`.
- **What the assistant produced:**
  - Updated [FeedPage.tsx](../../src/WebFrontend/src/pages/FeedPage.tsx), added [feed.css](../../src/WebFrontend/src/pages/feed.css), and updated [moments.ts](../../src/WebFrontend/src/apis/moments.ts) to use `<PlacesHeader />`, add a navy hero summary banner, searchable place picker (paginated `GET /places` with `pageSize=50`), **Quick tag a place** sidebar, resolved clickable linked place cards, promotional badge/title rendering, character counter, skeletons, empty/error handling, and `getApiErrorMessage` fallback fix.
  - Imported `places.css` so Material Symbols render on direct `/feed` loads and avoided showing the empty-state card when the feed request fails.
  - Added the **Moments** (`/feed`) navigation link to [MyPlacesPage.tsx](../../src/WebFrontend/src/pages/MyPlacesPage.tsx) and [ProfilePage.tsx](../../src/WebFrontend/src/pages/ProfilePage.tsx).
  - Noted that the unapplied `AddMomentPosts` / `AddSharedPostsAndPromotions` migrations likely explained `"An unexpected error occurred."`
- **Changed through human review:** The user reported the missing **Moments** tab on **My places**, prompting the navigation fix across hardcoded headers.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** `npm.cmd run lint` and `npm.cmd run build` in `src/WebFrontend` succeeded with 0 errors (1 pre-existing warning in `PrototypeStateContext.tsx`).
- **Limitations:** No automated UI tests or browser E2E checks were run. No database migrations were executed by the assistant.
- **Evidence:** [FeedPage.tsx](../../src/WebFrontend/src/pages/FeedPage.tsx), [feed.css](../../src/WebFrontend/src/pages/feed.css), [MyPlacesPage.tsx](../../src/WebFrontend/src/pages/MyPlacesPage.tsx), [ProfilePage.tsx](../../src/WebFrontend/src/pages/ProfilePage.tsx).

## 2026-12-23 - Diagnose missing `posts` table and explain promotion posts

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 database migration guidance and F10.2 status review.
- **Task given:**
  1. Share backend logs showing `Npgsql.PostgresException (42P01): relation "posts" does not exist` and RabbitMQ connection refusal.
  2. Ask for the corrected `dotnet ef database update` command when run from `src\WebApi`.
  3. Ask what promotion posts are and whether they have been developed.
- **Sources read:** `20261223131430_AddMomentPosts.cs`, `20261223134945_AddSharedPostsAndPromotions.cs`, `docs/contract/feature-10/business-promotions-approval.md`, `PromotionsController.cs`, `Promotions.cs`, `src/AdminFrontend/src/main.tsx`, and `PostPersistenceModelTests.cs`.
- **What the assistant produced:**
  - Confirmed the `42P01` failure came from unapplied EF Core migrations and that the RabbitMQ refusal did not block moments.
  - Noted non-breaking duplicate `IX_moment_posts_*` / `IX_posts_*` indexes and check constraint names across the two migrations.
  - Provided the `dotnet ef database update` command from both repo root and `src\WebApi`.
  - Summarized F10.2 promotion lifecycle/endpoints and identified remaining gaps: business submission UI, `Map(post)` returning `placeId: null` on create/decide, and HTTP contract tests.
- **Changed through human review:** None explicitly recorded.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** Read-only inspection; no migrations were run automatically (per `AGENTS.md`).
- **Limitations:** Did not query or alter the running database.
- **Evidence:** [20261223134945_AddSharedPostsAndPromotions.cs](../../src/Infrastructure/Persistence/Migrations/20261223134945_AddSharedPostsAndPromotions.cs), [business-promotions-approval.md](../contract/feature-10/business-promotions-approval.md).

## 2026-12-23 - Implement remaining business promotion parts and contract tests

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 F10.2 backend fixes, business submission UI, and HTTP contract tests.
- **Task given:** Implement the remaining parts of promotional posts.
- **Sources read:** `AuthContext.tsx`, `auth-context.ts`, `auth.ts`, `PromotionContracts.cs`, `Promotions.cs`, `PromotionsController.cs`, `MeController.cs`, `MeHttpContractTests.cs`, `docs/Specs/feature-10-2-business-promotions-approval.md`, and `src/AdminFrontend/package.json`.
- **What the assistant produced:**
  - Fixed `Map(post)` in [Promotions.cs](../../src/Infrastructure/Social/Promotions.cs) to preserve `placeId` on `CreateAsync` and `DecideAsync`.
  - Added `ListMineAsync` and `GET /business/promotions?status=&limit=50` plus `Cache-Control: no-store` across promotion endpoints.
  - Replaced `Forbid()` with explicit `403 Forbidden` Problem Details responses in [PromotionsController.cs](../../src/WebApi/Controllers/PromotionsController.cs) after the new tests exposed `500 Internal Server Error` (no default forbid scheme configured).
  - Extracted shared `loadAllPlaces()` helper in [places.ts](../../src/WebFrontend/src/apis/places.ts).
  - Added [promotions.ts](../../src/WebFrontend/src/apis/promotions.ts), [PromotionsPage.tsx](../../src/WebFrontend/src/pages/PromotionsPage.tsx), [promotions.css](../../src/WebFrontend/src/pages/promotions.css), `/promotions` route in [App.tsx](../../src/WebFrontend/src/App.tsx), **Promotions** nav links across headers, and a **For businesses** sidebar card in [FeedPage.tsx](../../src/WebFrontend/src/pages/FeedPage.tsx).
  - Updated [business-promotions-approval.md](../contract/feature-10/business-promotions-approval.md) and added [PromotionsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/PromotionsHttpContractTests.cs).
- **Changed through human review:** None explicitly recorded.
- **Rejected through human review:** None explicitly recorded.
- **Validation:**
  - Backend: `dotnet build` and `dotnet test -c Release` (`PromotionsHttpContractTests` + `PostPersistenceModelTests`) passed **8 / 8** with 0 warnings/errors (Release config used because the user's running Debug `AITravelPlanner.WebApi` locked Debug DLLs).
  - Frontend: `npm.cmd run lint` (0 errors, 1 pre-existing warning in `PrototypeStateContext.tsx`) and `npm.cmd run build` succeeded.
- **Limitations:** Contract tests use in-memory fakes rather than live PostgreSQL. Concurrent submission/decision limits, cursor pagination, and full-solution test run were not verified. User must restart the running `WebApi` to load changes.
- **Evidence:** [PromotionsController.cs](../../src/WebApi/Controllers/PromotionsController.cs), [Promotions.cs](../../src/Infrastructure/Social/Promotions.cs), [PromotionsPage.tsx](../../src/WebFrontend/src/pages/PromotionsPage.tsx), [PromotionsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/PromotionsHttpContractTests.cs).

## 2026-12-23 - Fix admin login flow, `Auth:AdminOrigin`, and redesign AdminFrontend

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 `AdminFrontend` sign-in flow, Origin configuration, and UI redesign.
- **Task given:**
  1. Investigate `Administrator access is required, or your security token has expired.` on `http://localhost:5174/`.
  2. Fix the admin page so it opens on the login screen first.
  3. Fix `The request origin is not allowed.` when signing in from `http://localhost:5174/`.
  4. Make the admin moderation UI more polished and feature-rich (attaching a screenshot of an approved login with a pending submission `Tasting Menu i` linked to `p003`).
- **Sources read:** `src/AdminFrontend/index.html`, `src/AdminFrontend/src/main.tsx`, `src/AdminFrontend/src/style.css`, `src/AdminFrontend/vite.config.ts`, `src/WebApi/appsettings.json`, `src/WebApi/appsettings.Development.json`, `src/WebApi/Properties/launchSettings.json`, `src/WebApi/Program.cs`, `src/WebApi/Controllers/AuthController.cs`, and `PromotionsController.cs`.
- **What the assistant produced:**
  - Removed the initial auto-fetch `useEffect` in [main.tsx](../../src/AdminFrontend/src/main.tsx), surfaced backend Problem Details messages, and added [vite-env.d.ts](../../src/AdminFrontend/src/vite-env.d.ts) for CSS import typing.
  - Added explicit `Auth:AdminOrigin` (`http://localhost:5174`) in [launchSettings.json](../../src/WebApi/Properties/launchSettings.json), [Program.cs](../../src/WebApi/Program.cs) CORS allowlist, [AuthController.cs](../../src/WebApi/Controllers/AuthController.cs), and admin decisions in [PromotionsController.cs](../../src/WebApi/Controllers/PromotionsController.cs), keeping business endpoints restricted to `Auth:FrontendOrigin`. Added Origin assertions to [PromotionsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/PromotionsHttpContractTests.cs).
  - Redesigned [index.html](../../src/AdminFrontend/index.html), [style.css](../../src/AdminFrontend/src/style.css), and [main.tsx](../../src/AdminFrontend/src/main.tsx) with a split-panel login screen, sidebar queues with live counts and policy card, clickable KPI cards, search/sort/segmented tabs, `/api/places` venue enrichment, dual **Review details** / **Feed preview** inspector, moderator checklist, quick rejection reason templates, copyable promotion ID, inline SVG icons, and `J`/`K` keyboard navigation.
- **Changed through human review:** User requested login-first behavior, then reported the exact Origin error, then requested a richer UI after signing in.
- **Rejected through human review:** None explicitly recorded.
- **Validation:**
  - Backend: `dotnet build` and `dotnet test -c Release` (`PromotionsHttpContractTests`, `AuthHttpContractTests`, `PostPersistenceModelTests`) passed **18 / 18** with 0 warnings/errors.
  - AdminFrontend: `npx.cmd oxlint src` passed with 0 warnings/errors; `npm.cmd run build` (`tsc --noEmit && vite build`) succeeded.
- **Limitations:** Default `npm run lint` in `src/AdminFrontend` also scans `dist/`. Production deployments that serve `AdminFrontend` from a separate origin must configure `Auth:AdminOrigin`. No automated browser/E2E tests were run.
- **Evidence:** [AdminFrontend/src/main.tsx](../../src/AdminFrontend/src/main.tsx), [AdminFrontend/src/style.css](../../src/AdminFrontend/src/style.css), [launchSettings.json](../../src/WebApi/Properties/launchSettings.json), [AuthController.cs](../../src/WebApi/Controllers/AuthController.cs), [Program.cs](../../src/WebApi/Program.cs).


## 2026-12-23 - Simplify AdminFrontend sidebar to single Promotional Posts tag

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 `AdminFrontend` navigation simplification.
- **Task given:** Consolidate the 4 sidebar queue tabs into one **Promotional Posts** navigation item (keeping status filtering in the KPI cards and toolbar tabs).
- **What the assistant produced:** Updated [AdminFrontend/src/main.tsx](../../src/AdminFrontend/src/main.tsx) to show a single **Promotional Posts** sidebar entry with the pending/total badge.
- **Validation:** `npx.cmd oxlint src` (0 warnings/errors) and `npm.cmd run build` succeeded.
- **Evidence:** [AdminFrontend/src/main.tsx](../../src/AdminFrontend/src/main.tsx).

## 2026-12-23 - Implement post comments (F10.1) on moments and approved promotions

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 F10.1 post comments, specs, contracts, migration, UI, and tests.
- **Task given:** Update specs and contracts, then implement comments restricted strictly to non-deleted `moment` posts and `approved`, non-withdrawn, non-deleted `promotion` posts.
- **What the assistant produced:**
  - Updated [feature-10-1-moment-posts-and-interactions.md](../Specs/feature-10-1-moment-posts-and-interactions.md), [moments-initial-slice.md](../contract/feature-10/moments-initial-slice.md), and added [post-comments.md](../contract/feature-10/post-comments.md).
  - Added [PostComment.cs](../../src/Domain/Entities/PostComment.cs), [PostCommentConfiguration.cs](../../src/Infrastructure/Persistence/Configurations/PostCommentConfiguration.cs), [CommentContracts.cs](../../src/Application/Me/CommentContracts.cs), [PostComments.cs](../../src/Infrastructure/Social/PostComments.cs), [CommentsController.cs](../../src/WebApi/Controllers/CommentsController.cs), and generated migration [20261223155137_AddPostComments.cs](../../src/Infrastructure/Persistence/Migrations/20261223155137_AddPostComments.cs).
  - Added [PostComments.tsx](../../src/WebFrontend/src/components/PostComments.tsx), updated [moments.ts](../../src/WebFrontend/src/apis/moments.ts), [FeedPage.tsx](../../src/WebFrontend/src/pages/FeedPage.tsx), and [feed.css](../../src/WebFrontend/src/pages/feed.css).
  - Added [CommentsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/CommentsHttpContractTests.cs).
- **Validation:** Backend `-c Release` build and contract tests passed **19 / 19** (`CommentsHttpContractTests`, `PromotionsHttpContractTests`, `PostPersistenceModelTests`). Frontend `npm.cmd run lint` (0 errors, 1 pre-existing warning) and `npm.cmd run build` succeeded.
- **Limitations:** Migration `AddPostComments` was generated and not applied automatically by the assistant.
- **Evidence:** [CommentsController.cs](../../src/WebApi/Controllers/CommentsController.cs), [PostComments.cs](../../src/Infrastructure/Social/PostComments.cs), [PostComments.tsx](../../src/WebFrontend/src/components/PostComments.tsx), [CommentsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/CommentsHttpContractTests.cs).

## 2026-12-23 - Implement companions opt-in, AI match scores, block/report, and mutual-match group invites (F10.3–F10.6)

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** PA5 F10.3, F10.4, F10.5, and approved F10.6.
- **Task given:** Explain F10.3–F10.5 and propose post-match actions; the user approved **Invite to an existing travel group** (reusing F3 Groups) after a mutual match, and asked to update specs/contracts and implement companion discovery, AI match scoring, blocking, reporting, and group invitations.
- **What the assistant produced:**
  - Updated [F10.3](../Specs/feature-10-3-companion-discovery-opt-in.md), [F10.4](../Specs/feature-10-4-ai-companion-match-scores.md), [F10.5](../Specs/feature-10-5-blocking-and-reporting.md); added [F10.6](../Specs/feature-10-6-companion-matches-and-group-invites.md) and contracts [blocking-and-reporting.md](../contract/feature-10/blocking-and-reporting.md), [companions-and-match-scores.md](../contract/feature-10/companions-and-match-scores.md), and [companion-matches-and-group-invites.md](../contract/feature-10/companion-matches-and-group-invites.md).
  - Added entities & EF configurations for `MemberBlock`, `MemberReport`, `ReportResolution`, `CompanionDiscoverySetting`, `CompanionInterest`, and `CompanionGroupInvitation`, and generated migration `AddCompanionsSafetyAndMatches`.
  - Added [SafetyService.cs](../../src/Infrastructure/Social/SafetyService.cs), [OpenAiCompanionMatchScorer.cs](../../src/Infrastructure/Social/OpenAiCompanionMatchScorer.cs), [CompanionService.cs](../../src/Infrastructure/Social/CompanionService.cs), [SafetyController.cs](../../src/WebApi/Controllers/SafetyController.cs), and [CompanionsController.cs](../../src/WebApi/Controllers/CompanionsController.cs).
  - Updated [MomentPosts.cs](../../src/Infrastructure/Social/MomentPosts.cs) and [PostComments.cs](../../src/Infrastructure/Social/PostComments.cs) to enforce mutual-block filtering (approved business promotions remain visible).
  - Added [safety.ts](../../src/WebFrontend/src/apis/safety.ts), [companions.ts](../../src/WebFrontend/src/apis/companions.ts), [CompanionsPage.tsx](../../src/WebFrontend/src/pages/CompanionsPage.tsx), [companions.css](../../src/WebFrontend/src/pages/companions.css), `/companions` route, and navigation links.
  - Added [SafetyAndCompanionsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/SafetyAndCompanionsHttpContractTests.cs).
- **Validation:** `SafetyAndCompanionsHttpContractTests` passed **9 / 9** (`-c Release`, 0 warnings/errors). Frontend `npm.cmd run lint` (0 errors, 1 pre-existing warning) and `npm.cmd run build` succeeded.
- **Limitations:** Migration `AddCompanionsSafetyAndMatches` was generated and not applied automatically. Live AI scoring requires `OPENAI_API_KEY` or `AI:ApiKey` (returns `503` otherwise by design).
- **Evidence:** [CompanionsController.cs](../../src/WebApi/Controllers/CompanionsController.cs), [SafetyController.cs](../../src/WebApi/Controllers/SafetyController.cs), [CompanionsPage.tsx](../../src/WebFrontend/src/pages/CompanionsPage.tsx), [SafetyAndCompanionsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/SafetyAndCompanionsHttpContractTests.cs).

## 2026-12-23 - Fix Development antiforgery cookie (`SameSite=Lax`) and CSRF retry

- **Tool / model:** Antigravity coding agent (Gemini Helium).
- **Part of the work:** Local development sign-up / CSRF stability.
- **Task given:** Fix `"The anti-forgery token is missing or invalid."` on `http://localhost:5173/sign-up`.
- **What the assistant produced:**
  - Added a one-time `403` anti-forgery token refresh & retry interceptor in [apiClient.ts](../../src/WebFrontend/src/apis/apiClient.ts).
  - Inspected `http://localhost:5044/auth/csrf` and found `Set-Cookie` returned `samesite=none` without `Secure`, causing Chrome to reject the cookie on HTTP localhost. Updated [Program.cs](../../src/WebApi/Program.cs) to use `SameSiteMode.Lax` for the antiforgery cookie in `Development` while keeping `AuthCookiePolicy.SameSite` + `CookieSecurePolicy.Always` in production.
- **Validation:** Frontend `npm.cmd run lint` (0 errors) and `npm.cmd run build` succeeded.
- **Evidence:** [apiClient.ts](../../src/WebFrontend/src/apis/apiClient.ts), [Program.cs](../../src/WebApi/Program.cs).

---

## 2026-12-24 - F8 branch and HTTP contract proposal

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA5 criterion 2 (remaining scope) and the AI log (criterion 6).
- **Branch:** `feature/f8-collaborative-schedule-editing`, created from `main` at `be03ef2` (PR #80 that merged F7). Working tree was clean before this entry.
- **Task given:** Create a new branch for Feature 8, then write the contract files for F8 and record the work in the PA5 AI log with a suggested commit name.
- **Sources read:** `docs/Specs/feature-8-collaborative-schedule-editing.md`, `docs/Specs/feature-6-backend-validator.md`, `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/contract/feature-7/` (`README.md`, `get-schedule-draft.md`, `put-schedule-draft.md`, `post-schedule-save.md`), `src/WebApi/Controllers/SchedulesController.cs`, `ScheduleDraftsController.cs`, `src/Application/Schedules/ScheduleSaveContracts.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `ScheduleSave.cs`, `src/Domain/Entities/Schedule.cs`.
- **What the assistant produced:** `docs/contract/feature-8/` (English canonical, matching the F7 layout):
  - `README.md`: operation table, shared conventions, shared error codes, and invariants (saved-group-only access, one monotonic `currentRevision` with separate `savedRevision`, full-copy replacement, durable retry receipts, atomic transaction, F6 sole publication gate, immutable pin evidence, bounded 5-second polling).
  - `get-schedule-working-copy.md`: `GET /schedules/{scheduleId}/working-copy` — side-effect-free read starting from the saved revision; `404` for never-saved/individual schedules, `403` for nonmembers.
  - `put-schedule-working-copy.md`: `PUT /schedules/{scheduleId}/working-copy` — `expectedRevision`, canonical UUID `Idempotency-Key`, complete F6 structural shape, `409 working-copy-conflict` carrying `currentRevision` and the latest authorized snapshot, receipt replay semantics, owner pin-removal acknowledgment, 256 KiB / 7-day / 12-stop / 60-attempts-per-minute limits.
  - `post-schedule-save.md`: F8 coordination on the existing `POST /schedules/{scheduleId}/save` — owner-only publication, exact persisted working revision, unchanged V1–V5 gate, `savedRevision` advancing without resetting the content revision, failure isolation.
- **Changed through human review:** None in this entry. The F8 spec explicitly deferred wire payloads, headers and Problem types for team review, so every proposed field/code is marked as a proposal and existing codes are labeled as such.
- **Rejected:** Changing V1–V5 or F6 Save authority; adding a realtime dependency; inventing automatic merges or silent rescheduling; committing or pushing automatically; adding Vietnamese copies before the English proposal is reviewed.
- **How we checked it:** Each field, status and limit was derived from the F8/F6/F5 specs and the existing F5/F6/F7 controllers, stores and DTOs. Docs only, so no build or test command was run.
- **Limitations:** The working-copy endpoints are not implemented; payloads, headers and codes remain proposals for team review. One explicit review item is recorded in `post-schedule-save.md`: whether Save conflicts should keep F6's `revision-conflict`/`draft-changed` or adopt `working-copy-conflict`. Owner departure/transfer, personal post-Save editing and receipt retention remain open product/database decisions in the F8 spec.
- **Evidence:** `docs/contract/feature-8/` (4 files), branch `feature/f8-collaborative-schedule-editing`.
- **Suggested commit:** `docs(contract): add the F8 collaborative editing HTTP contract proposal`.

---

## 2026-12-24 - F7/F8 entry flow and saved schedule read-only tab

- **Tool / model:** Antigravity / Gemini Helium (Low).
- **Part of the work:** PA5 criterion 2 (remaining scope: F7 manual planning entry & F8 collaborative schedule viewing/editing) and criterion 6 (AI log).
- **Branch:** `feature/f8-collaborative-schedule-editing`.
- **Task given:** Review and improve the F7/F8 UI flow, add a read-only view for the group's saved/accepted schedule so members can distinguish published state from collaborative working edits, and log the changes in `AI_LOG_PA5.md`.
- **What changed:**
  - `src/WebFrontend/src/pages/PlanEntryPage.tsx`: Section `3. Open an existing plan or start a new one` is now always visible regardless of whether `Manual` or `Agent` mode is selected, so saved group plans are never hidden when switching modes. The action button at the bottom switches between `Start a new manual plan →` and `Continue with the agent →`.
  - `src/WebFrontend/src/pages/SharedScheduleEditor.tsx`: Added two tabs — `Saved schedule (Read-only)` (default) and `Working copy (Edit together)`. The read-only tab shows the group schedule without editable controls, warns when `hasUnsavedChanges` is true (clearly distinguishing `savedRevision` from `currentRevision`), and provides an `Edit together` button to switch to the collaborative editor.
- **Rejected:** Creating a separate duplicate backend endpoint or new database migration just for the read-only view.
- **Limitations:** When `hasUnsavedChanges` is true, the read-only tab still displays `copy.days` from `GET /working-copy` with a warning banner noting that working edits exist ahead of `savedRevision`; fetching a dedicated immutable `savedRevision` snapshot payload remains a follow-up if strict separation is needed during concurrent editing. Frontend lint/type-check should be run before committing.
- **Evidence:** `src/WebFrontend/src/pages/PlanEntryPage.tsx`, `src/WebFrontend/src/pages/SharedScheduleEditor.tsx`, `docs/AI_LOG/AI_LOG_PA5.md`.

### Follow-up (2026-12-24) - Split Plan a trip and My plans; remove spurious Review plan topbar tab

- **What changed:**
  - `src/WebFrontend/src/components/PlacesHeader.tsx`: Added `My plans` (`/plans`) to the topbar and removed the dynamic `Review plan` tab whose regex (`/plan/(?!agent$|manual$)([^/]+)`) erroneously matched `/plan/shared/:scheduleId` and showed a `Review plan` tab during manual/shared editing.
  - `src/WebFrontend/src/pages/MyPlansPage.tsx`: New page at `/plans` listing `Saved group plans` (opening `/plan/shared/:scheduleId`) separately from `My private drafts` (opening `/plan/manual/:scheduleId`).
  - `src/WebFrontend/src/pages/PlanEntryPage.tsx`: Simplified `/plan` to focus on creating a new trip (mode + group + start CTA), with a `View My plans` link.
  - `src/WebFrontend/src/App.tsx`: Added protected route `/plans` → `MyPlansPage`. The existing `/plan/:runId/review` route for Agent Confirmation 2 remains intact.

### Follow-up (2026-12-24) - Unify topbar header, scrollbar gutter and hero banners

- **What changed:**
  - `src/WebFrontend/src/components/GroupsHeader.tsx`: Delegated directly to `<PlacesHeader />` instead of maintaining a separate nav bar missing `My plans`.
  - `src/WebFrontend/src/pages/MyPlacesPage.tsx` and `src/WebFrontend/src/pages/ProfilePage.tsx`: Replaced copy-pasted `<header className="profile-header">` blocks (which used `✦` instead of the `explore` icon and omitted `My plans`) with `<PlacesHeader />`.
  - `src/WebFrontend/src/index.css`: Added `scrollbar-gutter: stable;` on `html` to eliminate horizontal topbar shift when navigating between tall and short pages.
  - `src/WebFrontend/src/pages/ProfilePage.tsx`, `MyPlacesPage.tsx`, `GroupsPage.tsx`, `PlanEntryPage.tsx`, `MyPlansPage.tsx`: Added `.catalog-hero` section directly below the header to match the visual hierarchy and description banner of `PlacesPage.tsx`.
- **Evidence:** The six modified frontend files listed above and `docs/AI_LOG/AI_LOG_PA5.md`.
## 2026-12-24 - Specify PA5 run observability and stop-report contracts

- **Tool / model:** Codex agent / GPT-6.1.
- **Part of the work:** PA5 logs, metrics and traces (20-point rubric), F9 stop reports.
- **Task given:** Update the spec and create contracts covering one-ID run logs,
  traces of every tool/model/repair and final backend validator, production
  dashboard panels, model spend versus cap, PA5 SLO, fired-alert evidence, and
  read-only ACCESS.md. The user asked to continue after interrupting the turn.
- **Sources read:** F9 spec, F4 limits/workflow, F6 validator semantics,
  F5 contract, database observability/report proposals, and existing PA5 AI log.
- **What the assistant produced:** Updated the F9 spec; added a shared F9
  contract index, stop-report contract and vendor-neutral observability contract.
  Added PA5.md with the selected active-time SLO and pending evidence register,
  and ACCESS.md with explicit pending read-only provisioning requirements.
  Defined UTC windows, retry/delivery deduplication, unknown usage, quantiles,
  report-to-run access boundaries, linked F6 traces, and falsifiable acceptance.
- **Changed through human review:** User supplied the grading rubric and
  explicitly requested documentation; no telemetry vendor was selected.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** Documentation whitespace and relative-link checks; editor
  diagnostics checked for touched documents. No application tests were needed
  for this documentation-only change and no live walkthrough was performed.
- **Limitations:** Contracts/endpoints/instrumentation remain proposed, not
  implemented by this change. Hosted URLs, viewer provisioning, spend cap,
  actual SLO evaluation and fired-alert evidence are not fabricated and remain
  pending. No packages, application configuration, migrations, deployment,
  notification exercise, commit or push was performed in this task.
- **Evidence:** [F9 spec](../Specs/feature-9-problem-reports-and-observability.md),
  [F9 contracts](../contract/feature-9/README.md),
  [PA5.md](../../PA5.md), [ACCESS.md](../../ACCESS.md).


## 2026-12-24 - Complete Python structured logging, Grafana observability stack, SLO alerts, and Problem Reports (F9 / PA5)

- **Tool / model:** Antigravity coding agent (Gemini Hydrogen).
- **Part of the work:** PA5 F9 observability, SLO/alerting, and stop problem reports.
- **Task given:** Continue and complete the remaining F9 / PA5 work: Python OpenTelemetry structured/OTLP logging, Grafana + Loki + Tempo + Prometheus stack with SLO/alert rules and dashboard, and stop problem reports linked to originating `runId`.
- **Sources read:** `PA5.md`, `ACCESS.md`, `compose.yaml`, `src/PlannerAgent/pyproject.toml`, `src/PlannerAgent/app/observability/{planning.py,tracing.py,metrics.py,logging.py}`, and `src/Infrastructure/DependencyInjection.cs`.
- **What the assistant produced:**
  - Upgraded [logging.py](../../src/PlannerAgent/app/observability/logging.py) with `StructuredJsonFormatter` (`time`, `level`, `service`, `logger`, `message`, `runId`, `traceId`, `spanId`, `safe_event`, `outcome`, `graph`), `RunContextFilter`, and OTLP `LoggerProvider` export.
  - Added [compose.observability.yaml](../../compose.observability.yaml) and `ops/observability/` configs: [otel-collector-config.yaml](../../ops/observability/otel-collector-config.yaml), [prometheus.yml](../../ops/observability/prometheus.yml), [alerts.yml](../../ops/observability/alerts.yml) (`planning-usable-within-60s-v1` + `PlanningSloBreach`), [tempo.yaml](../../ops/observability/tempo.yaml), [loki-config.yaml](../../ops/observability/loki-config.yaml), [datasources.yml](../../ops/observability/grafana/provisioning/datasources/datasources.yml), and [planning-observability.json](../../ops/observability/grafana/provisioning/dashboards/planning-observability.json).
  - Implemented F9 Problem Reports: [ProblemReport.cs](../../src/Domain/Entities/ProblemReport.cs), [ProblemReportConfiguration.cs](../../src/Infrastructure/Persistence/Configurations/ProblemReportConfiguration.cs), `AppDbContext.ProblemReports`, [ProblemReportContracts.cs](../../src/Application/Me/ProblemReportContracts.cs), [ProblemReportService.cs](../../src/Infrastructure/Observability/ProblemReportService.cs), [ProblemReportsController.cs](../../src/WebApi/Controllers/ProblemReportsController.cs), migration `AddProblemReports`, and [ProblemReportsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/ProblemReportsHttpContractTests.cs).
- **Changed through human review:** None explicitly recorded.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** `dotnet build` and `dotnet test -c Release` (`ProblemReportsHttpContractTests`, `PlanningTelemetrySafetyTests`, `PlanningInstrumentationTests`) passed **15 / 15** with 0 warnings/errors.
- **Limitations:** Migration `AddProblemReports` was generated and not applied automatically. Live `docker compose -f compose.observability.yaml up -d`, OTLP end-to-end walkthrough, and `PA5.md` / `ACCESS.md` live evidence remain pending live execution.
- **Evidence:** [logging.py](../../src/PlannerAgent/app/observability/logging.py), [compose.observability.yaml](../../compose.observability.yaml), [alerts.yml](../../ops/observability/alerts.yml), [ProblemReportsController.cs](../../src/WebApi/Controllers/ProblemReportsController.cs), [ProblemReportsHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/ProblemReportsHttpContractTests.cs).


## 2026-12-24 - Implement .NET/Python OpenTelemetry foundation, OTLP correlation, and F9 docs (Codex)

- **Tool / model:** Codex agent.
- **Part of the work:** PA5 F9 OpenTelemetry instrumentation, `runId` correlation, SLO definition, and telemetry safety tests.
- **Task given:** Implement OpenTelemetry logs/traces/metrics export via OTLP for .NET and Python, `runId` correlation across services and RabbitMQ, `PA5.md` SLO and `ACCESS.md` placeholders, and telemetry safety tests without fabricating Cloud credentials or live alert evidence.
- **What the assistant produced:**
  - Added .NET observability helpers ([PlanningTelemetry.cs](../../src/Infrastructure/Observability/PlanningTelemetry.cs), [PlanningObservability.cs](../../src/WebApi/Observability/PlanningObservability.cs)) with safe metadata-only log categories, `runId` correlation on runs and RabbitMQ dispatch, and trace-context propagation.
  - Separated Core tool/validator metrics from Python model/repair/run metrics to prevent double-counting, with a 60-second histogram bucket and denominator including failed/timeout/limited runs.
  - Added initial Python planning telemetry helper ([planning.py](../../src/PlannerAgent/app/observability/planning.py)).
  - Added [PA5.md](../../PA5.md), [ACCESS.md](../../ACCESS.md), [observability.md](../contract/feature-9/observability.md), and updated [feature-9-problem-reports-and-observability.md](../Specs/feature-9-problem-reports-and-observability.md).
  - Added 13 .NET telemetry tests ([PlanningTelemetrySafetyTests.cs](../../tests/AITravelPlanner.ContractTests/PlanningTelemetrySafetyTests.cs), [PlanningInstrumentationTests.cs](../../tests/AITravelPlanner.ContractTests/PlanningInstrumentationTests.cs)) verifying verdict schema, violation counts, and absence of user/run IDs in metric labels.
- **Changed through human review:** User chose local/self-hosted stack first over Grafana Cloud.
- **Rejected through human review:** None explicitly recorded.
- **Validation:** Type check passed; 427 contract tests and 4 architecture tests passed (2 opt-in integration tests skipped); 13 new telemetry tests passed. Session ended on Codex usage limit before `check-format.sh` / `check-lint.sh` and live container/Python runs completed.
- **Limitations:** No Grafana Cloud credentials/URLs or live alert history were provisioned; local stack provisioning and Python structured logging were completed in the follow-up session.
- **Evidence:** [PlanningTelemetry.cs](../../src/Infrastructure/Observability/PlanningTelemetry.cs), [PlanningObservability.cs](../../src/WebApi/Observability/PlanningObservability.cs), [planning.py](../../src/PlannerAgent/app/observability/planning.py), [PA5.md](../../PA5.md), [ACCESS.md](../../ACCESS.md), [PlanningTelemetrySafetyTests.cs](../../tests/AITravelPlanner.ContractTests/PlanningTelemetrySafetyTests.cs).


## 2026-12-24 - Configure local OTLP dev defaults, CSRF prefetch, and HTTPS worker troubleshooting

- **Tool / model:** Antigravity coding agent (Gemini Hydrogen).
- **Part of the work:** Local observability & planning-agent end-to-end startup.
- **Task given:**
  1. Add `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317` to local dev configs (`launchSettings.json` and `PlannerAgent/.env.example`) without modifying production `appsettings.json`.
  2. Fix `LoggingHandler` import in `PlannerAgent/app/observability/logging.py` for the installed `opentelemetry-sdk` version.
  3. Prefetch `/auth/csrf` immediately on entering `/sign-in` and `/sign-up`.
  4. Diagnose `CORE_CA_FILE` missing error, CMD env var syntax, and `401 service-unauthenticated` on `/internal/agent/runs/{runId}/claims`.
- **What the assistant produced:**
  - Updated [launchSettings.json](../../src/WebApi/Properties/launchSettings.json) and [PlannerAgent/.env.example](../../src/PlannerAgent/.env.example) with `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317`.
  - Updated [logging.py](../../src/PlannerAgent/app/observability/logging.py) with a safe `LoggingHandler` import fallback and verified `app.main` imports cleanly.
  - Added `prefetchCsrfToken()` in [apiClient.ts](../../src/WebFrontend/src/apis/apiClient.ts) and called it on mount in [AuthForm.tsx](../../src/WebFrontend/src/components/AuthForm.tsx).
  - Identified that `Graph1InternalController.AuthenticateWorker()` requires `Request.IsHttps`, and provided the matching `https` launch profile + `API_PROXY_TARGET=https://localhost:7204` + `GRAPH1_CORE_URL=https://localhost:7204` startup commands.
- **Validation:** `WebFrontend` `npm.cmd run lint` (0 errors) and `npm.cmd run build` succeeded; `PlannerAgent` `import app.main` succeeded.
- **Evidence:** [launchSettings.json](../../src/WebApi/Properties/launchSettings.json), [PlannerAgent/.env.example](../../src/PlannerAgent/.env.example), [logging.py](../../src/PlannerAgent/app/observability/logging.py), [apiClient.ts](../../src/WebFrontend/src/apis/apiClient.ts), [AuthForm.tsx](../../src/WebFrontend/src/components/AuthForm.tsx).

## 2026-12-24 - Wire planning W3C context and execution spans across services (Codex)

- **Tool / model:** Codex agent.
- **Part of the work:** PA5 distributed tracing from Core request/outbox through PlannerAgent, MCP, and Core completion processing.
- **Task given:** Implement one connected distributed trace across Core API, durable Outbox, RabbitMQ, PlannerAgent graph execution, actual model/tool/repair/validation operations, MCP HTTP calls, and completion-event processing. Preserve existing telemetry configuration and unrelated worktree changes; add boundary tests; do not claim PA5 acceptance without a real Tempo inspection.
- **What the assistant produced:**
  - Updated [observability.md](../contract/feature-9/observability.md) with the selected parent-child propagation model across the durable outbox and RabbitMQ boundaries.
  - Added nullable `TraceParent` and `TraceState` to Outbox messages. Graph 1 stores the incoming ASP.NET W3C context, and the dispatcher restores it as the parent of `outbox.dispatch` before publishing. Added migration `AddOutboxTraceContext`; it was generated but not applied to any database.
  - Added a Core RabbitMQ consumer span that extracts valid `traceparent`/`tracestate` before dispatching inbound completion events. Existing `backend.final_validator` instrumentation remains on the actual F6 Save validation path.
  - Added PlannerAgent RabbitMQ extraction and `planning.consume`; wrapped Graph 1/Graph 2 execution in `planning.run`; connected model, MCP tool, actual repair, and agent schema-validation spans to execution. Added W3C injection to MCP HTTPX requests and RabbitMQ completion publishes.
  - Added bounded graceful span flush before Python tracer-provider shutdown.
  - Added [test_distributed_tracing.py](../../src/PlannerAgent/tests/test_distributed_tracing.py) for consumer parent extraction and W3C injection on RabbitMQ/MCP, plus [test_planning_tracing.py](../../src/PlannerAgent/tests/test_planning_tracing.py) for actual planning/model/tool/repair spans.
- **Validation:** PlannerAgent tests: **139 passed, 1 skipped** (broker integration disabled). Ruff lint and format checks passed. Core WebApi and contract test projects built with **0 warnings / 0 errors**. Targeted Core contract tests for planning instrumentation, OTLP configuration, and schedule validation passed **27 / 27**; the Graph 1 outbox trace-context persistence test passed **1 / 1**. The full contract suite did not complete in this environment and was stopped after it remained running without producing a summary.
- **Limitations:** No new real planning run was executed and no generated trace was searched in Tempo. The example run ID supplied earlier, `69b929db-5da7-42a3-a449-0df2d333a956`, was not used for a new live run. The database migration must be applied by the deployment owner before outbox trace fields can be persisted. F6 Save can occur in a later HTTP trace; this work does not persist a trace link from the completed agent run into that later validator trace. Therefore the full one-trace/linked-trace PA5 acceptance remains **pending**. Example Tempo query after a real run: `{ span.runId = "69b929db-5da7-42a3-a449-0df2d333a956" }`.
- **Evidence:** [OutboxMessage.cs](../../src/Infrastructure/Outbox/OutboxMessage.cs), [OutboxProcessingBackgroundService.cs](../../src/Infrastructure/BackgroundJobs/OutboxProcessingBackgroundService.cs), [RabbitMqIntegrationEventConsumer.cs](../../src/Infrastructure/EventBus/RabbitMqIntegrationEventConsumer.cs), [consumer.py](../../src/PlannerAgent/app/messaging/consumer.py), [planning.py](../../src/PlannerAgent/app/observability/planning.py), [test_distributed_tracing.py](../../src/PlannerAgent/tests/test_distributed_tracing.py), [test_planning_tracing.py](../../src/PlannerAgent/tests/test_planning_tracing.py).

## 2026-12-24 - Audit and complete PA5 dashboard instrumentation (Codex)

- **Part of the work:** PA5 metric instrumentation, Grafana dashboard, SLO and alert rule.
- **Task given:** Audit existing Core and PlannerAgent instrumentation against the PA5 dashboard rubric; implement missing metrics/tests/dashboard/rules and verify emitted metrics with real planning runs before claiming completion.
- **What the assistant produced:**
  - Updated [planning.py](../../src/PlannerAgent/app/observability/planning.py) with terminal run outcomes, usable-plan counts, terminal active-duration and repair-round histograms, model request outcome counters, and actual token/cost recording only when provider usage/cost is supplied. Added optional configured USD spend-cap gauge in [metrics.py](../../src/PlannerAgent/app/observability/metrics.py) and [config.py](../../src/PlannerAgent/app/config.py).
  - Added Core terminal counters and Graph 1 failure/limit duration observations in [PlanningTelemetry.cs](../../src/Infrastructure/Observability/PlanningTelemetry.cs) and [Graph1FailureRecorder.cs](../../src/Infrastructure/Graph1/Graph1FailureRecorder.cs). Accumulated Graph 1 candidate worker active time into the existing handoff duration used by Graph 2.
  - Updated the [planning dashboard](../../ops/observability/grafana/provisioning/dashboards/planning-observability.json) for the 10 requested rubric metrics, outcome-separated production p50/p90 duration, no-data behavior, environment variable, units and descriptions. Updated [alerts.yml](../../ops/observability/alerts.yml) to match `planning-usable-within-60s-v1`; configured 30-day local Prometheus retention in [compose.observability.yaml](../../compose.observability.yaml).
  - Added/updated Python and C# tests for emitted model metrics, spend cap, terminal labels, and exact 60-second histogram boundary.
- **Validation:** PlannerAgent `pytest`: **142 passed, 1 skipped**; Ruff lint and format checks passed. Targeted C# instrumentation/OTLP/schedule tests passed **29 / 29** using a temporary build output because the running WebApi process held the normal Infrastructure output DLL open. Prometheus `promtool check rules` passed with **4 rules**. Dashboard JSON parsed successfully.
- **Limitations:** No real planning run was executed in this audit, so metric emission through the deployed scrape path, Grafana rendering, actual configured model spend cap/cost coverage, and SLO alert state/history are **not verified**. No production deployment or real run is claimed. The local alert rule/history panel is configured, but deployed history still requires runtime verification.
- **Evidence:** [PA5.md](../../PA5.md), [planning.py](../../src/PlannerAgent/app/observability/planning.py), [PlanningTelemetry.cs](../../src/Infrastructure/Observability/PlanningTelemetry.cs), [alerts.yml](../../ops/observability/alerts.yml), [planning-observability.json](../../ops/observability/grafana/provisioning/dashboards/planning-observability.json), [PlanningInstrumentationTests.cs](../../tests/AITravelPlanner.ContractTests/PlanningInstrumentationTests.cs), [test_planning_tracing.py](../../src/PlannerAgent/tests/test_planning_tracing.py).

## 2026-12-24 - Apply approved outbox trace-context migration (Codex)

- **Task given:** Apply the pending `AddOutboxTraceContext` database migration to fix the planning request failure.
- **What the assistant did:** Applied migration `20261224101539_AddOutboxTraceContext`, which adds nullable `TraceParent` and `TraceState` columns to `OutboxMessages`. No existing planning runs were deleted or modified by the migration.
- **Validation:** `dotnet ef migrations list --no-build --context AppDbContext` reports the migration as applied. The running API health endpoint returned HTTP 200 (`Healthy`).
- **Limitation:** Did not submit another real planning request; user data and model usage were left untouched. Request recovery remains to be confirmed by retrying from the existing planning page.

## 2026-12-24 - Align PA5 dashboard with supplied PlannerAgent logs (Codex)

- **Task given:** Update `planning-observability.json` to match the supplied Graph 2 run and PlannerAgent log fields.
- **What the assistant produced:** Corrected Prometheus queries to match the emitted planning counters/histograms and provisioning datasource name; added two Loki log panels, one filtered by the supplied `runId` and `traceId`, and one for `command-not-claimable`, Graph 2 invocation exceptions, retries and dead-letter messages. Kept log correlation identifiers in Loki queries rather than Prometheus labels.
- **Validation:** Parsed dashboard JSON and confirmed 14 panels, including both Loki panels pointing at the provisioned `Loki` datasource. `git diff --check` passed.
- **Limitation:** Grafana/Loki is not running in the local compose session, so the LogQL queries were not exercised against a live datasource.
- **Evidence:** [planning-observability.json](../../ops/observability/grafana/provisioning/dashboards/planning-observability.json), supplied log attachment `907ce18f-6948-4553-b767-1a03466ae595`.

## 2026-12-24 - Correct PA5 dashboard datasource references for Grafana Cloud (Codex)

- **Task given:** Make the planning dashboard JSON fit the user's Grafana Cloud datasources after the imported dashboard showed No data.
- **What the assistant produced:** Restored the existing Cloud Prometheus datasource name `grafanacloud-prom` on all 12 metric panels and set both Loki panels to the known Cloud logs datasource `grafanacloud-glowingmantis777-logs`. Replaced the corrupted SLO panel title with an ASCII-safe title.
- **Validation:** JSON parsed successfully; verified 12 Prometheus queries target `grafanacloud-prom` and both Loki queries target `grafanacloud-glowingmantis777-logs`; `git diff --check` passed.
- **Limitation:** The Cloud dashboard was not updated through Grafana's API, and live query results were not checked. Re-import/reload this corrected JSON in Grafana Cloud to apply it.
