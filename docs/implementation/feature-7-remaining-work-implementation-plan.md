# F7 - Remaining work implementation plan (entry screen, manual context, real UI)

Status: implemented on 2026-12-24. No migration, deploy, commit or push without approval.

This supplements
[`feature-7-manual-planning-implementation-plan.md`](feature-7-manual-planning-implementation-plan.md)
after a repo review on 2026-12-23. Vietnamese reading copy:
`knowledge/implementation/feature-7-remaining-work-implementation-plan.vi.md`.

Canonical sources:

| Kind | File |
| --- | --- |
| F7 spec | `docs/Specs/feature-7-manual-planning.md` |
| F7 contracts | `docs/contract/feature-7/` |
| Repository rules | `AGENTS.md` |

## 1. What already exists

| Area | State | Evidence |
| --- | --- | --- |
| `POST /schedules/manual-drafts` | Implemented | `ManualScheduleDraftsController`, `ScheduleDraftStore.CreateManualAsync` |
| `GET/PUT /schedules/{id}/draft` | Implemented | `ScheduleDraftsController`, `ScheduleDraftStore` |
| `POST /schedules/{id}/save` | Implemented | `SchedulesController.Save`, `ScheduleSave` |
| F7 contract tests | Written (11 HTTP tests); runtime needs Docker | `Feature7ManualPlanningHttpContractTests.cs` |
| Agent run history | Implemented; lists **agent** plans only (`AgentRun != null`) | `Graph1RunAccess.ListAsync`, `GET /agent/runs` |
| Manual page | Prototype with sample data; no backend calls | `ManualPlanningPage.tsx` |
| Mode choice (Agent/Manual) | Missing; `/plan` is the agent page, Manual is `/manual-plan` | `App.tsx` |

## 2. Gaps to close

1. **Entry list for manual plans.** Nothing lists saved manual plans of the group
   or the member's private manual drafts. `GET /agent/runs` cannot serve this
   because it filters `AgentRun != null`.
2. **Planning context for the manual editor.** After `POST /schedules/manual-drafts`,
   the client has the schedule ID and the days but not the chosen dates, daily window,
   starting place or the members with aliases and caps, which the editor needs.
3. **Real manual page.** The setup must come first, members and places must come
   from the group and the F1 catalog, Update/Save must call the backend, and 409 must
   be handled.
4. **Review route for manual drafts.** `ReviewPlanPage` is keyed by `runId`; manual
   plans have no run.

## 3. Decisions

| Decision | Choice |
| --- | --- |
| Where the entry list lives | A new `GET /planner` (list only), beside `GET /agent/runs`; it lists both kinds with `creationMode`, does not replace the run endpoint. |
| Saved vs private | Saved plans: any member of the group sees them (`savedRevision == currentRevision`). Private drafts: only the owner. |
| Planning context | `GET /schedules/{id}/context` returns dates, daily window, starting place, group, and members (alias, display name, cap). Owner only. |
| Member participation | Every group member takes part; the planner never adds or removes members. |
| Days before places | The place picker is disabled until a draft exists with dates. Changing days after creation is not supported in this step (open item). |
| Route layout | `/plan` becomes a mode chooser; the agent page moves to `/plan/agent`; manual lives at `/plan/manual`; the old `/manual-plan` redirects. |

## 4. Steps

1. Contracts: `docs/contract/feature-7/get-planner.md`, `get-schedule-context.md`.
2. Backend: extend `IScheduleDraftStore` with `ListAsync(accountId, sessionId)` and
   `ReadContextAsync(accountId, sessionId, scheduleId)`; add `PlannerListController`
   (`GET /planner`) and `GET /schedules/{scheduleId}/context` in
   `ScheduleDraftsController`. Reuse `IsOwnerAsync`; no new table, no migration.
3. Contract tests for both endpoints (list: saved visible to a member, drafts
   owner-only, no agent runs, empty list; context: owner reads, other member 404).
4. Frontend: API functions, mode chooser, manual entry screen, rewrite
   `ManualPlanningPage` to load groups/members/catalog from the backend and to call
   create/update/save.
5. Checks: `bash scripts/check-lint.sh`, `check-format.sh`, `check-types.sh`,
   `check-tests.sh` (tests need Docker).

## 5. Definition of done

- Entry screen: choose mode, choose group, see saved plans and own drafts, open or create.
- Dates are chosen before places; members and caps shown come from the group.
- Update/Save go through the existing endpoints; a 409 keeps the local edits.
- No new table or migration; V1-V5 and existing tests untouched.

## 6. Completion check (2026-12-24)

| Spec criterion | Evidence |
| --- | --- |
| AC1 (no fake agent run, ready group, empty revision) | `ManualScheduleDraftsController.Create`, `ScheduleDraftStore.CreateManualAsync`; 201 `creationMode: manual`, `runId: null`, `revision: 1`, `days: []` |
| AC2 (same catalog and eligibility) | `ManualPlanningPage` uses `getPlaces`/`getPlaceDetail` and F1 `planningEligibility`; `ScheduleValidator` V1/V2 on Save |
| AC3 (move without rescheduling) | `moveStop`, `dropStopOn`, `dropStopOnDay` preserve `start`, `end`, `items`; `stopIssues` shows order conflicts |
| AC4 (per-member allocations) | `toDays` emits one `SaveItem` per `(itemId, travelerAlias)` from `quantities`; `ScheduleValidator.ValidateCost` |
| AC5 (incomplete stays private, unsavable) | `toDays` omits empty days, keeps `0` quantities; `canSaveFinal` blockers; `ReadAsync`, `ReadContextAsync`, `ListAsync` are owner-scoped for drafts |
| AC6 (no manual exemption from V1-V5) | `POST /schedules/{id}/save` uses `ScheduleSave` and `ScheduleValidator`; `Save rejected` banner lists `violations` |
| AC7 (no lost revision / duplicate plan) | `UpdateAsync` `expectedRevision` check, `SaveAsync` idempotency and revision checks, 409 banner keeps local edits |
| AC8 (unavailable is not free/valid) | `vnd(null)` shows "Price unavailable"; `hasUnavailablePrice` blocker; `priceVnd` stays `null` when details are missing |
| AC9 (wall time includes waiting/resume) | Planning session correlation stored (`CreationFingerprint`, `FirstSavedAt`); full timing experiment is F8/F9 scope |
| AC10 (unconfigured group rejected) | `CreateManualAsync` returns `422 budget-not-configured`; entry screen disables start until `budgetReady` |

Open items outside this step: changing trip dates after draft creation, AC9 wall-time reporting and F8/F9 collaboration.
