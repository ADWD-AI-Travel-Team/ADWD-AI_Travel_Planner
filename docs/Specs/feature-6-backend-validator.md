# Backend schedule validator and Save gate

Status: normative for implementation · Owner: team · Feature of: AI Travel Planner

## Goal

Before sharing a schedule, validate the complete schedule on the backend against rules V1–V5 and publish it only if every rule passes.

## Normative R2 and R3 behavior

- **R2:** model output must pass the F4 closed JSON schemas and run-reference
  checks before `validate_plan` receives it. F6 performs a separate final
  structural validation for Save and does not trust an older preview.
- **R3:** F6 is the authoritative publication gate. Save authenticates the
  owner, checks current membership and immutable bound context, revalidates the
  exact persisted revision against V1–V5, and changes visibility only after an
  atomic successful commit. Preview validity and agent warnings do not bypass
  Save. A final schedule edited after agent generation is always revalidated.

## Scope

### In

- Validate the final schedule submitted at Save, including edits made after the agent generated its draft.
- Apply the same backend validation to agent-generated and manually created schedules.
- Enforce session, schedule-owner, and group-membership permissions.
- Recalculate all costs from catalog prices in backend code.
- Return every detected violation with its V1–V5 rule identifier.
- Change a private draft to group-visible only after successful validation and an atomic save.

### Out

- Creating the schedule draft, gathering candidate places, or either user-confirmation screen.
- Agent prompts, tool calls, repair rounds, and model-output schema design before the final Save request.
- Group creation, membership, invitations, and budget editing.
- Collaborative edit conflict resolution and working-copy endpoints, defined in [F8](./feature-8-collaborative-schedule-editing.md).
- Editing a published schedule outside the F8 working-copy flow.
- Manual-mode interface details; manual mode must call the same Save endpoint and validator.

## Flow

1. The owner prepares an agent draft after candidate confirmation, or an F7 manual draft without agent confirmation. F5/F7 persist edits privately before Save. For an already-saved group schedule, members prepare an F8 working revision instead.
2. The owner reviews and submits the exact persisted current revision. Save is not an alternative draft-update operation.
3. The backend authenticates the owner, checks current membership in the bound group, and checks origin, confirmation, acknowledged pin removals and immutable planning context.
4. The backend captures the persisted content and a coherent trusted catalog/menu/hours/matrix/weather/budget/membership context for this schedule's bound group. It validates shape, contextual guards, eligibility and V1-V5 without model calls.
5. If validation fails, it returns safe issues without publishing or changing accepted draft/working content. An existing saved version remains visible.
6. Before commit, the backend verifies that content/revision, authorization and relevant trusted-data versions still match the validated snapshot. It atomically stores the validated version, code-computed costs, provenance and durable event intent.
7. First successful Save returns 201; later changed F8 revisions return 200. Exact successful retries return the recorded result without another publication or completion event.

## Business rules

### Validation rules

All time values are interpreted in the `Asia/Ho_Chi_Minh` time zone. Schedule intervals use local `HH:mm` values on their stated local date and are half-open: start time is included and end time is excluded.

| Rule | Backend check | Failure code |
| --- | --- | --- |
| **V1 — Place and item existence** | Every `placeId` identifies an active, published catalog place. Every selected `itemId` exists in that place's current menu or ticket list. An item belonging to a different place is invalid. | `unknown-place`, `unknown-item`, or `item-place-mismatch` |
| **V2 — Opening hours** | Each stop's complete half-open interval is covered by usable opening periods, including previous-day extended-hour carry-over; overlapping/touching periods may form continuous coverage, but a closed gap must never be bridged. Missing or unusable hours fail this rule. | `outside-opening-hours` or `opening-hours-unavailable` |
| **V3 — Travel time** | For every consecutive pair in the submitted, already validated chronological order on a day, the time from the previous stop's end to the next stop's start is at least the motorbike travel time in the backend matrix. Missing matrix data fails this rule; the validator must not guess. | `travel-gap-too-short` or `travel-time-unavailable` |
| **V4 — Spending limits** | Backend code calculates item prices times quantities for each member in the plan's bound group. Each member's total is within their own cap and the lowest cap among current group members; the sum of all members' totals is within the group total. A missing required cap or group total fails this rule. A solo plan uses a one-member group and is checked by the same rules. | `member-budget-exceeded`, `lowest-group-cap-exceeded`, `group-total-exceeded`, or `budget-not-configured` |
| **V5 — Outdoor rain** | For each outdoor stop, inspect every hourly forecast interval overlapping the stop. An hourly value at H covers [H,H+1 hour) in the normalized snapshot. A probability strictly greater than 60% fails. If an outdoor stop has no forecast coverage for its scheduled interval, it fails closed. Indoor stops are not rejected for rain. | `rain-risk-too-high` or `weather-unavailable` |

