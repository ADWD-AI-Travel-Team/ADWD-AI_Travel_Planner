# Backend schedule validator and Save gate

Status: draft · Owner: team · Feature of: AI Travel Planner

## Goal

Before sharing a schedule, validate the complete schedule on the backend against rules V1–V5 and publish it only if every rule passes.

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

1. The schedule owner has either a private draft after the required candidate confirmation or the latest F8 working revision for an already-saved schedule.
2. The owner reviews or edits the itinerary and submits the complete latest draft to the Save endpoint, including its revision number.
3. The backend verifies the session, draft ownership, and current group membership. It loads the current catalog data, opening hours, menu/ticket prices, travel-time matrix, group membership and caps, group total, and weather snapshot from trusted backend data sources.
4. The backend checks the request shape, then evaluates V1–V5 against the submitted schedule and trusted data. It does not trust client-supplied costs, prices, caps, weather, opening hours, or travel times.
5. If any rule fails, the backend returns `422` with all detected violations and does not change the draft's saved state or expose it to the group.
6. If all rules pass, the backend computes each member's cost in code and atomically marks this revision as saved. For a first Save, the schedule becomes visible to the group only after the transaction commits; for a later F8 Save, the newly validated revision replaces the group-visible revision only after commit.
7. Retrying the same successfully saved revision returns the existing saved schedule; it never creates or shares a second schedule. A changed revision must be validated again before it can replace the group-visible revision.

## Contract

### Validation rules

All time values are interpreted in the `Asia/Ho_Chi_Minh` time zone. Schedule intervals use local `HH:mm` values on their stated local date and are half-open: start time is included and end time is excluded.

| Rule | Backend check | Failure code |
| --- | --- | --- |
| **V1 — Place and item existence** | Every `placeId` identifies an active, published catalog place. Every selected `itemId` exists in that place's current menu or ticket list. An item belonging to a different place is invalid. | `unknown-place`, `unknown-item`, or `item-place-mismatch` |
| **V2 — Opening hours** | Each stop's complete start-to-end interval falls within one opening period for that place on that weekday. Missing or unusable hours fail this rule. | `outside-opening-hours` or `opening-hours-unavailable` |
| **V3 — Travel time** | For every consecutive pair of stops in chronological order on a day, the time from the previous stop's end to the next stop's start is at least the motorbike travel time in the backend matrix. Missing matrix data fails this rule; the validator must not guess. | `travel-gap-too-short` or `travel-time-unavailable` |
| **V4 — Spending limits** | Backend code calculates item prices times quantities for each member. For an individual plan, the member's total is within that member's budget. For a group plan, each member's total is within their own cap and the lowest cap among current group members; the sum of all members' totals is within the group total. A missing required cap or group total fails this rule. | `member-budget-exceeded`, `lowest-group-cap-exceeded`, `group-total-exceeded`, or `budget-not-configured` |
| **V5 — Outdoor rain** | For each outdoor stop, inspect every hourly forecast point falling within the stop interval. A probability strictly greater than 60% fails. If an outdoor stop has no forecast coverage for its scheduled interval, it fails closed. Indoor stops are not rejected for rain. | `rain-risk-too-high` or `weather-unavailable` |

The backend returns all detected V1–V5 violations, ordered by rule identifier (V1 through V5), then by schedule order. Multiple violations may have the same rule identifier.
For V5, every forecast hour overlapping an outdoor stop must have a probability; a missing value for any overlapping hour fails closed.

### `POST /schedules/{scheduleId}/save`

Saves a private draft revision after backend validation. The session account and the schedule's group are resolved server-side; the request cannot choose an account, group, budget, or owner.

Request:

```json
{
  "revision": 3,
  "days": [
    {
      "date": "2026-12-10",
      "stops": [
        {
          "placeId": "place-123",
          "startTime": "09:00",
          "endTime": "10:00",
          "items": [
            {
              "memberId": "member-opaque-id",
              "itemId": "menu-item-456",
              "quantity": 1
            }
          ]
        }
      ]
    }
  ]
}
```

Request rules:

- The body is the complete schedule revision, including all user edits; partial patches are not accepted.
- `days` contains 1–7 unique HCMC local dates in ISO `YYYY-MM-DD` format. Each day contains 1–12 stops.
- Each stop's `startTime` and `endTime` are 24-hour `HH:mm` local times on that date; `endTime` must be later than `startTime`. Overnight stops are not supported.
- Each stop contains at least one selected item.
- Every selected item has an integer `quantity` from 1 through 99 and a `memberId` belonging to the schedule's group. For an individual plan, the only permitted `memberId` is the schedule owner's account.
- The backend verifies each `memberId`; request membership does not grant authorization or change the group's membership.
- A `memberId` that is not part of the schedule's group is invalid request data and returns `400`; it is not counted as a V1–V5 violation.
- Costs, prices, group totals, personal caps, opening hours, indoor/outdoor attributes, travel times, and weather are not accepted as authoritative request fields. Unknown properties return `400`.
- `revision` is the current positive draft revision. A stale revision is rejected; it is never merged implicitly.

Responses:

- `201`: this revision passed all five rules and the schedule was saved for the first time.
- `200`: this exact revision was already saved, or a later revision passed all five rules and replaced the saved revision; return the same schedule ID without creating another schedule.
- `400`: malformed JSON, unknown properties, invalid field formats, empty `days`, or a day with no stops.
- `401`: no valid session.
- `403`: the caller is not the draft owner or is no longer a member of its group.
- `404`: the draft does not exist or is not accessible to the caller.
- `409`: the submitted revision is stale, or a previously saved schedule is submitted with different content but the same revision.
- `429`: the schedule has reached the validation-attempt rate limit.
- `413`: request body exceeds 256 KiB.
- `422`: one or more V1–V5 rules fail, or the schedule exceeds the structural limits below.
- `503`: a required backend data source is temporarily unavailable; no schedule is saved or shared.

