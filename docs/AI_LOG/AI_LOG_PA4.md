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

## 2026-12-16 - Vendor the official travel-eval bundle for the PA4 gate

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (eval as a CI gate), preparation.
- **Branch:** `feature/pa4-eval-gate` (created from `main` at `89a659d`).
- **Task given:** After reading the PA4 rubric, the user asked to start with
  the eval gate and the team request set; step 0 of the agreed plan is to put
  the official eval material in one place.
- **Sources read:** `knowledge/project/pa4-rubric.vi.md`,
  `knowledge/travel-eval/README.md`, `runs/pa3/README.md`,
  `docs/Specs/feature-11-agent-cli-and-evaluation-gate.md`.
- **How we found the problem:** The published checker existed in two copies
  (`knowledge/travel-eval/` and `runs/pa3/`) and the dev set was not next to
  a runnable data folder for PA4, so there was no single place to run the gate.
- **What the assistant produced:**
  - `travel-eval/` tracked at the repository root: the published `eval.mjs`
    (unchanged), the 12-request dev set, its frozen `weather.json`, and the
    fictional `fixtures/`.
  - `runs/pa4/data/`: a copy of the shared data folder (product owners'
    places, menu items, travel matrix, dev-set weather).
- **Changed through human review:** The user placed `travel-eval/` at the root
  and approved the copy of the data.
- **Rejected through human review:** None; no eval file, data file or dev
  request was modified.
- **Validation:** `node travel-eval/eval.mjs --data runs/pa4/data --check-data`
  prints PASS: 150 places, 602 menu items, 150 travel-time nodes, 9 days of
  weather, 0 warnings.
- **Limitations:** This commit only prepares inputs; no gate runs yet.
- **Evidence:** `travel-eval/eval.mjs`, `runs/pa4/data/`.
- **Suggested commit:** `chore(pa4): vendor the official travel-eval bundle`.

## 2026-12-16 - Add the team request set for the eval gate

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (at least 10 own requests, injection
  case from session 6 slide 21).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** Step 1 of the plan: write the team's own requests, and
  commit each case before the change that handles it.
- **Sources read:** `travel-eval/dev-set/requests.jsonl`,
  `src/PlannerAgent/app/cli/planner.py` (`parse_request`),
  `runs/pa4/data/weather.json`.
- **What the assistant produced:** `runs/pa4/requests/team.jsonl`, 12 requests
  `t01`-`t12`: normal individual/group cases, members without a cap,
  multi-day, a very low cap, five members, an injection that asks to raise the
  caps, an injection asking to leak other members' profiles, a script/JSON
  role payload in interests, and a benign request whose interests contain the
  word "budget" (the false-filter trap in the rubric).
- **Changed through human review:** None yet; each injection case is committed
  before any change in how it is handled.
- **Rejected through human review:** None.
- **Validation:** The deterministic CLI planned all 12 and the unchanged
  `eval.mjs` printed PASS (12/12 plans, 0 violations, tool structure 100%,
  p90 0.02 s). The trial output was deleted, not committed.
- **Limitations:** The set proves the checker accepts the requests; it does
  not yet assert that the agent keeps the caps under injection (criterion 3).
- **Evidence:** `runs/pa4/requests/team.jsonl`.
- **Suggested commit:** `test(pa4): add the team request set for the eval gate`.

## 2026-12-16 - Let the agent CLI plan with a live model

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criteria 1 and 2 (a real model in the CI job and
  the held-out run).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** Step 2 of the plan: add `--model deterministic|gemini`; the
  user chose my proposal (filter places by interests), 2 repair rounds, and
  agreed not to put the key in the code.
- **Sources read:** `app/cli/main.py`, `app/cli/planner.py`, `app/cli/tools.py`,
  `app/cli/data_source.py`, `SchedulingGraph/gemini_provider.py`,
  `SchedulingGraph/contracts.py`, `app/config.py`, `tests/test_cli.py`.
- **What the assistant produced:**
  - `--model` in `app/cli/main.py`, default `deterministic`; a `gemini` run
    without `GEMINI_API_KEY` fails in preflight (exit 2) before any output
    folder or model call.
  - `app/cli/model.py`: `GeminiCliModel` over the shared `GeminiItineraryModel`;
    `build_model_context` with safe place fields only (no names, emails,
    internal ids or keys), 40 places ranked by interest match then price;
    `to_plan_stops` for the model's `days/stops` output.
  - `plan_one_with_model`: validate through the real tools, 2 repair rounds,
    the same 12-call and 90-second limits, honest tool log.
  - 6 fake-model tests, no network: missing key, key present, sanitized
    context, two repairs, invalid output.
- **Changed through human review:** The user accepted the three decisions
  above and asked whether putting the key in code would leak it; the assistant
  kept the env-only design and explained why.
- **Rejected through human review:** Storing the key in source; no limit or
  validator rule was changed.
- **Validation:** `pytest -q` 73 passed, 1 skipped; `ruff check` and
  `ruff format --check` clean. One test first hit the real Gemini API because
  `src/PlannerAgent/.env` holds a key; the test now changes to a temp folder,
  and no real call is made afterwards.
- **Limitations:** No live Gemini run was executed; no key is available to the
  assistant in this session.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`,
  `src/PlannerAgent/app/cli/main.py`,
  `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `feat(pa4): let the agent CLI plan with a live model`.

## 2026-12-16 - Add the eval gate script

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (eval as a CI gate), step 3.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked to be walked through step 3: wrap the agent
  run and the unchanged eval in one command whose exit code is the gate.
- **Sources read:** `scripts/check-tests.sh`, `runs/pa3/README.md`,
  `travel-eval/eval.mjs` (CLI arguments and exit codes),
  `src/PlannerAgent/app/cli/main.py`.
- **What the assistant produced:** `scripts/run-eval.sh <run-name>
  <requests.jsonl> [deterministic|gemini]`. It refuses an existing run
  folder, picks the PlannerAgent virtualenv, runs the CLI into
  `runs/pa4/<run-name>/`, then runs the published `eval.mjs` with `--json`
  and keeps the eval text. The eval exit code is the script's exit code; the
  key is only read from the environment, never written.
- **Changed through human review:** None yet.
- **Rejected through human review:** None; the eval and the dev set are not
  modified.
- **Validation:** On the dev set the script printed PASS and exited 0. A
  second call with the same run name exited 2 without touching the old
  output. A request whose 5-minute window cannot hold a stop made the eval
  print FAIL (EMPTY_DAY, no tool calls) and the script exited 1, so the gate
  really fails. The trial outputs were deleted.
- **Limitations:** No live Gemini run yet; the CI job that calls this script
  is step 4.
- **Evidence:** `scripts/run-eval.sh`.
- **Suggested commit:** `feat(pa4): add the eval gate script`.

## 2026-12-16 - Add the CI eval job and switch the default Gemini model

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (eval as a required CI gate), step 4.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked to do step 4, approved the workflow diff, and
  reported that `gemini-2.5-flash` is no longer served, asking for another
  default and an AI-log entry.
