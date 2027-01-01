
---

## 2026-12-31 - Group saved-plan pinning and owner-only private draft archival

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA6 B2 (F5/F6/F8 draft & save management); closes the confusion around which of a group's multiple saved plans is active.
- **Branch:** `fix/pa6-completion`.
- **Task given:** Explain the draft/save lifecycle, add group-level saved-plan selection/pinning so any current member can choose the plan everyone opens and edits, and allow users to discard unneeded private drafts without deleting saved-plan evidence. Decisions confirmed by the user: any current member may pin; create (not apply) a migration; archive private drafts only.
- **Sources read:** `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`, `docs/Specs/feature-8-collaborative-schedule-editing.md`, `src/Domain/Entities/Schedule.cs`, `src/Domain/Entities/PlanningSession.cs`, `src/Domain/Entities/TravelGroup.cs`, `src/Infrastructure/Schedules/ScheduleDraftStore.cs`, `src/WebApi/Controllers/ScheduleDraftsController.cs`, `src/WebApi/Controllers/GroupApiControllerBase.cs`, `src/Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs`, `src/WebFrontend/src/pages/GroupDetailPage.tsx`, `src/WebFrontend/src/pages/MyPlansPage.tsx`, `src/WebFrontend/src/pages/SharedScheduleEditor.tsx`.
- **What the assistant produced:**
  - Domain + EF migration `20261231042452_AddGroupPinnedPlanAndDraftArchive` (generated with `--configuration Release`, **not applied**): nullable `PinnedScheduleId`, `PinnedByAccountId`, `PinnedAt` on `groups`; nullable `ArchivedAt` on `schedules`.
  - `IGroupPlanStore` + `GroupPlanStore`: membership-checked `ListSavedPlansAsync` (only `SavedRevision != null`, never leaks private drafts), `PinPlanAsync` with `expectedGroupRevision` optimistic concurrency / idempotent repeat / unpin with `null` / 404 for private drafts or other groups' plans, and owner-only `ArchivePrivateDraftAsync` (soft archive, 409 `schedule-already-saved` once published).
  - `GroupPlansController` (`GET /groups/{id}/saved-plans`, `GET /groups/{id}/pinned-plan`, `PUT /groups/{id}/pinned-plan`) and `DELETE /schedules/{id}/draft` in `ScheduleDraftsController`, reusing CSRF, Origin, session and strict DTO checks. `ScheduleDraftStore` excludes archived drafts from read/update/context/list.
  - Frontend: `groups.ts` / `itinerary.ts` API clients; `GroupDetailPage` "Saved plans" section with *Pin this plan* / *Unpin* / *Open & edit*; `MyPlansPage` "★ Pinned for group" badge and "Discard draft" button on private drafts. `SharedScheduleEditor` left unchanged (F8 working-copy + owner publish already implemented).
  - `GroupPlanManagementHttpContractTests`: 7 contract tests covering session, nonmember, private-draft hiding, CSRF/unknown properties, private/foreign pin rejection, pin idempotency/unpin/stale revision, and owner-only idempotent archival.
- **Rejected through design review:** Deleting saved schedules (not in F5/F6/F8, breaks `OnDelete(Restrict)` FK rows and immutable `ScheduleRevision` evidence including `SavedEvidence`, `PinRemovalAcknowledged` and first-save timing); deterministic fallback for companion scoring (separate item).
- **Validation:** `bash scripts/check-format.sh` passed; `bash scripts/check-lint.sh` passed (one pre-existing React fast-refresh warning in `PrototypeStateContext.tsx`); `bash scripts/check-types.sh` passed (0 warnings/errors); `bash scripts/check-tests.sh`: **467 passed, 0 failed, 2 skipped** (was 460 + 7 new tests).
- **Limitations:** Migration `AddGroupPinnedPlanAndDraftArchive` was generated but not applied to any database; the deployment owner must apply it before the new endpoints work against PostgreSQL. No live UI click-through against a deployed stack was performed.
- **Evidence:** [IGroupPlanStore.cs](../../src/Application/Abstractions/Storage/IGroupPlanStore.cs), [GroupPlanStore.cs](../../src/Infrastructure/Schedules/GroupPlanStore.cs), [GroupPlansController.cs](../../src/WebApi/Controllers/GroupPlansController.cs), [ScheduleDraftsController.cs](../../src/WebApi/Controllers/ScheduleDraftsController.cs), [20261231042452_AddGroupPinnedPlanAndDraftArchive.cs](../../src/Infrastructure/Persistence/Migrations/20261231042452_AddGroupPinnedPlanAndDraftArchive.cs), [GroupDetailPage.tsx](../../src/WebFrontend/src/pages/GroupDetailPage.tsx), [MyPlansPage.tsx](../../src/WebFrontend/src/pages/MyPlansPage.tsx), [GroupPlanManagementHttpContractTests.cs](../../tests/AITravelPlanner.ContractTests/GroupPlanManagementHttpContractTests.cs).


---

## 2027-01-01 - Schedule publication safeguards and integration test fixes

