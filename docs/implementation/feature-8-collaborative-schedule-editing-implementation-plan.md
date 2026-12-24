# F8 — Collaborative schedule editing implementation plan

Status: **proposal for review; not implemented**. Do not run migrations, deploy,
commit code or push without approval.

Canonical sources:

| Kind | File |
| --- | --- |
| F8 spec | `docs/Specs/feature-8-collaborative-schedule-editing.md` |
| F8 contracts | `docs/contract/feature-8/README.md` and the three endpoint files |
| Base Save contract | `docs/contract/feature-7/post-schedule-save.md` |
| Architecture | `docs/ARCHITECTURE.md` |
| Repository rules | `AGENTS.md` |

## 1. Scope

Do:

- Add shared working-copy read/update for **saved group schedules** only:
  `GET /schedules/{scheduleId}/working-copy` and
  `PUT /schedules/{scheduleId}/working-copy`.
- Enforce current group membership, strict complete F6 structural shape,
  optimistic concurrency on `expectedRevision`, durable per-member
  `Idempotency-Key` receipts, and bounded rate limiting.
- Coordinate F6 `POST /schedules/{scheduleId}/save` so only the owner publishes
  the exact persisted latest working revision; V1–V5 and trusted data Capture
  stay unchanged.
- Add HTTP contract tests against PostgreSQL for access, conflict, retry,
  limits, pin acknowledgment and Save coordination.

Do not:

- Change V1–V5, `ScheduleValidator`, or the existing F5/F6/F7 behavior.
- Change group membership, invitations, spending caps, or F1–F7 contracts.
- Add a realtime framework, cache, queue, or different database.
- Auto-merge edits, silently reorder/reprice, or publish an unsaved body.
- Run migrations or deploy without separate approval; edit existing tests to
  make new checks pass.

## 2. Current repository state

| Area | Observation | Consequence |
| --- | --- | --- |
| `Schedule` / `ScheduleRevision` (`src/Domain/Entities/Schedule.cs`) | `CurrentRevision` (monotonic content revision), `SavedRevision` pointer; append-only `ScheduleRevision` rows with `Days`, `RemovedPinnedPlaceIds`, `ContentHash`, `EditedByAccountId`, `SavedAt`, `SavedEvidence`. | Already fits one monotonic revision + separate saved pointer. No revision reset; F8 appends a new revision and advances `CurrentRevision` only. |
| `ScheduleMutation` (`ScheduleConfiguration.cs`) | Key `(schedule_id, actor_account_id, mutation_id)` with `expected_revision`, `request_fingerprint`, `result_revision`. Currently used by `ScheduleSave` for Save idempotency. | F8 receipts need an operation discriminator (`save` vs `working-copy`) or a separate `ScheduleWorkingCopyMutation` table to prevent cross-operation key collisions. Decide before coding; this requires an approved migration. |
| `ScheduleDraftStore.UpdateAsync` | Owner-only private draft update; no `FOR UPDATE` on `schedules`, returns 409 `revision-conflict` / `draft-already-saved`. | Do **not** reuse for F8: different authorization (all current members), `savedRevision != null` precondition, receipt semantics and conflict payload. F8 needs its own store with row locking. |
| `ScheduleSave.SaveOnceAsync` | `SELECT ... FROM schedules ... FOR UPDATE`, `Graph1GroupLock.AcquireAsync`, receipt replay, owner check (`403 not-schedule-owner`), `draft-changed`, V1–V5, atomic `SavedRevision` update. Returns `201` even after a second changed revision. | Reuse the locking/transaction discipline and owner check; add F8 coordination: exact persisted latest working revision check, `200` for a later changed F8 revision, preserve working content/receipts on failure. |
| Pin acknowledgment | `ScheduleRevision.RemovedPinnedPlaceIds` stores removals; F5/F6 require recorded owner acknowledgment and immutable original pin evidence, but no dedicated acknowledgment column exists. | Store acknowledgment separately (e.g. on `ScheduleRevision` or `PlanningSession`) via approved migration; never rewrite the original pin evidence. |
| Rate limiting | No 60-attempts-per-member/schedule/minute counter exists. | Add a durable counter (DB table keyed by schedule + member + minute window, pruned or window-scoped) via approved migration; do not rely on in-memory state across replicas. |
| Controllers | `GroupApiControllerBase` provides `GetCallerAsync`, `ValidateMutationSecurityAsync`, `Failure`, `SetNoStore`; controllers use strict `JsonSerializerOptions` with `UnmappedMemberHandling.Disallow` and `[RequestSizeLimit(262144)]`. | New `ScheduleWorkingCopiesController` follows the same pattern; business logic stays in application/infrastructure. |
| Frontend | `ManualPlanningPage.tsx` / `ReviewPlanPage.tsx` edit private drafts and call Save; no shared working-copy view or polling. | Add a collaboration-capable view with 5-second polling, dirty-edit preservation, conflict warning and explicit reapply. |
| Tests | `Graph1PostgresFixture` runs PostgreSQL via Testcontainers with `p001`–`p008` catalog, sessions, groups, memberships; `Feature7ManualPlanningHttpContractTests.cs` is the HTTP test template. | Write red HTTP contract tests first using the same fixture and seed helpers; run against real PostgreSQL. |