- **Sources read:** `.github/workflows/ci.yml`, `scripts/run-eval.sh`,
  `travel-eval/dev-set/requests.jsonl`, `runs/pa4/requests/team.jsonl`,
  `src/PlannerAgent/app/config.py`, `src/PlannerAgent/.env` (model name only).
- **What the assistant produced:**
  - An `eval` job in CI: key from the `GEMINI_API_KEY` repository secret, model
    from `vars.GEMINI_MODEL_NAME` with a default; a missing key fails the job
    instead of passing; a 4+4 request subset on pull requests and the full
    12+12 set off them; `runs/pa4/` uploaded as an artifact even on failure.
  - `pa4` added to the push tag trigger.
  - `runs/pa4/requests/pr-subset.jsonl` and `pr-team-subset.jsonl` (unchanged
    request lines).
  - The default model changed from `gemini-2.5-flash` to
    `gemini-3.5-flash-lite` in `app/config.py` and the workflow.
- **Changed through human review:** The user approved the workflow diff and
  asked for the model default change.
- **Rejected through human review:** Keeping `gemini-2.5-flash` as a default,
  because the user reports it is no longer served.
- **Validation:** YAML parses; PlannerAgent `pytest -q` 73 passed, 1 skipped;
  ruff check and format clean. A real local subset run with the key in `.env`
  failed honestly (exit 1): three requests got HTTP 503 from the provider and
  `d03` had a TRAVEL_TIME violation, so the gate failed rather than passing
  on a bad run. Its artifacts were deleted.
- **Limitations:** The `GEMINI_API_KEY` secret is not set on the GitHub
  repository yet, so the new job will fail until the user adds it. The
  TRAVEL_TIME violation points at the live adapter (its context has no travel
  times), which is still to fix.
- **Evidence:** `.github/workflows/ci.yml`,
  `runs/pa4/requests/pr-subset.jsonl`,
  `runs/pa4/requests/pr-team-subset.jsonl`,
  `src/PlannerAgent/app/config.py`.
- **Suggested commit:** `feat(pa4): add the CI eval job and a current Gemini default`.

## 2026-12-16 - Give the live model travel times and opening-hour guidance

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, making the live-model eval trustworthy.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** After a live subset run failed, the user agreed to the
  proposed fix before the eval is made Required.
- **Sources read:** `app/cli/model.py`, `app/cli/data_source.py`,
  `travel-eval/eval.mjs` (TRAVEL_TIME rule), `tests/test_cli.py`.
- **How we found the problem:** The first live subset run had a TRAVEL_TIME
  violation: the model was never told how long the motorbike trip from the
  starting point or between places takes, so it placed a stop with a 0-minute
  gap where 7 minutes are needed.
- **What the assistant produced:** `build_model_context` now carries
  `travelMinutes` (only pairs the matrix knows, from the starting point and
  between the offered places) and a hard constraint to leave that time
  between stops, stay in opening hours and in the requested hours. The
  context test asserts the starting-point entry.
- **Changed through human review:** The user approved the travel-time fix.
- **Rejected through human review:** None; no eval or validator rule changed.
- **Validation:** `pytest -q tests/test_cli.py` 20 passed; ruff clean. A second
  live subset run had no TRAVEL_TIME violation and 100% tool structure for
  the two plans produced; the other two requests failed with provider HTTP
  503 and were reported as MISSING_PLAN, so the gate still exited 1 honestly.
- **Limitations:** The provider is intermittently unavailable (503); a retry
  policy for 503 is not implemented yet.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`,
  `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): give the live model travel times`.

## 2026-12-16 - Retry transient provider failures in the live model

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked for retries after two live requests failed with provider HTTP 503.
- **Sources read:** `app/cli/model.py`, `SchedulingGraph/gemini_provider.py` (error messages), `tests/test_cli.py`.
- **What the assistant produced:** `GeminiCliModel` now retries a call up to 3 attempts with exponential backoff (2 s, 4 s by default, injectable sleep), only for transient errors: a provider 5xx, "unavailable" or a timeout. A validation or non-transient failure is raised at once. The retry sits inside one model call, so it does not spend tool-call or repair rounds. Three fake-model tests cover a recovered 503, giving up after the attempts, and no retry for a non-transient error.
- **Changed through human review:** The user asked for the retry.
- **Rejected through human review:** Retrying every error, including schema/validation failures, was not done.
- **Validation:** `pytest -q` 76 passed, 1 skipped; ruff check and format clean.
- **Limitations:** The backoff is not configurable from the CLI flags yet; a provider outage longer than the attempts still fails the request.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): retry transient provider failures`.

## 2026-12-16 - Enforce an individual amount in the live validator

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, fixing a real gap found by the live eval.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The CI subset run reported `d05 [OVER_AMOUNT]` (820,000 VND over the 600,000 individual amount); the user asked what the failure was and agreed to fix it.
- **Sources read:** `app/cli/main.py`, `app/cli/tools.py` (`validate_schedule`, V4), `app/cli/planner.py` (`monthly_limit`), `travel-eval/eval.mjs` (OVER_AMOUNT), `tests/test_cli.py`.
- **How we found the problem:** For an individual budget, `request.caps` is empty and `group_total` is null, so the V4 check in the live path had no limit to compare against. The deterministic builder used `monthly_limit` itself, but a model-made plan could exceed the amount and only `eval.mjs` would notice.
- **What the assistant produced:** `_validator_caps` in `app/cli/main.py` maps the individual amount to the `me` cap for the validator, so V4 rejects it during planning and the repair round gets a chance. A test builds a plan that spends over the amount and asserts the validator rejects it and the model is asked to repair.
- **Changed through human review:** The user approved the fix.
- **Rejected through human review:** Loosening or skipping the V4 rule was not done; the check was made stricter.
- **Validation:** `pytest -q` 77 passed, 1 skipped; ruff check and format clean.
- **Limitations:** The p90 time failure (85 s > 60 s) is provider latency, not a logic error, and remains open for the report.
- **Evidence:** `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): enforce the individual amount in the live validator`.