- **Tool / model:** CentriX AI / GPT 6.3 Astra (agent mode).
- **Part of the work:** PA6 release preparation, F4 Graph 1, F6/F7 Save, private draft archival and F8 working-copy tests.
- **Branch:** `refactor/pa6-release-readiness`, based on `f106e8a`.
- **Task given:** Audit the baseline, implement fixes on a separate branch, document findings and prepare ownership evidence for human review.
- **Sources read:** Schedule stores, F7 Save HTTP contract, PostgreSQL fixture, F4/F7/F8 contract tests, Graph 1 Python runtime and synthetic worker, Git history and PA6 rubric.
- **What the assistant produced:**
  - Reproduced a missing first-save timestamp and an archived draft returning 201 on Save. Enabled EF tracking for the planning session, rejected archived schedules with 404 after locking the row, updated the Save contract and added regression assertions against persisted state.
  - Changed archival to a conditional database update so a concurrent publication cannot be overwritten by an unconditional archive. Preserved repeated discard and already-saved responses.
  - Drained redirected worker output during execution. Removed a stale HTTP mock that rejected `verify` and passed the test certificate via `CORE_CA_FILE` to the existing TLS implementation.
  - Injected `TimeProvider` for the F8 rate-limit window and used a controlled clock to assert 429 within the window and 409 for a stale revision in the next window.
  - Drafted [OWNERS.md](../../OWNERS.md) from Git evidence and the user-confirmed author aliases. Prepared local study notes and the [bug report](../PA6/BUG_REPORT.vi.md).
- **Decisions:** Kept TLS verification enabled, retained strict HTTP assertions, and ran the two opt-in integration tests rather than treating skips as successful coverage.
- **Validation:** Baseline: 4 architecture and 467 contract tests passed, 2 skipped. Running those two separately exposed one failure. After fixes, `bash scripts/check-format.sh`, `bash scripts/check-lint.sh` (one warning), `bash scripts/check-types.sh` and `bash scripts/check-tests.sh` passed. With isolated PostgreSQL, RabbitMQ and a synthetic model: 4 architecture + 470 contract tests passed, 0 failed, 0 skipped. Separately, 16 Python Graph 1 runtime tests passed.
- **Limitations / human review:** No simultaneous Save/Discard stress test, live LLM run, full browser walkthrough, historical data repair or deployment. The original F8 failure was consistent with a minute boundary but not proven to have crossed one. Ownership attribution and beyond-brief claims remain subject to team review. No submission is implied.
- **Evidence:** [ScheduleSave](../../src/Infrastructure/Schedules/ScheduleSave.cs), [GroupPlanStore](../../src/Infrastructure/Schedules/GroupPlanStore.cs), [F7 regression tests](../../tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs), [Graph 1 integration tests](../../tests/AITravelPlanner.ContractTests/Feature4Graph1FullIntegrationTests.cs), [F8 contract tests](../../tests/AITravelPlanner.ContractTests/Feature8CollaborativeWorkingCopyHttpContractTests.cs).


---

## 2027-01-01 - PA6 Phase 01: architecture and shared components

- **Tool / model:** CentriX AI / GPT 6.3 Astra (agent mode).
- **Branch / source snapshot:** `refactor/pa6-release-readiness` at `3ef414e`.
- **Task given:** Perform the documentation-only architecture review, trace a request and a background job, and propose changes for review before refactoring.
- **Sources read:** Project files and reference tests, ASP.NET startup and DI, group session and mutation checks, manual Save UI and backend, EF context, Graph 1 creation, Quartz outbox processing and Python consumer/runtime.
- **What the assistant produced:** [Architecture review](../PA6/ARCHITECTURE.vi.md) with separate compile-time and runtime diagrams, source evidence, four architectural findings and a rename/retention table. Updated local study notes and checklist.
- **Decision:** Keep runtime behavior and contracts intact. Review the shared group lock name first; defer changes to event identities and Quartz job keys. No implementation or test code changed.
- **Validation / limitations:** Static review of selected paths, not a repository-wide naming audit. No build, test execution, browser demo, migration or deployment. Findings are design observations, not reproduced runtime defects.

## 2027-01-01 - Phase 01 implementation (working tree based on 3ef414e)

- **Tool / model:** CentriX AI / GPT 6.3 Astra, agent mode. User authorized grouped refactoring with human review afterwards; review pending.
- **Changes:** Shared PostgreSQL lock and conflict classification, schedule size rules, group budget readiness and place hours validation. No schema or event changes. Reconstructed the linked issue summary from previous evidence.
- **Evidence:** Seven Save boundary cases passed before extraction. First full run: 482 passed, one failure in AddMemberAsync (owner had several planning sessions). Corrected fixture scope and separated non-owner 403 from changed membership 409. Save class: 15 passed. Final format/lint/types/tests gates passed (one existing frontend warning); 4 architecture and 481 contract/integration passed, zero failed/skipped, temporary loopback RabbitMQ and synthetic model.
- **Limits:** No browser or live LLM run, deployment, production migration or full Python suite. Deferred F2 pagination and framework coupling. No human approval of the diff claimed.
