# Collaborative schedule editing

Status: draft · Owner: team · Feature of: AI Travel Planner

## Goal

Let two current group members edit the same saved schedule without silently overwriting one another, and publish edits only after the F6 Save-time validator accepts them.

## Scope

### In

- Concurrent editing of a schedule that has already been saved and shared with its group.
- Read and update access for current members of that schedule's group.
- Optimistic concurrency using an expected schedule revision; stale writes are rejected, never implicitly merged.
- A visible warning and recovery path when another member's update makes the local revision stale.
- A shared working copy that the schedule owner can submit through the existing F6 Save endpoint.
- Preserve the last validated, group-visible version until F6 successfully validates and saves the working copy.

### Out

- Collaborative access to an agent's initial private draft before its first successful Save.
- Automatic merging of simultaneous edits, character-level co-editing, cursors, chat, or presence indicators.
- Changes to group membership, invitations, spending caps, F1–F7 behavior, or the V1–V5 rules.
- Editing by former group members, users outside the group, or unauthenticated users.
- A new event-stream or realtime infrastructure dependency; clients use bounded polling.

## Flow

1. A current group member opens a schedule that has already passed F6 Save. A private, never-saved draft remains visible only to its owner.
2. The editor loads the current working copy. If no unsaved working copy exists, the last saved revision is the starting content.
3. The member edits the schedule and submits the complete working copy with the revision they loaded and a unique mutation ID.
4. The backend checks the session and current group membership, validates the request shape, and atomically compares the expected revision with the current working revision.
5. If the revision matches, the backend stores the whole working copy as the next revision. Other open editors refresh it within five seconds.
6. If the revision is stale, the backend returns `409` and the latest working revision without applying the stale body. The editor displays a warning, preserves the member's unsaved local edits, and lets them review the latest version and explicitly reapply their changes.
7. The schedule owner submits the latest working revision through F6 Save. F6 validates it again. A successful Save atomically replaces the group-visible saved version; a failed Save leaves the previous saved version visible and retains the working copy for correction.

## Contract

All identity and group membership are derived from the authenticated server-side session and the schedule record. Clients must not supply an owner ID, account ID, or group ID as authorization data.

### `GET /schedules/{scheduleId}/working-copy`

Returns the current working copy to an authenticated current group member. If no unsaved working copy exists, it returns the last saved revision as the edit starting point. It never makes a private pre-Save draft visible.

Optional query:

```text
?sinceRevision=12
```

Response (`200`):

```json
{
  "scheduleId": "schedule-opaque-id",
  "savedRevision": 12,
  "workingRevision": 14,
  "updatedAt": "2026-12-03T07:00:00Z",
  "updatedBy": "member-display-name",
  "days": []
}
```

If `sinceRevision` equals the current `workingRevision`, `days` may be omitted and `unchanged` is `true`. If the revision differs, return the complete current `days` and `unchanged: false`. Clients poll no more often than once every five seconds while the editor is open and refresh immediately after a conflict.

### `PUT /schedules/{scheduleId}/working-copy`

Replaces the complete working copy only if `expectedRevision` is current. The `days` shape and structural limits are identical to the F6 Save request; this endpoint does not validate V1–V5 or publish the schedule.

Request:

```json
{
  "expectedRevision": 14,
  "mutationId": "8e2674e4-5665-42ed-9e35-6f4f8d82a074",
  "days": []
}
```

Rules:

- `expectedRevision` is the latest revision returned by the working-copy endpoint.
- `mutationId` is a client-generated UUID unique per member and schedule. Retrying the same ID with the same body returns the original applied result; reusing it with different content returns `409`.
- A successful new update increments `workingRevision` by exactly one.
- A stale update never writes any part of its request. The `409` response includes `currentRevision` and the latest complete working copy so the client can show the conflict and support explicit recovery.
- The backend uses an atomic compare-and-swap or equivalent database concurrency control. It must not use last-write-wins behavior.
- Unknown fields, including client-supplied user/group identity, prices, costs, and budgets, are rejected.

Success response (`200`):

```json
{
  "scheduleId": "schedule-opaque-id",
  "workingRevision": 15,
  "savedRevision": 12,
  "applied": true
}
```

Stale response (`409`):

```json
{
  "type": "urn:travel-planner:problem:schedule-edit-conflict",
  "title": "Schedule changed",
  "status": 409,
  "detail": "Another member changed this schedule. Your edit was not applied. Review the latest version and reapply your changes.",
  "currentRevision": 15,
  "days": []
}
```

Other responses:

- `400`: malformed JSON, unknown properties, invalid date/time formats, or invalid `mutationId`.
- `401`: no valid session.
- `403`: caller is not a current member of the schedule's group.
- `404`: schedule does not exist or is not accessible to the caller.
- `409`: stale revision or `mutationId` reused with different content.
- `413`: request body exceeds 256 KiB.
- `422`: schedule shape exceeds F6 limits (1–7 days; 1–12 stops per day; valid stop/item structure).
- `429`: more than 60 update attempts for this member and schedule in one minute.
- `503`: the working copy could not be persisted; no partial update is applied.

### Save and publication

- Only the schedule owner may call `POST /schedules/{scheduleId}/save`, consistent with F6 authorization.
- The owner must submit the current working revision. F6 reruns all V1–V5 checks against that exact revision.
- If another edit is committed while Save is validating, Save must fail with `409`; it must not publish the older snapshot.
- On successful Save, the saved revision advances atomically to the validated working revision. The already-shared schedule is updated in place; no duplicate schedule is created.
- On `422`, `409`, or `503` from Save, the last saved version remains visible to the group and the unsaved working revision remains available to current group members.

## Data

### Records used or changed