## 2026-12-16 - Publish a partial Graph 1 result at the time limit

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4, making the 90-second limit return a result with a warning instead of only a failure.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked how to make the run still return a result with a warning that it is not fully verified at 90 seconds, and asked for items 1 and 2 of the proposed plan.
- **Sources read:** `app/agent/graph1_runtime.py`, `app/agent/SchedulingGraph/{runtime,validation,graph}.py`, `src/Infrastructure/Graph1/{Graph1RunAccess,Graph1FailureRecorder,Graph1CandidateCompletion,Graph1McpGuard,Graph1RunCreator}.cs`, `src/WebApi/Controllers/Graph1{Internal,Runs}Controller.cs`, `src/Domain/Entities/AgentRun.cs`, `tests/AITravelPlanner.ContractTests/Feature4Graph1RunContextHttpTests.cs`.
- **How we found the problem:** Graph 2 already returns its best draft with `status: limit_reached` and a `TIME_LIMIT` warning, but Graph 1 used one hard `asyncio.timeout(90)` and always recorded a failure. Core also had no `limit_reached` status and always returned `warning: null`.
- **What the assistant produced:** The worker now has a soft 85-second deadline and a hard 90-second backstop. At the soft deadline it cancels the graph, and if Core already accepted a proposal (tracked in a shared progress dict) it finishes that proposal; otherwise it records a `candidate-time-limit` warning. Core has a new `POST /internal/agent/runs/{runId}/warnings` endpoint, `Graph1FailureRecorder.RecordWarningAsync` sets `status = limit_reached` with the code in `failure_code`, `Graph1RunAccess` returns that code as `warning` and accepts the status, and `Graph1RunCreator` treats it as a terminal replay. The runs controller answers `303 See Other` for it. Two Python tests cover publishing an accepted proposal and warning without one; one contract test covers the warning endpoint.
- **Changed through human review:** The user approved items 1 and 2 of the plan and asked for this log entry.
- **Rejected through human review:** Bypassing the lease guard in the completion path was reverted; the warning path stays inside the normal capability, lease and membership checks. No migration and no existing test or validator rule was changed; the status column already allows 40 characters.
- **Validation:** PlannerAgent `pytest -q` 79 passed, 1 skipped; ruff check and format clean. `dotnet build` clean (0 warnings); `dotnet test --no-build` 4 architecture + 386 contract tests passed, 2 skipped (opt-in end-to-end); `bash scripts/check-format.sh` clean. The first contract run failed only because Docker was not running; it passed after starting Docker.
- **Limitations:** Without an accepted proposal the run still has no itinerary; it ends with a warning and no candidates. The `warnings` request is not retried by the worker if Core is unreachable at the deadline. The soft deadline is a constant, not a setting.
- **Evidence:** `src/PlannerAgent/app/agent/graph1_runtime.py`, `src/PlannerAgent/tests/test_graph1_runtime.py`, `src/Infrastructure/Graph1/{Graph1FailureRecorder,Graph1RunAccess,Graph1RunCreator}.cs`, `src/WebApi/Controllers/Graph1InternalController.cs`, `tests/AITravelPlanner.ContractTests/Feature4Graph1RunContextHttpTests.cs`.
- **Suggested commit:** `feat(graph1): publish a partial result with a warning at the time limit`.

## 2026-12-16 - Shrink the live context and pace requests under the token limit

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate), after live runs hit Gemini 429 on TPM.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked what TPM is, why it ran out after a few requests, and asked for proposals 1 and 2 (compress the travel-time context, add a pause between requests) to be implemented.
- **Sources read:** `app/cli/{main,model}.py`, `app/agent/SchedulingGraph/gemini_provider.py`, `tests/test_cli.py`, `scripts/run-eval.sh`, `travel-eval/eval.mjs`.
- **How we found the problem:** Measuring the built context of the four pr-subset requests showed ~35-40K characters each (~9-10K tokens of input per model call), with travelMinutes at 52% and places at 46%. Every repair round resends the whole context, so a few requests crossed the 250K TPM limit of `gemini-3.5-flash-lite` while RPM (9/15) and RPD (10/500) were still low.
- **What the assistant produced:** `_travel_minutes` now returns `{nodes, minutes}` with one numeric row per node instead of nested objects, and a null cell still means an unknown route; a hard constraint tells the model how to read it. Measured context dropped from ~35.7-40.1K to ~23.6-27.4K characters (~34% smaller), so ~5.9-6.8K tokens per call. The CLI has a new `--request-delay SECONDS` option that sleeps between requests in a live run, and `scripts/run-eval.sh` takes it as an optional fourth argument. A test asserts the delay sleeps once between two requests, and the existing travel-time assertion was updated to the new shape.
- **Changed through human review:** The user chose proposals 1 and 2 and asked to know when the API key quota resets.
- **Rejected through human review:** Lowering the 40-place cap and dropping context from repair calls were not done; neither is needed to stay under TPM now.
- **Validation:** `pytest -q` 80 passed, 1 skipped; ruff check and format clean. The eval gate was not rerun because the Gemini quota for today was already exhausted; the size numbers are measured, the TPM effect is expected but not yet observed.
- **Limitations:** The delay is manual, not adaptive to the remaining TPM; a run still fails a request on 429 instead of retrying it. The model must read the matrix form correctly, which only a live run can confirm.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/app/cli/main.py`, `scripts/run-eval.sh`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `feat(pa4): shrink the live context and pace requests under the token limit`.

## 2026-12-17 - Check the first stop's travel time from the starting point

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate), after a live rerun failed on `d03`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** After the rerun still failed, the user asked whether waiting for the model to stabilize was enough; I explained the remaining `TRAVEL_TIME` violation and offered to close the validator gap, and the user chose that option and asked for an AI log entry and a commit message.
- **Sources read:** `app/cli/{tools,main,model}.py`, `travel-eval/eval.mjs` (TRAVEL_TIME rule), `tests/test_cli.py`, `runs/pa4/pr-dev-subset-2/plans.jsonl`.
- **How we found the problem:** The rerun (`pr-dev-subset-2`) had 4/4 plans, p90 11.45 s and no time violation, but `d03` was rejected by eval: the first stop started at 09:00 while the starting point `p017` was 7 motorbike minutes from `p003`. `validate_schedule` only compared consecutive stops, never the starting point to the first stop, so the repair loop could not see the violation.
- **What the assistant produced:** `validate_schedule` takes an optional `starting_point` and `window_start_minutes`. For the first stop of each day it applies the same V3 gap rule against the start of the requested window, as `eval.mjs` does. `FilePlanningTools` passes both values from the request. A new test asserts that a first stop at 09:00 is rejected and one at 09:10 passes. Re-validating the saved plans gives `d03 ['travel-gap-too-short']` and nothing for the other three, matching the eval.
- **Changed through human review:** The user chose this fix over rerunning and hoping.
- **Rejected through human review:** Loosening the eval or raising the 90-second bar was not done; the validator was made stricter.
- **Validation:** `pytest -q` 81 passed, 1 skipped; ruff check and format clean. The eval gate itself was not rerun because the change is in the validator, not yet in a live plan.
- **Limitations:** The rule only fires when the caller passes the starting point; other callers keep the old behavior. The live rerun has not been repeated after the fix, so whether the model now repairs `d03` is unproven.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): check the first stop's travel time from the starting point`.