## 3. Decisions (settled for implementation)

1. **Conflict code on Save.** Keep F6's existing `revision-conflict` /
   `draft-changed` for `POST /save` and use `working-copy-conflict` for
   `PUT /working-copy`. Both carry `currentRevision`; PUT also carries the
   latest authorized working snapshot. The contract's review item is answered
   by keeping the two operations distinct.
2. **Receipt key.** Reuse `ScheduleMutation` without a schema change by
   prefixing the canonical fingerprint with the operation scope
   (`working-copy` vs `save`). A cross-operation reuse of the same
   `mutationId` therefore returns `409 idempotency-key-reused` rather than
   replaying another operation's result. Fingerprint preserves array order.
3. **Pin acknowledgment storage.** Add `pin_removal_acknowledged` to
   `schedule_revisions` (EF migration `AddF8WorkingCopySupport`). New pin
   removals require the owner and `pinRemovalAcknowledged: true`; original pin
   evidence in `SavedEvidence` / `PlanningSession` stays immutable.
4. **Rate-limit storage.** Add `schedule_update_attempts` keyed by
   `(schedule_id, actor_account_id, window_start)` with an atomic counter for
   60 attempts per member and schedule per UTC minute; no in-memory state.
   Receipts are kept (no deletion job is authorized in this iteration).
5. **Migration.** `AddF8WorkingCopySupport` is generated as a file only; do
   not apply it to a shared/live database without approval. Contract tests
   apply migrations to their disposable Testcontainers PostgreSQL instance.
6. **Owner removal.** Remaining members keep read/edit access, but publication
   stays denied; ownership transfer/recovery stays out of scope.
7. **UI entry (confirmed).** Reuse `/plan` ("Plan a trip", `PlanEntryPage.tsx`)
   as the single entry point; no new top-level nav item. Step 1 chooses
   Manual/Agent, step 2 chooses the active group, step 3 lists that group's
   saved plans plus the caller's private drafts via `GET /planner`. Saved and
   published plans appear as `Saved to group` for every current member after
   group selection; private drafts stay owner-only. `GET /planner` must read
   `savedRevision` content for saved items so unsaved working edits are never
   shown as published. Saved items open `/plan/shared/:scheduleId` (new shared
   editor); private drafts keep `/plan/manual/:scheduleId`. Do not add a second
   plan list to `GroupDetailPage.tsx`.

## 4. Implementation steps, in order

### Step 1 — Contract tests first (red)

Add `tests/AITravelPlanner.ContractTests/Feature8CollaborativeWorkingCopyHttpContractTests.cs`
using `Graph1PostgresFixture` and `WebApplicationFactory`:

- `401` without session; `403 group-membership-required` for a nonmember;
  `404 schedule-not-found` for missing, never-saved private draft, and
  individual schedules (including to the owner).
- `GET` starts from saved content/revision, creates no revision and no
  duplicate schedule (AC3).
- `PUT` requires CSRF + canonical UUID `Idempotency-Key`; 256 KiB body limit
  (`413`); 7-day/12-stop/empty-item/time/quantity limits (`422
  schedule-too-large`); malformed body (`400 invalid-working-copy-request`).
- Two distinct edits at one `expectedRevision` → one `200` (`n+1`), one `409
  working-copy-conflict` with `currentRevision` and latest snapshot; stored
  content equals the accepted request (AC4).
- Exact `mutationId` retry after later revisions → original result with
  `retryReplay: true`, no extra revision (AC7, AC12); same ID with changed
  content or acknowledgment → `409 idempotency-key-reused`.
- Nonowner `POST /save` → `403 not-schedule-owner`; nonowner unacknowledged
  pin removal → `403 pin-removal-not-acknowledged`; no state change (AC15).
- Owner publishes the exact persisted latest working revision; save at 4,
  edit to 5, save at 5, next edit becomes 6 (AC9, AC11).
- Business-invalid working revision fails Save with `422 invalid-schedule`
  while the prior saved version remains visible and working copy retained;
  a working edit committed during Save makes the older Save conflict (AC16).
- 61st update attempt in a minute → `429 update-rate-limit-exceeded` (AC10).

Run `bash scripts/check-format.sh` and `bash scripts/check-types.sh` (or the
documented repository checks) to confirm compilation. The new tests are
expected to fail (red) until the endpoints exist. Do not edit older tests.

