# F7 — Manual itinerary planning implementation plan

Status: **proposal for review; not implemented**. Do not run migrations, deploy, commit code or push without approval.

Canonical sources:

| Kind | File |
| --- | --- |
| F7 spec | `docs/Specs/feature-7-manual-planning.md` |
| F7 contracts | `docs/contract/feature-7/README.md` and the four endpoint files |
| Architecture | `docs/ARCHITECTURE.md` |
| Repository rules | `AGENTS.md` |
| Vietnamese reading copy | `knowledge/implementation/feature-7-manual-planning-implementation-plan.vi.md` |

## 1. Scope

Do:

- Add `POST /schedules/manual-drafts`: create a planning session with origin `manual` and an empty private draft bound to the selected group. No model call.
- Keep the three existing draft/save endpoints; add 409 handling on the frontend.
- Add contract tests for the new cases: unconfigured group, revision conflict, idempotent Save, draft hidden from other members.
- Record events needed for the later manual-vs-agent measurement (PA5 criterion 4), but **do not** run the ten-request experiment in this code task.

Do not:

- Change V1-V5, the validator or final Save.
- Add a framework, database or dependency.
- Run migrations or deploy.
- Implement F8/F9 (post-Save collaboration / "editing together" in the brief); that is a different feature.
- Edit or weaken tests to make checks green.

## 2. Current repository state

| Area | Observation | Consequence |
| --- | --- | --- |
| Draft store | `IScheduleDraftStore` has `ReadAsync`, `CreateAsync(runId, days)` and `UpdateAsync(expectedRevision)`. `ScheduleDraftStore` already appends a revision and returns 409 `revision-conflict` / `draft-already-saved`. | Reuse `UpdateAsync`. `CreateAsync` needs a run ID, so manual mode needs a separate create method; do not change its existing signature. |
| Save | `SchedulesController.Save` has CSRF, canonical UUID `Idempotency-Key`, 409/422 mappings; `ScheduleSave` runs V1-V5. | Keep as is. Manual mode uses the same Save and validator. |
| Group budget | F2/F3 has group membership and caps; F7 requires 422 before a draft is created. | Read through the existing service; do not compute money in the controller. |
| Frontend | The Review page calls draft/save. | Add a 409 message ("schedule changed, reload it") and refetch; never silently keep the stale copy. |
| Tests | Contract tests use `WebApplicationFactory` with fake auth/catalog. | Add HTTP contract tests with the existing host; do not alter older tests. |
| Schema | Support for origin `manual`, `runId=null` and group-bound draft has not been verified. | Review the schema first. If a migration is needed, request approval separately; do not run it. |

## 3. Decisions to settle before coding

1. Add `CreateManualAsync(accountId, sessionId, groupId, dates, hours, startingPoint)` instead of reusing `CreateAsync(runId, days)`.
2. Store `dates`, `hours` and `startingPoint` in the planning session context and keep `days=[]` in the draft, unless review decides otherwise.
3. On a 409, show a message and a reload button rather than silently refetching and discarding the user's edits.
4. Confirm the current schema allows `runId=null` with origin `manual`. If not, stop and request a migration review.
5. Settle the `POST /schedules/manual-drafts` body; it is still marked as a proposal in the contract.

## 4. Implementation steps, in order

### Step 1 — Contract tests first (red)

In `tests/AITravelPlanner.ContractTests/`, using the existing host pattern:

- Configured group: 201, `creationMode=manual`, `runId=null`, `days=[]`.
- Group missing total or cap: 422, no session/draft row.
- Caller outside the group: 404.
- Two PUTs with the same expectedRevision: 200 plus 409.
- Repeated Save with the same Idempotency-Key: 201 plus 200, one schedule.
- Second member GETs the draft: 404.

Run `bash scripts/check-tests.sh` to see the new tests fail before adding code. Do not edit older tests.

### Step 2 — Application and infrastructure

- Add the manual draft create method to `IScheduleDraftStore` and `ScheduleDraftStore`, using the same transaction pattern as `CreateAsync` but without reading an `AgentRun`.
- Check session ownership and group membership.
- Fail closed: unconfigured group returns `422 budget-not-configured` and rolls back with no session/draft row.
- Call no model and create no confirmation.

### Step 3 — Controller

- Expose `schedules/manual-drafts` with CSRF, strict JSON, a closed schema and a 262144-byte body limit; return 201 as the contract states.
- Use a dedicated DTO and validate external input; keep business logic in the service/store.

### Step 4 — Frontend

- Add a Manual option on the group page that calls the create endpoint and opens the Review page.
- On PUT/Save 409, show a clear message, refetch and let the user reapply edits; never silently overwrite.
- Keep event records (request opened, Save, errors) for the later PA5 wall-time measurement.

### Step 5 — Checks and handoff

- Run, in order: `bash scripts/check-lint.sh`, `bash scripts/check-format.sh`, `bash scripts/check-types.sh`, `bash scripts/check-tests.sh`.
- Update the AI log with commits, Changed/Rejected entries and the real check results.
- Do not commit, push, open a PR, run a migration or deploy until approval.

## 5. Definition of done

- Every case in `docs/contract/feature-7/` has a running contract test.
- A manual draft creates no agent run and no model call.
- An unconfigured group is rejected before any row is created.
- Two edits from the same revision never silently lose a write.
- Save still uses V1-V5 and idempotency; the private draft is not visible to other members.
- Repository checks pass for real, with no suppressed warnings or weakened assertions.