At a single stop, item allocations are personal: each `(travelerAlias, itemId,
quantity)` allocation contributes only to that traveler’s V4 total. Traveler
1 and traveler 2 may choose different menu items, such as Phở and Bún bò,
from the same place. The backend must not aggregate a member's selection into
a shared group item or copy one member's item choice to every member.

The backend returns all detected V1–V5 violations, ordered by rule identifier (V1 through V5), then by schedule order. Multiple violations may have the same rule identifier.
For V5, every forecast hour overlapping an outdoor stop must have a probability; a missing value for any overlapping hour fails closed.

### Save identity, lifecycle and context guards

- The Save operation remains the single publication path. Existing route identity is `POST /schedules/{scheduleId}/save`; detailed wire schemas, Problem types, headers and error precedence will be reconciled later, not redesigned in this spec pass.
- Authenticate before returning private data. Missing session is 401. A missing schedule is 404. A known schedule with an unauthorized Save caller is 403 with no content. Never return a private body with an error.
- Only the schedule owner can Save, including after F8 collaboration. The owner must still be a current member of the bound group.
- Origin and bound owner/group/dates/daily window/starting place are trusted persisted context, never retargeted by Save input.
- Compare current group membership with the membership context captured when the planning session started. A membership change after planning starts returns `409 planning-context-changed` before publication and requires the owner to review/restart the plan. Cap or total changes alone do not trigger this conflict; validate the schedule against the current cap/total and return the existing V4 `422` violations if the budget no longer passes.
- Agent-origin schedules require the recorded candidate confirmation, selected-place boundary and explicit acknowledgment for absent original pins. Manual origin has no fabricated confirmation/run and no agent shortlist requirement. This does not exempt it from final validation.
- Require the exact current persisted content/revision. Any supplied full body must match that revision under a documented structural comparison preserving array order and typed values; raw JSON whitespace/property order is not meaningful. Same revision with different content or missing lifecycle gates is 409. Private edits must be persisted through F5/F7 first; shared edits through F8.
- Complete Save needs 1-7 unique configured dates, exactly the bound dates, 1-12 stops/day, nonempty items, local HH:mm times with end > start on the same date, quantities 1-99 and distinct (itemId,memberId) allocations per stop. Different members may select different items at the same stop. Incomplete private forms are allowed by F7, not by Save.
- Validate the submitted stop order without silently sorting: times must be chronological, nonoverlapping and inside the bound daily window. Context/order failures reject Save as separate guards; they must not be mislabeled as new V1-V5 definitions. Detailed error mapping remains for contract review.
- Foreign member allocations and unknown properties, including forged prices/costs/budgets, are rejected with 400, never ignored. No request identity grants authorization.
- Reevaluate the shared F1 planning-eligibility predicate, not only public existence. Missing admission/menu, unknown indoor/outdoor classification, invalid menu, or restricted data cannot pass merely because a selected item exists. Never infer indoor/outdoor to make V5 pass. Keep existing V1-V5 codes where applicable; remaining eligibility/context reason mappings require joint contract review before implementation.
- Aggregate independently evaluable V1-V5 failures in rule/schedule order. An unknown place does not cause invented dependent hours/prices/weather errors; do not call unavailable facts valid either.
- First Save 201; exact saved retry 200; changed later F8 Save 200; stale/content/context conflict 409; V1-V5 failures 422. A missing required value in an available source fails closed; an unavailable source is 503. Unexpected application failure is safe 500. Detailed response contracts remain deferred.
- Exact saved retries are authorized first and return the stored validated result without revalidating it against newer catalog prices. They do not republish an older version over a newer saved version. A revision that was never successfully saved cannot use this retry path.