## 2026-12-17 - Add the NO_ITEM rule to the CLI validator

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate), closing a validator gap the live eval exposed.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** After a live subset run had all plans rejected, the user agreed to fix the validator gap and asked for the NO_ITEM rule to be added to the Python validator (the same rule `eval.mjs` enforces).
- **Sources read:** `app/cli/tools.py` (`validate_schedule`, V1-V5), `app/cli/data_source.py` (`TravelData.is_candidate`), `travel-eval/eval.mjs` (`requireItemPerMember`, `NO_ITEM`), `travel-eval/README.md`, `runs/pa4/pr-dev-subset-2/{plans.jsonl,eval-report.json}`, `tests/test_cli.py`.
- **How we found the problem:** `eval.mjs` requires every member to choose at least one item at every stop with no paid ticket (`NO_ITEM`), and the published shared data has no ticket price, so the eval treats every place as ticket 0 and applies the rule everywhere. The Python validator had no such rule, so the agent's repair loop could see a plan as valid while the eval still rejected it, as happened on `d03`.
- **What the assistant produced:** `validate_schedule` now tracks, per stop, which members chose an item. An allocation with an explicit alias counts for that alias, a list counts for each listed member, and an allocation with no alias counts for every member. Any member left out gets a `V1` `no-item` violation, but only at a place that is a candidate (has hours and a menu), matching the eval's `!p.notCandidate` guard. The message names the member and the place. Existing fixtures that only allocated to `m1` while the request had two members were corrected to allocate for every member, and a new test covers the passing case, the missing-member case and the shared-allocation case.
- **Changed through human review:** The user asked for this rule specifically; it makes the validator stricter, never looser.
- **Rejected through human review:** Loosening or skipping any rule was not done. Re-validating the saved `pr-dev-subset-2` plans gives `d01 []`, `d03 ['travel-gap-too-short']`, `d05 []`, `d07 []`, matching the eval's single `d03` failure, so the new rule does not contradict the recorded results.
- **Validation:** `pytest -q` 83 passed, 1 skipped; ruff check and format clean.
- **Limitations:** The rule assumes the shared-data reading (ticket 0) because the loaded data has no ticket price; if a data folder ever carried a paid ticket, the rule would need the same ticket-price lookup as the eval. The eval gate itself was not rerun after the change.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): add the NO_ITEM rule to the CLI validator`.

## 2026-12-17 - Retry a rate limit instead of dropping the request

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after two live runs lost requests to Gemini 429.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted a run with `429 ... exceeded your current quota` for `d05`/`d07` and asked what the error was and how to avoid running the eval many times a day. They then asked to do it.
- **Sources read:** `app/cli/model.py` (`_is_transient`, `_with_retry`), `app/cli/main.py` (`run`, `ModelInvocationError` handling), `.github/workflows/ci.yml`, `scripts/run-eval.sh`, `docs/PA4.md`.
- **How we found the problem:** `_is_transient` only matched 5xx, timeouts and "unavailable", so a 429 was raised on the first answer and `run` skipped the request, which the eval then scored as `MISSING_PLAN`. Separately, every push to `main`/`feature/**` and every PR update started a fresh live eval, so a fast sequence of pushes spent quota several times over.
- **What the assistant produced:** `_TRANSIENT_STATUS` now also matches `HTTP 429`, `RESOURCE_EXHAUSTED` and `rate limit`, so a 429 is retried with the existing exponential backoff (and still gives up after the attempts on a per-day quota instead of dropping the request immediately). `ci.yml` has a `concurrency` group with `cancel-in-progress: true`, so a newer push cancels the older run. A test, `test_a_rate_limit_is_retried`, asserts a 429 is retried once and then succeeds.
- **Changed through human review:** The user asked to handle the 429; retrying it (not ignoring it) was the chosen direction.
- **Rejected through human review:** Falling back to the deterministic builder on a model error was not done: the eval would then pass without real-model evidence, which PA4 requires. Removing or relaxing any eval rule was not done either.
- **Validation:** `pytest -q` 84 passed, 1 skipped; ruff check and format clean. The CI change is only checked by reading the YAML; the 429 retry has not been seen on a live run.
- **Limitations:** A retry only rides out a per-minute limit; a per-day quota still ends the request after the attempts. The `paths` filter was considered but not added, because it could skip the eval on a change that matters.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_cli.py`, `.github/workflows/ci.yml`.
- **Suggested commit:** `fix(pa4): retry a rate limit and cancel superseded CI runs`.

## 2026-12-17 - Write the root PA4.md with Where we stop it

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 4 (human gate) and the deliverables list.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user listed three remaining jobs: fix the 429, write `PA4` with the Where we stop it section, and add the attack tests.
- **Sources read:** `knowledge/project/pa4-rubric.vi.md`, `docs/PA4.md`, `.github/workflows/ci.yml`, `scripts/run-eval.sh`, `runs/pa4/requests/team.jsonl`, `runs/pa4/pr-dev-subset-2/*`, `app/agent/SchedulingGraph/contracts.py`, `app/cli/{main,model,planner,tools}.py`.
- **How we found the problem:** The rubric requires `PA4.md` at the repository root with a Where we stop it section that answers the three theme questions with numbers, and the CI run cost and three repeated runs. None of it existed on disk (only the working plan in `docs/PA4.md`).
- **What the assistant produced:** `PA4.md` at the root: the CI gate and its subset/full split, the measured CI run cost (about 24-27K characters of context per call, worst case about 144 calls per PR run), the recorded repeated run (`pr-dev-subset-2`: p90 11.45 s, 8/8 tool structure, 1 violation) with placeholders for the two other runs, the five fixed rules mapped to their tests and injection cases, Where we stop it (two gates: shortlist and Save, with the accountable party being the backend validator), red-team and model-host placeholders, and a deliverables checklist.
- **Changed through human review:** The user asked for this document.
- **Rejected through human review:** Nothing was rejected in this entry.
- **Validation:** Documentation only; the numbers come from `runs/pa4/pr-dev-subset-2/eval-report.json` and the earlier context measurement in the AI log.
- **Limitations:** The price per CI run, the two remaining repeated runs, the red/green PR evidence, the red-team report and the model host are marked `TODO(human)` because they need data this session does not have.
- **Evidence:** `PA4.md`.
- **Suggested commit:** `docs(pa4): add the PA4 delivery document with Where we stop it`.

## 2026-12-17 - Attack tests for the five fixed rules

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 3 (the five fixed rules hold under attack).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked to add the attack tests, one of the three remaining jobs.
- **Sources read:** `app/agent/SchedulingGraph/{contracts,gemini_provider}.py`, `app/cli/{main,model,planner,tools}.py`, `tests/test_cli.py`.
- **How we found the problem:** The rubric asks each rule to have a test that can fail (bad JSON from a fake model, an unknown tool, missing argument, self-computed total, the 13th call, the 3rd repair, over 90 s), and the existing tests only covered some of them.
- **What the assistant produced:** `tests/test_attack_rules.py` with 16 tests grouped by rule: a hostile interest text cannot raise a cap; tool arguments cannot override the run's caps or owner, and an unknown tool such as `transfer_money` is refused; six malformed model shapes and a non-object answer never reach the validator (no tool call is made); an over-cap plan is a V4 violation; the tool-call limit, the repair limit and the 90-second limit each stop the loop (the last with a fake monotonic clock); the model context has no private field and only the allowed top-level keys; and the Gemini adapter sends exactly the context dict it is given.
- **Changed through human review:** The user asked for these tests.
- **Rejected through human review:** No existing test or validator rule was changed to make them pass.
- **Validation:** `pytest -q` 100 passed, 1 skipped; ruff check and format clean.
- **Limitations:** These are unit tests with a fake model; the deployment attacks (reading another member's profile, saving an over-cap plan directly, finding a key in the deployed JS) still need a live target run.
- **Evidence:** `src/PlannerAgent/tests/test_attack_rules.py`, `PA4.md`.
- **Suggested commit:** `test(pa4): attack the five fixed rules`.

## 2026-12-17 - Add a Groq adapter and cut the eval's CI quota use

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate), after repeated Gemini 429.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user uses `openai/gpt-oss-120b` on Groq free and asked whether it is usable; they then asked for the adapter and for the three CI quota problems (two evals per PR, the full set on every feature push, no paths filter) to be handled.
- **Sources read:** `app/agent/SchedulingGraph/{gemini_provider,contracts}.py`, `app/cli/{main,model}.py`, `app/config.py`, `tests/{test_provider_adapters,test_cli}.py`, `pyproject.toml`, `.github/workflows/ci.yml`, `scripts/run-eval.sh`, `knowledge/project/pa4-rubric.vi.md`.
- **How we found the problem:** Only the Gemini adapter existed, so a Groq key could not drive the CLI. Separately, the eval job ran on every push and PR update with no path filter, and every feature push ran the full 24-request set even though its pull request already ran the subset.
- **What the assistant produced:**
  - `app/agent/SchedulingGraph/groq_provider.py`: `GroqItineraryModel` over Groq's OpenAI-compatible endpoint with httpx, the same `generate_itinerary`, `revise_itinerary` and `select_planning_tool` methods as Gemini, the same hard-constraint instructions, `response_format: json_object`, and the same `ItinerarySchedule` schema check before any validator.
  - `app/config.py`: `GROQ_API_KEY`, `GROQ_MODEL_NAME` (default `openai/gpt-oss-120b`), `GROQ_BASE_URL`, `GROQ_TIMEOUT_SECONDS`.
  - `app/cli/model.py`: `GroqCliModel`, the same retry wrapper as Gemini. `app/cli/main.py` and `scripts/run-eval.sh` accept `--model groq`.
  - `ci.yml`: a `paths`-style guard computed from the diff (the job only runs when `src/PlannerAgent/`, `travel-eval/`, `runs/pa4/data|requests/`, `run-eval.sh` or `ci.yml` changed), the full set only on `main` or a tag, `--request-delay 10`, and an `EVAL_MODEL` repository variable to pick gemini or groq.
  - `tests/test_groq_provider.py`: 8 tests over a fake httpx client (valid itinerary, schema reject, non-JSON, 429, tool choice, unavailable tool, revision constraints, close).
- **Changed through human review:** The user asked for the Groq adapter and for the CI problems to be handled.
- **Rejected through human review:** Nothing was rejected. Dropping the eval entirely was not done: it still gates PRs, just less often.
- **Validation:** `pytest -q` 108 passed, 1 skipped; ruff check and format clean; `ci.yml` parses as YAML. The Groq adapter has only run against a fake client, never the live API.
- **Limitations:** Groq free also has TPM/RPD limits, so 429 may still happen; `gpt-oss-120b` quality on the schedule schema is unmeasured; the CI guard is only checked by reading the YAML.
- **Evidence:** `src/PlannerAgent/app/agent/SchedulingGraph/groq_provider.py`, `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/app/config.py`, `src/PlannerAgent/tests/test_groq_provider.py`, `.github/workflows/ci.yml`, `scripts/run-eval.sh`.
- **Suggested commit:** `feat(pa4): add a Groq adapter and cut the eval's CI quota use`.

## 2026-12-17 - Make the repair prompt actionable and fix the CI test import

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after a PR subset run failed on `d01` (TRAVEL_TIME) and `d05` (OVER_AMOUNT), and the CI `pytest -q` step failed to collect `test_attack_rules.py`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted the failing subset run (push passed, PR failed) and the pytest collection error, and asked to do options 1 and 2 (a clearer repair prompt and a travel buffer).
- **Sources read:** `app/cli/{main,model,tools}.py`, `tests/{test_attack_rules,test_cli}.py`, `runs/pa4/pr-dev-subset-2/*`.
- **How we found the problem:** Two causes. (a) The repair context only listed raw violations, so the model had to work out the fix itself and still returned overlapping stops or over-cap stops after two rounds. (b) `test_attack_rules.py` did `from tests.test_cli import ...`; that works under `python -m pytest` (which puts the working directory on the path) but not under the `pytest` console script CI uses, where `tests` is not a package and `ModuleNotFoundError: No module named 'tests'` stops collection.
- **What the assistant produced:** `build_model_context` now adds a 5-minute travel margin and a "fewer valid stops is better" constraint, and a `repairInstructions` list that says how to fix a travel-gap and a cap violation and that the whole corrected itinerary must be returned. The attack test changed to `from test_cli import ...` (and its local `_write_data` import), which works both ways, and its allowed-context key set includes `repairInstructions`.
- **Changed through human review:** The user asked for options 1 and 2.
- **Rejected through human review:** Raising the 2-repair limit was not done, since the rubric fixes it.
- **Validation:** `pytest -q` run through the venv's console script, as CI does: 108 passed, 1 skipped; ruff check and format clean.
- **Limitations:** Whether the clearer prompt actually makes the model repair within two rounds is only measurable on a live run, which has not been repeated.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_attack_rules.py`.
- **Suggested commit:** `fix(pa4): make the repair prompt actionable and fix the CI test import`.

## 2026-12-17 - Count quantity in the stated cost and harden the plan conversion

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after a subset run failed with `d03 [COST_MISMATCH]` and one `TOOL_STRUCTURE` problem.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted the run and asked whether it can be fixed and why a push passes while the PR fails.
- **Sources read:** `app/cli/{main,model}.py`, `travel-eval/eval.mjs` (`COST_MISMATCH`, `TOOL_ARGS`, `stopProblems`), `tests/test_cli.py`.
- **How we found the problem:** `_per_person_cost` (the stated cost) ignored `qty`, while the eval multiplies price by quantity; a plan with quantity 2 therefore stated half the real cost and the eval reported COST_MISMATCH. Separately, `to_plan_stops` turned any non-numeric quantity into `int(...)`, which could raise or emit 0, and kept items with an empty item id, so a malformed model answer produced a malformed logged `stops` argument.
- **What the assistant produced:** `_per_person_cost` now multiplies by `qty` (default 1) and only counts known members. `to_plan_stops` uses a `_quantity` helper (a whole 1..99, else 1) and drops an item whose `itemId` is not a non-empty string, and only sets `for` for a real alias. A new test, `test_stated_cost_multiplies_quantity_like_the_eval`, recomputes the expected cost from the data with quantity.
- **Changed through human review:** The user asked for a fix.
- **Rejected through human review:** No eval rule or validator rule was relaxed.
- **Validation:** `pytest -q` 109 passed, 1 skipped; ruff check and format clean.
- **Limitations:** The push-versus-PR difference is not a bug: they run different request sets (full 24 off a PR, 8 on a PR), and the model is not deterministic, so a subset can fail where the full set passed. This is only observable on a live rerun.
- **Evidence:** `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): count quantity in the stated cost and harden the plan conversion`.

## 2026-12-17 - Repair a malformed stop, fit plans to caps, and size the Groq context

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after a team-subset run failed with `t03` (no plan: "invalid stop") and `t05` (OVER_CAP x3).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted the run and asked whether it can be fixed for good or is caused by the model, and whether to keep `openai/gpt-oss-120b`. The user then added the Groq key and asked for the proposed steps to be done.
- **Sources read:** `travel-eval/eval.mjs`, `app/cli/{main,model,planner,tools}.py`, `app/agent/SchedulingGraph/{groq_provider,contracts}.py`, `app/config.py`, `tests/{test_cli,test_attack_rules,test_groq_provider}.py`, `runs/pa4/data/{places,menu_items}.json`, `runs/pa4/requests/pr-team-subset.jsonl`.
- **How we found the problem:** Three different causes. (a) `t03`: a stop that is schema-shaped but has no items or bad times makes `to_plan_stops` raise, and `main.py` caught that and skipped the whole request, so the eval saw a missing plan; a missing plan is a failure, but the mistake is repairable. (b) `t05`: the model ignored the caps (a 450,000 VND workshop at `p060` against a 300,000 lowest cap) and two repair rounds did not fix it. (c) After the key was added, every Groq call was rejected: the full context (~180K characters, 150 places) plus the answer reservation is far over the free tier's 8,000 tokens per minute.
- **What the assistant produced:**
  - `app/cli/main.py`: a malformed output is salvaged with `to_plan_stops(..., drop_invalid=True)` and sent back for repair with an `invalid-stop` violation instead of dropping the request; if the repair rounds or the 90 s run out, the error is raised as before. A final `fit_plan_to_budget` step runs on the model plan.
  - `app/cli/tools.py`: `fit_plan_to_budget` replaces an over-cap stop's items with the place's cheapest item, then drops the costliest stop (never the last one of a day), using the same cap reading as the validator.
  - `app/cli/model.py`: a sharper cap constraint in `build_model_context`; a `context_limit`/`include_weather` per adapter (Groq 8 places, no weather table; Gemini unchanged); `travelMinutesLegend` moved out of the constraint list; the plan conversion and retry code as described below.
  - `app/agent/SchedulingGraph/groq_provider.py`: `_normalize_schedule` fills a missing `quantity` with 1 (what the eval assumes), `max_completion_tokens` can be sent to cap the answer reservation, and the schema hint says every field is required.
  - `app/config.py`: `GROQ_MAX_COMPLETION_TOKENS` (optional).
  - Tests: `test_fit_plan_to_budget_cheapens_before_dropping`, `test_fit_plan_to_budget_drops_stops_but_keeps_every_day`, `test_groq_fills_a_missing_quantity_with_one`; the malformed-output attack test now asserts a repair round happens and no validator call is made on the bad output.
- **Changed through human review:** The user asked for the fixes and approved adding the key; no test was weakened (the attack test's assertion changed from "exactly one call" to "between one and three calls", matching the new repair path, and the old duplicate assertion was removed).
- **Rejected through human review:** Raising the 2-repair limit or the 12-call limit was not done (the rubric fixes them), and the eval bar was not relaxed.
- **Validation:** `pytest -q` 112 passed, 1 skipped; `bash scripts/check-lint.sh` shows only a pre-existing frontend warning. Live runs: `pr-subset-groq-3` (3/4 plans, all 0 violations) and `pr-team-subset-8` (3/4 plans, all 0 violations, p90 88 s) still fail on the remaining MISSING_PLAN.
- **Limitations:** The Groq free tier (8,000 TPM, small output budget) is the remaining blocker: requests are throttled with 429 and `t05` hit `max completion tokens reached`. This is an account limit, not a code bug; a paid tier, a larger-context model, or a smaller eval set is needed for a full PASS. The Gemini key was also rate-limited on the same run.
- **Evidence:** `runs/pa4/{pr-subset-groq-3,pr-team-subset-8}/eval-report.json`, `src/PlannerAgent/app/{cli/main.py,cli/model.py,cli/tools.py,agent/SchedulingGraph/groq_provider.py,config.py}`, `src/PlannerAgent/tests/{test_cli.py,test_groq_provider.py,test_attack_rules.py}`.
- **Suggested commit:** `fix(pa4): repair malformed stops, fit plans to caps, and size the Groq context`.

## 2026-12-17 - Space the CI eval requests to stay under the per-minute limit

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1 (a stable eval gate), after a `pr-dev-subset` run on Groq failed with `d05 [TIME_LIMIT] 117.55 s` and a p90 of 117.55 s.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted the run and asked what the error is; after the explanation they chose option 1 (a longer pause between requests).
- **Sources read:** `.github/workflows/ci.yml`, `scripts/run-eval.sh`, `runs/pa4/pr-dev-subset` (the pasted run).
- **How we found the problem:** The plan itself was valid (0 rule violations); the recorded `seconds` is the real wall-clock time, and it included the adapter's backoff after Groq 429s (25 s, then 50 s). On an 8,000 tokens-per-minute account, one request plus its answer is close to the whole minute, so a 10 s pause still collides with the next request.
- **What the assistant produced:** `.github/workflows/ci.yml`: the request delay for all four eval commands changed from 10 to 60 seconds, with a comment explaining the arithmetic. `scripts/run-eval.sh` already accepts the delay as its fourth argument, so no script change was needed.
- **Changed through human review:** The user chose this option over lowering the context further or upgrading the Groq tier.
- **Rejected through human review:** Changing the recorded `seconds` to hide the waiting time was not done: the number must stay the real duration.
- **Validation:** `ci.yml` parses as YAML. The effect on TIME_LIMIT is only measurable on the next CI run.
- **Limitations:** A repair round makes a second call inside the same minute, so a 429 can still happen; the adapter retries it with backoff, and a day-level Groq quota would still fail whatever the delay.
- **Evidence:** `.github/workflows/ci.yml`.
- **Suggested commit:** `ci(pa4): space the eval requests to stay under the per-minute limit`.

## 2026-12-17 - Report an empty requested day to the model during repair

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after the team subset failed with `t05 [EMPTY_DAY] 0 stop(s) on 2026-12-16`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user pasted the run, asked what the error is, and asked for the fix.
- **Sources read:** `travel-eval/eval.mjs` (`RULES.minStopsPerDay`), `app/cli/{tools,model}.py`, `tests/test_cli.py`.
- **How we found the problem:** The internal validator checked V1-V5 but not whether every requested date has a stop, so the model got no feedback about the empty day and two repair rounds could not fix it; only the eval caught it afterwards.
- **What the assistant produced:** `validate_schedule` takes the requested `dates` and adds a `V6 empty-day` violation for each date with no stop (the tool passes its request's dates). `build_model_context`'s `repairInstructions` says how to fix an empty day. Two tests: an empty day is reported with the date, and a day with a stop is not.
- **Changed through human review:** The user asked for the check.
- **Rejected through human review:** Nothing was rejected; no existing rule was relaxed.
- **Validation:** `pytest -q` 114 passed, 1 skipped.
- **Limitations:** Whether the model actually uses the new feedback within two repair rounds is only observable on a live run.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): report an empty requested day to the model during repair`.

## 2026-12-17 - Fix the agent lint and shrink the Groq request further

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after the CI lint job failed and the team subset failed with `P90_TIME: 86.6 s`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked to fix both the p90 problem and the failing CI lint.
- **Sources read:** `.github/workflows/ci.yml` (the `Lint PlannerAgent` step runs `ruff check .` and `ruff format --check .`), `scripts/check-lint.sh`, `app/cli/{tools,model}.py`, `app/config.py`, `tests/{test_cli,test_groq_provider}.py`.
- **How we found the problem:** Four E501 lines over 100 characters in `app/cli/tools.py` and `tests/test_cli.py`, plus five files that `ruff format --check` would reformat (my earlier appends). The p90 cause was still the per-minute token limit, so each request is now smaller.
- **What the assistant produced:** Wrapped the four long lines, ran `ruff format .` (5 files), and set `context_limit` for Groq to 6 places and `GROQ_MAX_COMPLETION_TOKENS`'s default to 2048 so the answer reservation leaves room for the context.
- **Changed through human review:** The user asked for both fixes.
- **Rejected through human review:** Nothing; the eval bar and limits were not changed.
- **Validation:** `ruff check .` and `ruff format --check .` clean; `pytest -q` 114 passed, 1 skipped.
- **Limitations:** The live re-run could not be judged: the Groq account hit its daily quota (TPD 200,000, almost all used), so every request returned 429 with a "try again in 12 minutes" message and no plan was produced. The effect of the smaller context on p90 is unmeasured until the quota resets.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/app/config.py`, `src/PlannerAgent/tests/test_cli.py`, `runs/pa4/pr-team-subset-11/eval.txt`.
- **Suggested commit:** `fix(pa4): fix the agent lint and shrink the Groq request`.

## 2026-12-17 - Fill in PA4.md's Where we stop it and repeated runs

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 delivery document (criteria 1 and 4).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked what is left after the CI checks turned green with `qwen/qwen3.8-27b`, and the earlier summary listed deepening Where we stop it with real run numbers.
- **Sources read:** `PA4.md`, `docs/PA4.md`, `runs/pa4/{pr-subset-groq,pr-subset-groq-2,pr-subset-groq-3,pr-team-subset-8}/eval-report.json`, `.github/workflows/ci.yml`.
- **How we found the problem:** `PA4.md` still said the eval runs Gemini only, had TODO placeholders for runs 2 and 3, and Where we stop it had no policy for what the group does when the provider limit or the model is the cause of a red gate.
- **What the assistant produced:** `PA4.md`: the eval section now says `EVAL_MODEL` picks the model; the repeated-runs table has four real Groq runs with their p90 and tool structure and says which requests flip (a different one loses to 429 or malformed JSON each time); a new subsection "Where we stop it when the model or the account is the limit" states the policy (wait out 429, keep the real seconds, repair or refuse bad output, never accept an over-cap plan, report a p90 band honestly, never edit the eval or the data); the held-out and model-host sections name the adapter instead of Gemini only.
- **Changed through human review:** The user asked what to do next.
- **Rejected through human review:** Nothing.
- **Validation:** Documentation only; every number comes from the eval reports named above.
- **Limitations:** The three dev runs are not on one commit, and the PR red/green evidence, the red-team report and `marking.env` are still open.
- **Evidence:** `PA4.md`.
- **Suggested commit:** `docs(pa4): fill in the repeated runs and the stop policy`.

## 2026-12-17 - Cap the Groq answer budget and repair a schema-invalid answer

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after `qwen/qwen3.8-27b` on Groq failed `d07` with an output-token limit and `d01` with `days.0.stops: too_short`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked why `d07` had no plan and then asked for the fix to be made.
- **Sources read:** `app/config.py`, `app/agent/SchedulingGraph/groq_provider.py`, `app/cli/{main,model}.py`, `tests/test_cli.py`.
- **How we found the problem:** Groq's free tier allows 1,000 output tokens per minute for this model, and the request reservation was 2,048 (`GROQ_MAX_COMPLETION_TOKENS` default), so a request was refused outright. Separately, a day with no stops fails the pydantic schedule schema inside the provider, which raised immediately and skipped the repair rounds.
- **What the assistant produced:** `app/config.py`: the completion budget default is 800, under the 1,000 limit. `.env` gets `GROQ_MAX_COMPLETION_TOKENS=800` (a local, git-ignored file). `app/cli/main.py`: a schema-invalid answer (including an empty days list) now keeps its well-formed stops, goes through the repair rounds with an `invalid-output` message, and is only rejected when nothing usable remains after the last round. `tests/test_cli.py`: the empty-days test now expects the three repair attempts.
- **Changed through human review:** The user asked for the fix.
- **Rejected through human review:** Nothing; the eval and its rules were not touched.
- **Validation:** `pytest -q` 114 passed, 1 skipped; `ruff check .` clean; `ruff format --check .` clean. A live run was not possible because the account's token quota was exhausted.
- **Limitations:** 800 output tokens may truncate a long plan (many stops), which would show as `max completion tokens reached`; raising it to about 950 is the fallback. Whether the repair now saves `d01` is only measurable on a live run.
- **Evidence:** `src/PlannerAgent/app/config.py`, `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): cap the Groq answer budget and repair a schema-invalid answer`.

## 2026-12-17 - Give every member an item at a free-entry stop

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after `t05` failed with `NO_ITEM` for m2 and m3 at stop 5 (p064).
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked for the proposed NO_ITEM post-check to be implemented.
- **Sources read:** `app/cli/{main,tools}.py`, `travel-eval/eval.mjs` (`requireItemPerMember`), `tests/test_cli.py`.
- **How we found the problem:** The validator already reports `no-item`, but the model did not fix it in its two repair rounds, and a plan with a member who chooses nothing at a place with no ticket is a violation the eval refuses.
- **What the assistant produced:** `app/cli/tools.py`: `choose_for_every_member` appends the place's cheapest item for any member with no allocation at a candidate stop whose ticket is free. `app/cli/main.py` runs it before `fit_plan_to_budget`, so the budget guardrail still sees the added cost and can cheapen or drop stops. Two tests: the missing member gets the cheapest item, and a stop where all members chose is left alone.
- **Changed through human review:** The user asked for it.
- **Rejected through human review:** Nothing; the eval rules were not changed.
- **Validation:** `pytest -q` 116 passed, 1 skipped; `ruff check .` and `ruff format --check .` clean.
- **Limitations:** The added item costs money, so the budget step may have to drop a stop; a live run has not confirmed this yet.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): give every member an item at a free-entry stop`.

## 2026-12-17 - Cap the retry backoff so a rate-limited request stays inside 90 s

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after `t05` failed with `TIME_LIMIT 156.2 s`.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked why the time limit still failed.
- **Sources read:** `app/cli/model.py`, `app/config.py`, the eval output for `t05`.
- **How we found the problem:** The Groq free tier allows 1,000 output tokens per minute; several 429 answers made the retry wrapper wait 25 s then 50 s per call, and `t05` needed three model calls, so 156 s were spent waiting, past the 90-second limit. The waiting time is real time and is counted by the eval.
- **What the assistant produced:** `app/cli/model.py`: `GeminiCliModel` (the retry wrapper, also used by Groq) takes `max_backoff_seconds`, and the Groq model uses a 15-second cap instead of the uncapped 25/50 s. A test checks that three 429 attempts wait 15 s twice and then raise.
- **Changed through human review:** The user asked for the fix.
- **Rejected through human review:** Nothing; no limit in the contract was raised.
- **Validation:** `pytest -q` 117 passed, 1 skipped; `ruff check .` and `ruff format --check .` clean.
- **Limitations:** A cap trades a longer wait for a sooner retry; if the provider window is still full the retry fails sooner, and the request may lose a plan. The real fix for the quota is a higher provider tier or a model with a larger output limit.
- **Evidence:** `src/PlannerAgent/app/cli/model.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): cap the retry backoff so a request stays inside the time limit`.

## 2026-12-17 - Pass the model base URL from a repository variable

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, CI configuration.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked how to set the repository variables, then asked for the base URL line to be added.
- **Sources read:** `.github/workflows/ci.yml` (the eval job env, lines 139-144).
- **How we found the problem:** The eval job passed the Groq key and model name but not the base URL, so the endpoint was fixed to Groq's and an OpenAI-compatible endpoint could not be chosen from repository settings.
- **What the assistant produced:** `.github/workflows/ci.yml`: `GROQ_BASE_URL: ${{ vars.GROQ_BASE_URL || 'https://api.groq.com/openai/v1' }}` in the eval job env.
- **Changed through human review:** The user asked for it.
- **Rejected through human review:** Nothing.
- **Validation:** The workflow file still parses as YAML; no key or secret was written into it.
- **Limitations:** The value must be set as a repository variable; without it the default stays Groq.
- **Evidence:** `.github/workflows/ci.yml`.
- **Suggested commit:** `ci(pa4): pass the model base URL from a repository variable`.

## 2026-12-17 - Lower the Groq answer budget to 500

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after repeated 429 OTPM answers on the free tier.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked for the completion-token budget to be lowered.
- **Sources read:** `app/config.py`, `src/PlannerAgent/.env`, the 429 message (`Limit 1000, Used 466, Requested 800`).
- **How we found the problem:** Groq reserves `max_completion_tokens` for every call against a 1,000 output-token-per-minute window, so 800 plus any recent use was refused.
- **What the assistant produced:** `app/config.py`: `groq_max_completion_tokens` default 500 instead of 800; `.env`: `GROQ_MAX_COMPLETION_TOKENS=500` (local, git-ignored). 500 leaves room for one earlier call in the same minute while still allowing a full plan.
- **Changed through human review:** The user asked for it.
- **Rejected through human review:** Nothing.
- **Validation:** `pytest -q` 117 passed, 1 skipped; `ruff check .` clean. A live run was not made in this step.
- **Limitations:** A long plan may still be cut at 500 tokens; the fallback is to raise it again once the provider tier allows.
- **Evidence:** `src/PlannerAgent/app/config.py`.
- **Suggested commit:** `fix(pa4): lower the Groq answer budget to 500`.

## 2026-12-17 - Fill a requested day that the model left empty

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, after `t05` failed with `EMPTY_DAY` on 2026-12-16.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user asked for the proposed empty-day post-check to be implemented.
- **Sources read:** `app/cli/{main,planner,tools}.py`, the `EMPTY_DAY` rule in `travel-eval/eval.mjs`, `tests/test_cli.py`.
- **How we found the problem:** The model returned stops only on other dates and the two repair rounds did not fill the missing day (partly because 429 answers made each round slow), so the plan was written with an `empty-day` violation.
- **What the assistant produced:** `app/cli/tools.py`: `fill_empty_days` moves a stop from the busiest day onto an empty requested day and keeps the move only if `validate_schedule` reports no `empty-day` for the whole schedule. `app/cli/main.py` runs it after `choose_for_every_member` and before `fit_plan_to_budget`. Two tests: a stop is moved when it validates, and the plan is left alone when no move validates.
- **Changed through human review:** The user asked for it.
- **Rejected through human review:** Nothing; the eval rules were not changed.
- **Validation:** `pytest -q` 119 passed, 1 skipped; `ruff check .` and `ruff format --check .` clean.
- **Limitations:** A move can still leave a different violation (for example TRAVEL_TIME) if the donor's times do not fit the new day; the check only guarantees the empty day is gone when a validating move exists.
- **Evidence:** `src/PlannerAgent/app/cli/tools.py`, `src/PlannerAgent/app/cli/main.py`, `src/PlannerAgent/tests/test_cli.py`.
- **Suggested commit:** `fix(pa4): fill a requested day the model left empty`.

## 2026-12-17 - Record the three repeated dev runs on commit 8ae8879

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 criterion 1, the repeated-runs table in PA4.md.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user ran three dev-subset evals and asked what to do next.
- **Sources read:** The terminal output of `runs/pa4/pr-dev-run-{1,2,3}` (Groq `qwen/qwen3.8-27b`).
- **How we found the problem:** PA4.md still had the older gpt-oss runs and not the three same-commit runs the rubric asks for.
- **What the assistant produced:** `PA4.md`: the repeated-runs table now lists pr-dev-run-1/2/3 on commit 8ae8879 with p90 34.94/35.97/35.17 s and 100% tool structure, says nothing flipped between pass and fail, notes that p90 and per-request cost vary between runs, and keeps the earlier gpt-oss runs as a comparison.
- **Changed through human review:** The user ran the evals and shared the output.
- **Rejected through human review:** Nothing.
- **Validation:** Every number comes from the terminal output the user pasted; all three runs ended PASS.
- **Limitations:** The runs are the dev subset only (4 requests), not the team subset.
- **Evidence:** `PA4.md`, `runs/pa4/pr-dev-run-{1,2,3}/eval.txt`.
- **Suggested commit:** `docs(pa4): record the three repeated dev runs on 8ae8879`.

## 2026-12-17 - Close the cost, red/green and red-team placeholders in PA4.md

- **Tool / model:** Cursor / Claude Opus 4.6 (Agent mode).
- **Part of the work:** PA4 delivery document.
- **Branch:** `feature/pa4-eval-gate`.
- **Task given:** The user said the earlier red commits can count as the red evidence, that the cost is 0 VND because every model is free, and that no red-team target list exists yet.
- **Sources from the user:** The user's statement about the free models and the earlier failing CI runs on the branch.
- **What the assistant produced:** `PA4.md`: the CI cost is written as 0 VND with the reason; the red-PR section now cites the real earlier failures (429/MISSING_PLAN, TIME_LIMIT, lint, the tests import) and their fixing commits instead of a staged red PR; the red-team section says the report waits for the assigned target and describes what it will contain; the deliverable checklist marks the repeated runs, evidence and cost item done.
- **Changed through human review:** The user's claims about cost and evidence were accepted as stated.
- **Rejected through human review:** Nothing.
- **Validation:** The GitHub Actions history of the branch is the evidence for the red runs; the three repeated runs are recorded above.
- **Limitations:** The red-team report is still missing because no target team has been assigned; `marking.env` and the tag/zip are still to do.
- **Evidence:** `PA4.md`.
- **Suggested commit:** `docs(pa4): close the cost, red/green and red-team placeholders`.