- `schedules`: existing schedule and group references, owner, current working revision, last validated `savedRevision`, and timestamps.
- The current working copy stores the same days, stops, and items defined by F6. It is not authoritative for price or computed cost.
- A mutation receipt keyed by schedule, member, and `mutationId` stores the request fingerprint and resulting revision so network retries cannot apply a duplicate update.
- Existing group membership and session records are read for authorization; F8 does not change them.

### Invariants

- A member can read or edit only a schedule belonging to a group they currently belong to.
- The initial private draft remains private until its first successful F6 Save.
- The last validated revision remains the group-visible schedule until a new working revision passes F6 Save.
- Each accepted update is one atomic full-copy replacement guarded by its expected revision.
- A stale update changes no schedule data and returns a conflict that the UI must display; no stale request can erase a newer accepted revision.
- Retrying an accepted `mutationId` with identical content does not increment the revision again.
- Every change to a working revision is validated again by F6 before it becomes the saved revision.
- Group members never see an invalid working copy as the current saved schedule.

### Partial failure and concurrency

- For two writes with the same expected revision, at most one is accepted. The other receives `409` and the current revision; the database test must exercise actual concurrent requests against PostgreSQL.
- If the database fails before commit, the working revision and mutation receipt both roll back.
- If a commit succeeds but the response is lost, retrying the same `mutationId` and body returns its original successful result.
- If the working copy changes during F6 validation, F6 refuses to publish the stale snapshot. The user reloads and saves the latest revision.
- If the schedule owner is removed from the group before Save, F6 denies the Save; the prior saved revision remains visible to the remaining group members.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | “Please sign in to edit this schedule.” | Return `401`; do not return schedule contents. |
| Caller is not a current group member | “You do not have permission to edit this schedule.” | Return `403`; do not reveal schedule contents. |
| Schedule is missing or inaccessible | “This schedule is unavailable.” | Return `404`; do not reveal whether another group owns it. |
| Another member saved an edit first | “Another member changed this schedule. Your edit was not applied. Review the latest version and reapply your changes.” | Return `409` with the latest working copy; preserve the local unsaved edit in the UI and make no database change. |
| Mutation ID is reused with different content | “This edit could not be retried. Refresh the schedule and try again.” | Return `409`; do not apply the new body. |
| Invalid or oversized request | “This schedule edit is invalid or too large.” | Return `400`, `413`, or `422`; no state change. |
| Update rate exceeded | “Please wait before editing again.” | Return `429`; no state change. |
| Database unavailable | “We could not save your edit. Your changes are still on this device; try again.” | Return `503`; roll back the mutation and keep the client draft available. |
| F6 validation fails on Save | Show the F6 rule-specific issues | Keep the prior saved version group-visible and retain the working copy. |

## Acceptance

### AC1 — Unauthenticated and non-member access

Given a schedule belongs to a group,
when a request has no session or is made by an account outside that group,
then GET and PUT return `401` or `403` respectively,
and return no schedule data.

### AC2 — Private first draft remains private

Given an agent-created schedule has never passed F6 Save,
when another group member requests its working copy,
then the request returns `404` and reveals no draft content.

### AC3 — Working copy starts from the saved schedule

Given a group-visible schedule with no unsaved edits,
when a current group member opens its working copy,
then the response contains the last saved content and its revision,
and does not create a duplicate schedule.

### AC4 — Two concurrent edits cannot silently overwrite

Given two current group members load working revision `n`,
when both submit different complete edits concurrently with `expectedRevision: n`,
then exactly one returns `200` and advances the revision to `n+1`,
the other returns `409` with revision `n+1`,
and the stored working copy equals the accepted request.

### AC5 — Conflict is visible and recoverable

Given one member's edit receives `409`,
when the editor displays the result,
then it shows the warning text from the contract, preserves the rejected local edits, and presents the latest working copy for review;
the rejected changes are not silently discarded or automatically applied over the newer copy.

### AC6 — Accepted changes reach the other editor

Given two members have the same schedule open,
when one member's working-copy update succeeds,
then the other editor receives the new revision through polling within five seconds and displays the updated schedule.

### AC7 — Retry after lost response is idempotent

Given an update committed but its response was lost,
when the same member retries the same `mutationId` and identical content,
then the API returns the original applied revision and does not increment the revision again.

### AC8 — Invalid mutation and partial database failure

Given an invalid body or a simulated database failure before commit,
when a member submits an update,
then the request returns the documented error and neither the working copy nor its mutation receipt is partially written.

### AC9 — F6 remains the publication gate (H3)

Given group members have changed the working copy after the agent created the schedule,
when the owner saves it,
then F6 validates the latest complete revision against V1–V5 before publication.

Given that revision fails validation or becomes stale during validation,
then the save is refused, the prior saved version remains visible to the group, and the working copy remains available for correction.

### AC10 — Limits

Given a request body exceeds 256 KiB, it returns `413`.

Given an update exceeds the 7-day or 12-stops-per-day F6 limits, it returns `422`.

Given a member exceeds 60 update attempts for one schedule in a minute, further updates return `429` without changing the schedule.

## Constraints

- Use the existing ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency for realtime collaboration.
- Use a database concurrency token or conditional update so revision checking and writing are atomic.
- Use bounded polling at no more than one request every five seconds per open editor; no WebSocket/SSE requirement.
- Reuse F6 schedule fields and structural limits. Do not duplicate or weaken V1–V5 validation.
- The F6 Save endpoint remains the only way to publish or replace the group-visible validated schedule.
- Use PostgreSQL integration tests for concurrent updates, stale revisions, retry idempotency, and atomic rollback.
- The F8 iteration limit is 60 update attempts per member and schedule per minute; the request body limit is 256 KiB.