### Structural limits

- At most 7 days and 12 stops per day; every day and stop must contain at least one stop and item selection respectively.
- At most 256 KiB per request body.
- At most 12 validation attempts per schedule per minute. Excess requests return `429`; no schedule state changes.
- Exceeding 7 days or 12 stops/day is 422; missing/empty days/stops/items or malformed fields is 400; body size is 413 and the attempt limit is 429. No failure changes visibility.

### Visibility and events

- A never-saved private draft is visible only to its owner before Save. For a previously saved schedule, F8 working-copy endpoints expose the unsaved working revision only to current group members; ordinary group schedule views continue to show the last validated saved revision.
- No group-listing response or group notification may expose a never-saved draft before its first successful Save, or expose an F8 working revision as the saved schedule before the successful Save transaction commits.
- F6 defines no public event API. The persisted `saved` status is the source of truth. Any internal `ScheduleSaved` notification, if the application already supports one, may be emitted only after commit and must contain the schedule ID, group ID, revision, and save time—not the unsaved draft.

## Data

### Records used or changed

- `schedules`: existing draft ID, owner account ID, required bound group ID, current revision, status (`draft` or `saved`), saved revision, and saved timestamp.
- `schedule_days` and `schedule_stops`: local date, place ID, start/end local times, and stable ordering. Private/working content may already be persisted; only validated saved rows or the saved pointer advance after the Save transaction passes.
- `schedule_items`: item ID, member ID, and quantity. Never persist client-supplied prices or calculated totals as source data.
- Group membership, member caps, and group total are read from their authoritative records; Save does not modify them. The same group may be associated with multiple distinct schedules.
- Catalog place status, opening periods, menu/ticket prices, indoor/outdoor attribute, travel-time matrix, and forecast snapshot are read-only validator inputs.

### Invariants

- A failed schema check, authorization check, V1–V5 check, or required-data lookup never changes a draft to `saved`.
- A successful Save stores exactly the validated revision and computed cost breakdown in one transaction, replacing the visible saved revision only after commit.
- Ordinary group views show only committed saved content. F8 editors may separately read the shared unsaved working copy. Every saved schedule is visible only to members of its bound group.
- A failed Save of an F8 working revision leaves the previous saved revision visible and retains the working revision for correction.
- A group ID, member ID, user ID, price, budget, forecast, opening-hours value, or travel-time value supplied in the body never overrides trusted backend state.
- The selected items used for V4 are the same items checked by V1.
- One canonical catalog, matrix, weather and budget/membership snapshot feeds validation. Retain source versions, validated item unit prices and cost breakdown as evidence, not future pricing authority.
- Recheck authorization/revisions and relevant source generations at commit using concurrency control; changed inputs cause 409/retry, never publication based on a knowingly stale snapshot. The database design must choose the concrete coordination mechanism before implementation.
- A unique schedule ID and saved revision prevent duplicate publication on retry.

### Partial failure and concurrency

- If validation fails, keep the draft private and unchanged; return the rule-specific violations.
- If validation fails for an already-saved F8 schedule, preserve its prior group-visible revision and retain the working copy.
- If a required data source is unavailable, return `503`, preserve the private draft, and allow retry.
- If the database transaction fails before commit, roll back schedule rows and visibility changes.
- If commit succeeds but the response is lost, retrying the same saved revision returns `200` with the existing result.
- Concurrent Save requests for the same revision produce one saved schedule revision. A request observing that same committed revision returns `200`; a request with a stale revision returns `409`.
- If an F8 working revision changes while Save is validating, Save returns `409` and does not publish the older snapshot.
- F8 defines working-copy concurrency behavior. Its stale edits are not merged implicitly; the client reloads and the member explicitly reapplies changes before submitting a new revision.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | “Please sign in to save this schedule.” | Return `401`; do not load or change private schedule data. |
| Caller is not the owner or current group member | “You do not have permission to save this schedule.” | Return `403`; do not reveal draft contents. |
| Draft is missing or inaccessible | “This draft is unavailable.” | Return `404`; do not reveal whether another user owns it. |
| Malformed or empty schedule body | “The schedule format is invalid.” | Return `400`; do not run V1–V5 or change state. |
| Schedule exceeds body or structural limit | “This schedule is too large.” | Return `413` or `422` as defined above; no state change. |
| A V1–V5 rule fails | “Fix the listed schedule issues before saving.” | Return `422` with each violation's rule ID, code, path, and safe message. |
| Revision is stale | “This schedule changed. Reload it before saving.” | Return `409`; do not overwrite newer edits or publish a stale working copy. |
| Same saved revision is retried | No error | Return `200` with the existing saved schedule; do not publish a duplicate. |
| Validation data source is unavailable | “We cannot validate this schedule right now. Try again.” | Return `503`; preserve the draft and do not share it. |
| Too many Save attempts | “Please wait before trying to save again.” | Return `429`; preserve the draft. |
| Database failure before commit | “We could not save the schedule. Try again.” | Roll back; no schedule is shared. |

