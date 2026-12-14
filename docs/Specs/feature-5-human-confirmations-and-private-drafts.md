# F5 - Human confirmations, private drafts and Save

Status: normative for implementation · Owner: Nhan · Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let the planning owner confirm places and review/edit the draft before Save, sharing a schedule only after final backend validation and successful commit.

## Normative R3 behavior

R3 requires both human gates:

1. The owner confirms the retained/pinned candidate set before any schedule is
   generated.
2. The owner reviews/edits the private schedule and chooses Save only after the
   final backend F6 validator accepts it.

Candidate confirmation, draft update, preview, `validate_plan`, red warnings,
and advisory cost results do not share or publish a schedule. The only
publication path is successful F6 Save. Direct requests are not exempt from
ownership, membership, revision, confirmation, or pin/removal checks.

## Out of scope

Model execution/scoring owned by F4, a second validator or publish endpoint, group voting/merging/leader approval, manual creation from scratch (F7), or collaboration before first Save.

## Flow

Happy path:

1. The owner selects a suitable active group with a configured total and member caps, then starts an agent run and reviews 8-12 proposed places. A solo plan uses a one-member group, which may be reused for later plans.
2. The owner removes/pins places and confirms the selection once.
3. F4 produces a usable draft from the confirmed set and its saved menu snapshot, then binds one schedule ID/revision. Confirmation filters the snapshot to `selectedPlaceIds`; it does not call `get_menu` again.
4. The owner reviews times, items and backend-computed per-person spending.
5. The owner privately persists reviewed edits with Update draft.
6. The owner chooses Save to group; F6 validates final content and commits before the group can see it.

## Contract

Detailed contracts are deferred until database and feature review is complete.
The former draft contract files were removed during documentation cleanup; this
does not waive existing feature behavior or modify the approved PA2 contract.

Planned operations to specify later:

- POST /agent/runs/{runId}/candidate-confirmations
- GET /schedules/{scheduleId}/draft
- PUT /schedules/{scheduleId}/draft
- POST /schedules/{scheduleId}/save

## Data

Private draft storage holds the schedule/run association, owner, required bound group,
revision, schedule JSON and explicit owner pin-removal acknowledgments. Preserve
original confirmed/pinned sets, confirmation time and execution warnings as history;
manual acknowledgment does not rewrite agent evidence. Use one run-to-schedule
identity, separate private content from F6 validated saved rows, and tie advisory
cost/validation output to its revision. Only current server data authorizes Save;
group aggregates and diagnostic links must not reveal never-saved content.

The candidate proposal and its retrieved menu snapshot remain private run state
through candidate confirmation and schedule generation. Graph 2 uses only menu
entries whose place IDs are in the confirmed selection; it does not retrieve the
menus again. F6 still validates the final schedule against current catalog data
at Save.

In the Graph 1 delivery, candidate confirmation only saves the selection and
returns a confirmation response; it does not start Graph 2. Starting Graph 2 and
returning a schedule remain future integration work.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| Unconfirmed candidates or impossible pins | Confirm/reselect or start a new run | No generation before gate 1; never silently drop pins |
| Nonowner or lost group membership | Unavailable/permission denied | No private content or unauthorized write |
| Stale content/revision | Reload and review | Conflict, preserve newer content and local edits |
| Invalid final schedule | Rule-specific correction | 422, keep private; no shared row/notification |
| Limit warning | Red historical warning | Review/edit allowed, never a validation bypass |
| Persistence failure | Safe failure/retry | Rollback, no partial publication |

Detailed request/response contracts and final error mappings are deferred. Existing behavioral requirements in this specification remain in force; do not invent conflicting semantics.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - No generation before confirmation

While awaiting candidate confirmation, refresh/read does not create a schedule. Empty/duplicate selection or pins outside selection return 400 and leave generation unstarted; confirming one valid retained candidate may continue.

### AC2 - Pins and removals are honored

If the owner pins A, retains B and removes C, an accepted generated draft contains A and excludes C. If A cannot be retained within allowed repair limits, report failure rather than silently remove it or publish; duplicate confirmation does not start another generation.

### AC3 - Initial draft is owner-only

A creates group draft D without Save: A can read it, but member B, a leader other than A and outsiders cannot through direct URLs or group lists. Denials return no draft content; leadership grants no exception.

### AC4 - Private updates and revision conflicts

A changes an end time from 10:00 to 10:15 at revision 1; reload shows 10:15/revision 2 and the group still cannot see it. Another write based on revision 1 returns 409 without replacing 10:15.

### AC5 - Manual unpin requires acknowledgment

With original pin A, canceling the removal dialog keeps A. Submitting content without A and without the exact acknowledgment is rejected without changing the draft; proper confirmation may persist the private edit while original pin history still records A.

### AC6 - Preview does not guarantee Save

After a valid preview, changed hours placing the stop outside opening make Save return 422/V2 and keep it private. Place/time/item/quantity edits after preview are revalidated rather than authorized by the old preview.

### AC7 - Retry deduplication, not draft merging

Concurrent identical valid owner Saves for one revision/body yield exactly one 201 and one 200, the same scheduleId and one shared schedule. Another owner saving another draft creates a separate plan, never overwrites or merges it.

### AC8 - Warnings do not bypass validation

A TIME_LIMIT draft with a 5-minute gap where 20 minutes is required cannot Save successfully. After the owner changes the gap to 30 minutes and all other checks pass, Save may succeed; warning history remains and edits/Save do not restart the model.

### AC9 - Unauthorized Save has no effects

A nonowner member saving A draft gets 403; no session gets 401. Neither creates a shared row/notification; a pre-commit storage failure also leaves no partially public plan or private-content leak.

## Constraints

Use existing layers and documented checks. Enforce lifecycle/ownership on the backend, not buttons alone. Unit/HTTP tests use controlled catalog/clocks/model/store data without production calls or secrets. Preserve immutable run warning/confirmation evidence and current-data final validation.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F4 | Owns run/candidate confirmation, pin/removal guarantees and shared 2-repair/12-tool/90-active-second limits. |
| F6 | Owns Save/V1-V5/atomic publication/exact-retry identity; no duplicate publish API. |
| F2/F3 | Authenticated owner, current bound-group membership/caps/total and CSRF/Origin. |
| F7/F8 | Shared origin-aware draft contracts; manual creation is separate, collaborative edits begin only after first Save. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Private Update draft; impossible pins fail/reselect in a new run; explicit owner unpin; editable limit drafts still need valid Save. |
| Selected access | Owner alone reads/edits/Saves initial draft. After Save, current members edit the F8 working copy; owner publishes through F6. Separate owners may share separate plans. |
| Integration review | F4 scheduleId/revision handoff and F6 lifecycle/exact-persisted-content guards plus detailed type mapping must be reconciled with their existing specs. |
| Open schemas | Origin discriminator and complete cost/validation/warning payloads and cross-feature error precedence need final review. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