Successful response:

```json
{
  "scheduleId": "schedule-opaque-id",
  "status": "saved",
  "revision": 3,
  "savedAt": "2026-12-03T06:00:00Z",
  "memberCosts": [
    {
      "memberId": "member-opaque-id",
      "totalVnd": 120000
    }
  ],
  "groupTotalVnd": 120000
}
```

`memberCosts` and `groupTotalVnd` are computed by backend code. They are never copied from the request or accepted from model output.
For a group plan, `memberCosts` contains every current group member, including members whose computed total is zero.

Validation failure response (`application/problem+json`):

```json
{
  "type": "urn:travel-planner:problem:schedule-validation",
  "title": "Schedule validation failed",
  "status": 422,
  "detail": "The schedule must be corrected before it can be saved.",
  "instance": "/schedules/schedule-opaque-id/save",
  "violations": [
    {
      "rule": "V2",
      "code": "outside-opening-hours",
      "path": "days[0].stops[0]",
      "message": "This stop is outside the place's opening hours."
    }
  ]
}
```

The `violations` array is nonempty for this problem type. Messages are safe for display and must not contain SQL, stack traces, secrets, or internal file paths.

### Structural limits

- At most 7 days and 12 stops per day; every day and stop must contain at least one stop and item selection respectively.
- At most 256 KiB per request body.
- At most 12 validation attempts per schedule per minute. Excess requests return `429`; no schedule state changes.
- Structural-limit failures return `422` with code `schedule-limit-exceeded`, except the body-size limit, which returns `413`.

### Visibility and events

- A never-saved private draft is visible only to its owner before Save. For a previously saved schedule, F8 working-copy endpoints expose the unsaved working revision only to current group members; ordinary group schedule views continue to show the last validated saved revision.
- No group-listing response or group notification may expose a never-saved draft before its first successful Save, or expose an F8 working revision as the saved schedule before the successful Save transaction commits.
- F6 defines no public event API. The persisted `saved` status is the source of truth. Any internal `ScheduleSaved` notification, if the application already supports one, may be emitted only after commit and must contain the schedule ID, group ID, revision, and save time—not the unsaved draft.

## Data

### Records used or changed

- `schedules`: existing draft ID, owner account ID, group ID when applicable, individual/group budget mode, current revision, status (`draft` or `saved`), saved revision, and saved timestamp.
- `schedule_days` and `schedule_stops`: local date, place ID, start/end local times, and stable ordering. Persist only after the entire Save transaction passes.
- `schedule_items`: item ID, member ID, and quantity. Never persist client-supplied prices or calculated totals as source data.
- Group membership, personal caps, group total, and individual budget are read from their authoritative records; Save does not modify them.
- Catalog place status, opening periods, menu/ticket prices, indoor/outdoor attribute, travel-time matrix, and forecast snapshot are read-only validator inputs.

### Invariants

- A failed schema check, authorization check, V1–V5 check, or required-data lookup never changes a draft to `saved`.
- A successful Save stores exactly the validated revision and computed cost breakdown in one transaction, replacing the visible saved revision only after commit.
- A group can see a schedule only when its saved status has committed.
- A failed Save of an F8 working revision leaves the previous saved revision visible and retains the working revision for correction.
- A group ID, member ID, user ID, price, budget, forecast, opening-hours value, or travel-time value supplied in the body never overrides trusted backend state.
- The selected items used for V4 are the same items checked by V1.
- The same canonical catalog and group-budget snapshot is used for all five checks in one validation attempt.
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

Given a plan whose item selections exceed an individual budget, a member cap, the lowest group cap, or the group total,
when Save is called,
then it returns `422` with rule `V4`.

Given the request includes forged prices or totals,
the request is rejected as an unknown-property/schema error or those fields are never used;
the returned successful totals, if saved, equal calculations from catalog prices and quantities.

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
when its owner changes a place, time, item, or quantity and submits the edited revision to Save,
then the backend validates the submitted revision anew,
and refuses it with the relevant rule if it is now invalid.

### AC9 — Manual and agent plans use the same validator

Given identical schedule content from manual mode and agent mode,
when both are submitted to the Save endpoint under the same authoritative data,
then both receive the same validation outcome and rule identifiers.

### AC10 — Authorization and pre-Save privacy

Given no session, Save returns `401`.

Given a session that is not the draft owner or a current member of its group, Save returns `403` without returning the draft.

Given a valid private draft before successful Save, another group member cannot retrieve it through the group schedule listing. After Save commits, that member can see the saved schedule.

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

## Constraints

- Follow the existing ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency solely for this validator.
- Validation and cost calculation use deterministic backend code and do not call a model.
- The backend Save path always runs the validator against the final submitted revision; a prior agent/tool validation result is not sufficient.
- Use one consistent read of trusted data for a validation attempt. A missing required value must fail closed with the applicable rule rather than being silently defaulted.
- The request body is limited to 256 KiB, schedules to 7 days and 12 stops per day, and Save attempts to 12 per schedule per minute.
- Tests use fixed catalog, hours, travel-time, budget, and weather data; no real model or external weather call is required.
- PostgreSQL integration tests verify unique-save and concurrent-request behavior.
- Do not change V1–V5 definitions or weaken tests to make an invalid schedule save.