## Acceptance

### AC1 — Empty and malformed drafts are not published

Given a private draft with no days, a day with no stops, or a stop with no selected items,
when its owner calls Save,
then the backend returns `400`
and the draft remains private and unchanged.

### AC2 — V1 rejects invented places and items

Given a structurally valid draft containing an unknown place, unknown item, or an item belonging to another place,
when Save is called,
then it returns `422` with rule `V1` and the corresponding failure code,
and does not share the schedule.

### AC3 — V2 rejects closed or partially out-of-hours stops

Given a stop outside opening periods for its HCMC weekday, including a stop that only partially overlaps an opening period,
when Save is called,
then it returns `422` with rule `V2`.

### AC4 — V3 enforces travel gaps

Given consecutive stops whose available gap is shorter than the backend matrix travel time, or whose matrix entry is unavailable,
when Save is called,
then it returns `422` with rule `V3`.

### AC5 — V4 computes and enforces budgets in backend code

Given a plan whose item selections exceed a member cap, the lowest group cap, or the group total,
when Save is called,
then it returns `422` with rule `V4`.

Given the request includes forged prices or totals,
Save returns 400 without mutation. For a valid request without those fields,
returned totals equal code calculations from catalog prices and quantities.

### AC6 — V5 rejects risky outdoor stops

Given an outdoor stop overlapping an hourly forecast with rain probability greater than 60%,
when Save is called,
then it returns `422` with rule `V5`.

Given an outdoor stop without forecast coverage,
then Save also returns `422` with rule `V5`.

Given an indoor stop during that same rainy hour,
then rain alone does not cause a V5 violation.

### AC7 — All violations are reported together

Given a draft that independently violates two or more V1–V5 rules,
when Save is called,
then the response is `422`, identifies every detected rule in deterministic V1–V5 order, and makes no schedule changes.

### AC8 — Edited agent draft is revalidated

Given an agent draft that was previously valid,
when its owner persists a changed place, time, item, or quantity and submits that exact edited revision to Save,
then the backend validates the submitted revision anew,
and refuses it with the relevant rule if it is now invalid.

### AC9 — Manual and agent plans use the same validator

Given identical schedule content from manual mode and agent mode,
when both are submitted to the Save endpoint under the same authoritative data,
then both receive the same validation outcome and rule identifiers.

### AC10 — Authorization and pre-Save privacy

Given no session, Save returns `401`.

Given a session that is not the draft owner or a current member of its group, Save returns `403` without returning the draft.

Given a valid private group draft before successful Save, another group member cannot retrieve it through the group schedule listing. After Save commits, a current member of that schedule's bound group can see it.

### AC11 — Successful Save and duplicate submission

Given a valid current draft or F8 working revision,
when the owner saves it,
then a first Save returns `201`, a later F8 revision returns `200`, the backend computes and returns member/group costs, and exactly one current saved revision is visible to the group.

When the same saved revision is submitted again,
then Save returns `200` with the same schedule ID and creates no second schedule.

### AC12 — Stale revision

Given a draft has advanced to a newer revision,
when a caller submits an older revision,
then Save returns `409` and does not overwrite or publish the stale content.

### AC13 — Atomicity after database failure

Given a simulated database failure before transaction commit,
when Save is called with an otherwise valid draft,
then it returns a failure response, leaves the schedule private, and persists no partial stops, items, or cost breakdown.

### AC14 — Concurrent duplicate Save