### Step 2 — Application and infrastructure

- Add F8 DTOs (`WorkingCopyRead`, `WorkingCopyUpdateRequest`, receipt result,
  conflict payload) under `src/Application/Schedules/`.
- Add `IScheduleWorkingCopyStore` and `ScheduleWorkingCopyStore`:
  - Check active session, user status, schedule existence,
    `SavedRevision != null`, and current group membership under
    `Graph1GroupLock.AcquireAsync` so a concurrent removal cannot commit after
    authorization.
  - `GET` reads `CurrentRevision` snapshot side-effect free.
  - `PUT` validates complete F6 structural shape, then in one
    `ReadCommitted` transaction: `SELECT ... FROM schedules ... FOR UPDATE`,
    receipt lookup, rate-limit check, `expectedRevision` comparison, full-copy
    insert as `expectedRevision + 1`, receipt insert, `CurrentRevision` update,
    commit. On pre-commit failure roll back all three together (`503
    persistence-unavailable`).
  - Conflict returns `currentRevision`, `savedRevision` and the latest
    authorized snapshot; recheck authorization before returning any content.
  - Pin removal requires owner acknowledgment; store acknowledgment apart from
    original pin evidence.
- Update `ScheduleDraftStore.ListAsync` (`GET /planner`) so saved items show
  their `savedRevision` content and counts, never unsaved working-copy content.
  This list is what `/plan` shows to every current group member after group
  selection; private drafts remain owner-only.
- Update `ScheduleSave` for F8 coordination without weakening V1–V5:
  owner-only, exact persisted revision comparison, `200` for a later changed
  F8 revision, failure isolation of the prior `SavedRevision` and working
  copy/receipts.

### Step 3 — Controller

- Add `ScheduleWorkingCopiesController` with routes
  `schedules/{scheduleId:guid}/working-copy` (GET, PUT), CSRF + Origin on PUT,
  strict JSON (`UnmappedMemberHandling.Disallow`, case-sensitive, no duplicate
  properties, no query), `[RequestSizeLimit(262144)]`, `Cache-Control: no-store`,
  and `application/problem+json` errors matching `docs/contract/feature-8/`.
- Keep `SchedulesController.Save` as the sole publication route; do not move
  F6 validation into the new controller.

### Step 4 — Frontend

- **Reuse `/plan` ("Plan a trip", `PlanEntryPage.tsx`) as the single entry
  point**; do not add a second top-level navigation entry. Step 1 chooses
  Manual/Agent, step 2 chooses the active group, and step 3 lists that group's
  saved plans plus the caller's private drafts via `GET /planner`. A saved and
  published plan appears with the `Saved to group` badge to every current
  member after they select the group, while private drafts stay owner-only.
- Route saved plans from that list to the new shared working-copy editor
  (e.g. `/plan/shared/:scheduleId`), and keep private drafts on
  `/plan/manual/:scheduleId`. Opening a saved plan currently navigates to the
  private draft editor, which fails for collaborators; that link must change.
- Add the shared working-copy editor for saved group schedules (reuse
  `apis/itinerary.ts` patterns and the manual editor's catalog/item selection).
- Poll `GET /working-copy` at most once every 5 seconds per open editor with
  one in-flight request; stop polling on close; refresh immediately after `409`.
- On conflict or newer revision with dirty local edits: show a clear warning,
  preserve local edits, offer latest-copy review and explicit reapply. On a
  failed poll, show stale/offline state rather than claiming synchronization.
- Label working changes as unsaved; ordinary group views keep showing
  `savedRevision` content. No publication notification on working edits.

### Step 5 — Checks and handoff

- Run, in order: `bash scripts/check-lint.sh`, `bash scripts/check-format.sh`,
  `bash scripts/check-types.sh`, `bash scripts/check-tests.sh`.
- Where Docker/PostgreSQL is unavailable, state that explicitly instead of
  claiming runtime verification.
- Update the AI log with commits, Changed/Rejected entries and real check
  results. Do not commit, push, open a PR, apply a migration or deploy until
  approval.

## 5. Definition of done

- Every case in `docs/contract/feature-8/` has a running contract test against
  PostgreSQL; two concurrent writes at one revision yield exactly one `200`
  and one `409`; exact retries never increment twice.
- Never-saved drafts and individual schedules are invisible on F8 routes;
  nonmembers receive `403` with no content.
- A pre-commit failure leaves working content, revision and receipt unchanged.
- F6 remains the sole publication gate with unchanged V1–V5, and only the owner
  publishes the exact persisted latest working revision.
- Polling preserves dirty edits, displays conflicts, and never reports false
  synchronization.
- Repository checks pass for real, with no suppressed warnings or weakened
  assertions.
