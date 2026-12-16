# AI-LOG - PA4

Append-only activity log for PA4. Entries record assistant output, observed
validation and human direction. `TODO(human)` means human feedback has not been
supplied for that entry; it is not evidence of an action that occurred.

## 2026-12-16 - Bind the F5 private draft on the owner's first persist

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 F5 (private drafts) with the F6 Save boundary.
- **Branch:** `feature/f5-draft-first-handoff` (created from `main` after
  `ff03620`).
- **Task given:** The Graph 2 worker got `401 service-unauthenticated` when
  claiming the run; after that was fixed, the user asked to follow the
  teammate's draft-first flow: Graph 2 writes `<runId>_drafting.json`, the user
  reads and edits it in the UI, and only then does the backend persist to the
  database.
- **Sources read:** `Graph1InternalController.cs`, `McpToolsController.cs`,
  `Graph2DraftHandoff.cs`, `ScheduleDraftStore.cs`, `ScheduleSave.cs`,
  `Graph1RunsController.cs`, `ReviewPlanPage.tsx`, `itinerary.ts`,
  `docs/Specs/feature-5-human-confirmations-and-private-drafts.md`,
  `docs/contract/feature-4/graph2-draft-handoff.md`.
- **How we found the problem:** Core authenticates worker requests with
  `Graph1:WorkerSecret`, but the Python MCP client sent `MCP_SECRET_KEY`. Later,
  the schedule was created by the internal Graph 2 handoff before the user had
  a chance to review anything, and the handoff contract had not been approved.
- **What the assistant produced:**
  - `fix(graph2)` (commit `ff03620`): `mcp_client.py` sends the Graph 1 worker
    secret; a new test asserts the worker secret, not the MCP secret, is sent.
  - This branch: removed `POST /internal/agent/runs/{runId}/itinerary-drafts`,
    `IGraph2DraftHandoff`, `HandoffRequest`, `HandoffOutcome` and
    `Graph2DraftHandoff`; added `Graph2ScheduleReader` for the owner-facing
    draft read.
  - Draft-first binding: `POST /agent/runs/{runId}/draft` and
    `ScheduleDraftStore.CreateAsync` create the run's first private revision
    (`saved_revision = null`) only when the owner persists their review;
    the Review page calls it when no `scheduleId` exists yet.
  - `docs/contract/feature-5/private-drafts.md`: the F5 contract with a
    Vietnamese summary. `docs/contract/feature-4/graph2-draft-handoff.md` was
    deleted at the user's direction because it had not been approved.
- **Changed through human review:** The user chose the teammate's flow and
  approved deleting the unapproved handoff contract.
- **Rejected through human review:** The internal worker handoff as the path
  that creates the schedule; no Core authentication rule was relaxed.
- **Validation:** `dotnet build` clean (0 warnings); `dotnet test --no-build`
  378 passed, 2 skipped (opt-in end-to-end), after Docker was started;
  frontend `npm run lint` has only the pre-existing `PrototypeStateContext`
  fast-refresh warning and `tsc` reports no errors.
- **Limitations:** No live deployment was exercised. The F5 draft endpoints
  still have no contract tests. Whether `POST /agent/runs/{runId}/draft`
  should verify the days against the Cloudinary draft asset is open.
- **Evidence:** `docs/contract/feature-5/private-drafts.md`,
  `src/WebApi/Controllers/ScheduleDraftsController.cs`,
  `src/Infrastructure/Schedules/ScheduleDraftStore.cs`,
  `src/WebFrontend/src/pages/ReviewPlanPage.tsx`.
- **Suggested commit:** `feat(f5): bind the private draft on the owner's first persist`.

## 2026-12-16 - Edit and save the F5 private draft from the review page

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 F5 (private drafts) with the F6 Save boundary.
- **Branch:** `feature/f5-draft-first-handoff`.
- **Task given:** The user could not interact with the Review your plan page -
  no place editing and no Save draft - and asked to complete it, then to fix
  the resulting `Cannot read properties of undefined (reading 'map')` crash,
  and to give the F5 endpoints a detailed contract.
- **Sources read:** `docs/contract/feature-5/private-drafts.md`,
  `ReviewPlanPage.tsx`, `itinerary.ts`, `apiClient.ts`, `errors.ts`,
  `ScheduleDraftsController.cs`, `SchedulesController.cs`,
  `ScheduleDraftStore.cs`, `ScheduleSave.cs`, `IScheduleDraftStore.cs`,
  `Graph1RunsController.cs`, `Graph1RunAccess.cs`, `AgentRun.cs`,
  `PlanningSession.cs`, `Schedule.cs`, `Graph1PostgresFixture.cs`,
  `ScheduleSaveHttpContractTests.cs`, `useVisitedPlaces.ts`, `useWantToGo.ts`.
- **How we found the problem:** The contract's first-persist endpoint
  `POST /agent/runs/{runId}/draft` did not exist in the backend, so the page
  had no `scheduleId` and Save stayed disabled. Probing the running dev server
  returned a route-less Kestrel `404`, which the UI showed as the generic
  "Could not save your draft." The later crash was traced to merging the
  persisted revision back by array index: stored days are JSONB, whose key
  order is not preserved, and removing a stop shifts indexes, so a stop
  resolved to `undefined` and `stop.items.map` threw.
- **What the assistant produced:**
  - `ScheduleDraftStore.CreateAsync` and `POST /agent/runs/{runId}/draft` in
    `Graph1RunsController`: owner/session/CSRF checks, closed body validation,
    `candidates_confirmed` requirement, `201` on create and `200` when the run
    already has a schedule.
  - `bindRunDraft` in `itinerary.ts`; editable stop times, item quantities and
    stop removal plus a Save draft action in `ReviewPlanPage.tsx`, with
    matching styles in `planning.css`.
  - Stable `date|placeId|occurrence` stop keys and `itemId-travelerAlias` item
    keys for merging, so the crash is gone; Save now submits the exact
    persisted days instead of recomputing them from the unedited draft.
  - `ScheduleDraftHttpContractTests` (7 cases) and a rewritten
    `docs/contract/feature-5/private-drafts.md` documenting each endpoint,
    its payloads and error codes.
- **Changed through human review:** The user asked for the review page to be
  completed, then for the crash to be fixed along the proposed lines, then for
  a detailed contract and a log entry with a commit name.
- **Rejected through human review:** Matching stops by array position; no
  existing test or validator rule was changed.
- **Validation:** Backend build succeeded with 0 warnings (built to a
  separate output directory because the running dev server locks
  `bin/Debug`); full contract suite 385 passed, 2 skipped (opt-in
  end-to-end); frontend `tsc` reports no errors and `npm run lint` has only
  the pre-existing `PrototypeStateContext` fast-refresh warning.
- **Limitations:** No live deployment was exercised; the dev server must be
  restarted to serve the new endpoint. `PUT /schedules/{id}/draft` still does
  not include `currentRevision` in a `revision-conflict` problem. Whether
  `POST /agent/runs/{runId}/draft` should verify days against the Cloudinary
  draft asset remains open.
- **Evidence:** `docs/contract/feature-5/private-drafts.md`,
  `src/WebApi/Controllers/Graph1RunsController.cs`,
  `src/Infrastructure/Schedules/ScheduleDraftStore.cs`,
  `src/WebFrontend/src/pages/ReviewPlanPage.tsx`,
  `tests/AITravelPlanner.ContractTests/ScheduleDraftHttpContractTests.cs`.
- **Suggested commit:** `feat(f5): edit and save the private draft from the review page`.