Given two concurrent Save requests for the same draft revision against PostgreSQL,
then exactly one saved schedule is visible,
the successful request returns `201`,
the duplicate request returns `200` with the same schedule ID,
and the test runs against PostgreSQL rather than an in-memory substitute.

### AC15 — Limits

Given a body larger than 256 KiB, Save returns `413`.

Given more than 7 days, more than 12 stops on a day, or more than 12 Save attempts for the same schedule within one minute, the request is rejected with the documented limit response and no publication occurs.

### AC16 — Fixed-weather test independence

Given a fixed weather fixture with hourly probabilities at 60% and above 60%,
tests prove that exactly 60% passes and a value greater than 60% fails for outdoor stops.
These tests require no live weather service.

### Additional alignment acceptance criteria

- AC17: Saturday 17:00-26:00 covers Sunday 01:00-01:30; a stop crossing a lunch closure fails. Overnight stops themselves remain unsupported.
- AC18: A manual draft needs no agent confirmation. An agent draft missing confirmation or required pin acknowledgment cannot Save even when V1-V5 would pass.
- AC19: Same revision with changed content conflicts; a persisted B/A order with later B time is rejected without sorting. A stop outside the bound date/window is not published.
- AC20: A schedule remains group-private until successful Save. A public place missing admission or holding an invalid menu cannot pass final eligibility through direct Save.
- AC21: A working update or relevant membership/budget/source-generation change committed during validation makes the old Save conflict without publishing. Exact retry after a successful Save returns its stored costs, not recalculated new prices.
- AC22: Outdoor 10:30-10:45 overlaps the 10:00-11:00 forecast interval: 61% fails, 60% passes, missing probability fails closed.
- AC23: One successful first Save and two retries produce one first-completion event. A failed external collector leaves the saved schedule intact with recoverable event delivery.
- AC24: A new member joining after a planning session starts makes its later Save return `409 planning-context-changed` without publication. A cap/total change alone does not trigger that conflict; Save uses current values, succeeds if V4 still passes, and returns the existing V4 `422` violations if the budget no longer passes.

## Constraints

- Follow the existing ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency solely for this validator.
- Validation and cost calculation use deterministic backend code and do not call a model.
- The backend Save path always runs the validator against the final submitted revision; a prior agent/tool validation result is not sufficient.
- Use one consistent read of trusted data for a validation attempt. A missing required value must fail closed with the applicable rule rather than being silently defaulted.
- The request body is limited to 256 KiB, schedules to 7 days and 12 stops per day, and Save attempts to 12 per schedule per minute.
- Tests use fixed catalog, hours, travel-time, budget, and weather data; no real model or external weather call is required.
- PostgreSQL integration tests verify unique-save and concurrent-request behavior.
- Do not change V1–V5 definitions or weaken tests to make an invalid schedule save.

## Dependencies / Integration

| Feature | Boundary |
| --- | --- |
| F1 | Current shared eligibility, original IDs, opening carry-over, minimum one valid item and no duplicated admission cost |
| F3 | Authoritative current membership/caps/total; coordination prevents stale budget publication |
| F5/F7 | Persisted private revisions and origin-aware confirmation/context guards; incomplete is not Save-valid |
| F8 | Same identity and monotonic revision, owner-only publication, saved/working separation |
| F9 | Durable deduplicated events, first-Save timing and snapshot correlation; no collector-dependent transaction |
| F11 | Reuse pure validator/cost logic with file adapters, without HTTP session requirements or publication |

## Decisions / Open Questions

This revision proposes behavioral alignment for team review, not implemented storage.
Separate contracts are temporarily deferred and may still describe older behavior.

- Selected alignment: every plan is bound to a group that may be reused across plans, including one-member solo groups; agent/manual origin guards differ; exact persisted content; carry-over hours; submitted order; saved/working separation and monotonic revisions.
- For database review: choose source-version/authorization locking or optimistic generation checks, revision storage, immutable saved evidence and durable event/receipt constraints. No migrations are authorized.
- Still open: starting-place departure-leg validation, weather adapter interval normalization against the official evaluator, and exact error mappings for eligibility/context guards. Do not invent a zero-minute departure leg or claim those issues resolved.
- A group may be reused for multiple plans; each plan has a separate planning session and schedule. No owner transfer/removal workflow is introduced.
