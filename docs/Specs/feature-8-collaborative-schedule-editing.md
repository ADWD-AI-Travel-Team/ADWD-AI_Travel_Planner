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

- Collaborative access to any initial private draft, agent or manual, before its first successful Save.
- Individual schedules, including after personal Save; F8 applies only to saved group schedules.
- Automatic merging of simultaneous edits, character-level co-editing, cursors, chat, or presence indicators.
- Changes to group membership, invitations, spending caps, F1–F7 behavior, or the V1–V5 rules.
- Editing by former group members, users outside the group, or unauthenticated users.
- A new event-stream or realtime infrastructure dependency; clients use bounded polling.

## Flow

1. A current group member opens a schedule that has already passed F6 Save. A private, never-saved draft remains visible only to its owner.
2. The editor loads the current working copy. If no unsaved working copy exists, the last saved revision is the starting content.
3. The member edits the schedule and submits the complete working copy with the revision they loaded and a unique mutation ID.
4. The backend checks the session and current group membership, validates the request shape, and atomically compares the expected revision with the current working revision.
5. If the revision matches, the backend stores the whole working copy as the next revision. Other open editors discover it on their next successful five-second polling cycle, plus request/render latency; dirty local edits are preserved.
6. If the revision is stale, the backend returns `409` and the latest working revision without applying the stale body. The editor displays a warning, preserves the member's unsaved local edits, and lets them review the latest version and explicitly reapply their changes.
7. The schedule owner submits the latest working revision through F6 Save. F6 validates it again. A successful Save atomically replaces the group-visible saved version; a failed Save leaves the previous saved version visible and retains the working copy for correction.

## Collaboration rules

Detailed HTTP contracts are deferred while behavioral/storage design is reviewed.
Existing operation identities are working-copy read/update and the F6 Save operation;
this specification does not finalize their wire payloads, headers or Problem types.

### Access and visibility

- Derive identity from the session and group/owner from persisted schedule context.
- F8 is available only after a group schedule's first successful F6 Save. Never-saved agent/manual drafts remain owner-only through F5/F7; F8 read/update returns 404 for these resources, including to their owner. Individual schedules also have no F8 working-copy access.
- For a saved group schedule, current members may read/edit the working copy; only the schedule owner, still a current member, may publish through F6. A leader has no special Save privilege.
- No session is 401. Missing/non-F8 resources are 404. For an existing saved group schedule, a nonmember is denied with 403 and no content. Recheck current access before returning any retry receipt or conflict content.
- Ordinary group views show saved content, not pending working edits. The editor labels working changes as unsaved. No working edit emits a publication notification.

### Revision and complete-copy updates

- One schedule identity has a monotonic current content revision and a separate savedRevision pointer. Saving does not increment/reset the content revision; it advances savedRevision to the exact validated current revision.
- After first Save at revision n, the editor starts with that content/revision. Reading does not create a new revision or duplicate schedule. A changed working update increments current revision to n+1 atomically.
- Update is a full replacement of days/stops/items against expectedRevision. Preserve submitted order, times and quantities, with no silent rescheduling, sorting or automatic merge.
- The working payload uses the complete F6 structural shape: 1-7 bound dates, 1-12 stops/day, nonempty items, valid same-date times and quantities 1-99. F7 incomplete private-form allowances do not carry into F8. This restriction remains a team-review design choice.
- Shape-valid business-invalid content, such as out-of-hours visits, wrong chronological order or excessive cost, may be retained as unsaved work. F6 rejects publication. Unknown/forged identity/price/budget fields, foreign allocations or malformed input are rejected before a write.
- Reuse origin/context/selection and pin-removal rules from F5/F6. Members cannot retarget owner/group/dates/budget context, invent agent confirmation or acknowledge removal of the owner's original pin. An owner may explicitly acknowledge pin removal; a nonowner removal without that owner acknowledgment is rejected. Storage must retain acknowledgment separately from immutable original pin evidence.
- If expectedRevision is stale, return 409 with currentRevision and the latest authorized working snapshot; write nothing. Local edits remain on the client for explicit reapplication.

### Retry receipts and concurrency

- A mutation ID is a client-generated UUID scoped to schedule and authenticated member. Store a receipt with a canonical fingerprint of expectedRevision and all semantic update content (including applicable acknowledgment), resulting revision and original result. Preserve array order; ignore raw JSON formatting.
- After authorization, an existing identical receipt is resolved before stale-revision checking: return its original result without another write, even if later revisions exist. The client must refresh current content and must not treat that old receipt revision as latest.
- Same ID with a different fingerprint returns 409. New mutation IDs must pass current expectedRevision. A valid new submission, including unchanged content, increments once; only an exact receipt retry avoids another increment.
- Concurrent changed writes at revision n with distinct IDs yield one n+1 and one 409. Concurrent identical retries of the same ID yield one mutation and the same applied result, not a duplicate/stale failure.
- Data replacement, revision increment and receipt creation are one transaction. A pre-commit failure leaves all three unchanged. A lost response after commit is recovered through the receipt.
- Authoritative membership must remain valid through commit. A concurrent removal must be coordinated so an unauthorized edit cannot commit after removal; concrete locking/generation checks belong to database review.

### Save coordination

- Owner reviews and submits the exact persisted latest working content to F6. Save cannot silently accept an unpersisted body, and a collaborator cannot publish by calling the operation directly.
- If a working edit commits first while Save validates, the older Save conflicts. If Save commits first and an edit follows, the validated saved version remains visible while the later revision stays unsaved. Serial order determines the outcome, never partial publication.
- Failed Save preserves both the last saved version and the accepted working content/receipts. Successful Save advances only the saved pointer/evidence; it never deletes a concurrently accepted newer working revision.
- Owner removal does not transfer ownership. Remaining members may read/edit an already-shared schedule while authorized, but cannot publish on behalf of the removed owner. Transfer/recovery is a separate open product decision.

### Polling and limits

- Poll at most once every five seconds per open editor, only one in-flight poll. Refresh immediately after a conflict. This is next-poll detection plus network/render latency, not a hard five-second delivery guarantee.
- When local edits exist, show a newer-revision warning and preserve those edits; do not auto-replace them with a poll response. Network failures display stale/offline state rather than claiming synchronization. Pause polling when the editor is closed; no realtime dependency is required.
- Keep the existing proposal: 256 KiB body limit (413), more than 7 days/12 stops per day (422), malformed/empty required structure (400), more than 60 update attempts per member/schedule per minute (429), unavailable persistence (503), unexpected safe failure (500). Detailed error contracts remain deferred.

## Data

### Records used or changed

- `schedules`: existing schedule and group references, owner, current working revision, last validated `savedRevision`, and timestamps.
- Separate current working content from immutable validated saved content/pointer; use one monotonic content revision, never a second resettable counter. Logical storage may use JSON revisions or normalized child rows; physical layout is still open.
- The working copy stores the same days, stops, and allocations defined by F6 plus applicable acknowledgment metadata. It is not authoritative for prices or costs.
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
| Schedule is missing, never-saved or individual | “This schedule is unavailable.” | Return `404`; do not reveal whether another group owns it. |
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
then it shows a clear conflict warning, preserves the rejected local edits, and presents the latest working copy for review;
the rejected changes are not silently discarded or automatically applied over the newer copy.

### AC6 — Accepted changes reach the other editor

Given two members have the same schedule open,
when one member's working-copy update succeeds,
then the other editor detects it on the next successful five-second poll plus network/render latency. Clean editors display the new content; dirty editors preserve local changes and show a newer-revision warning.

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

### Additional alignment acceptance criteria

- AC11: Save revision 4; apply an edit to revision 5; Save 5; next changed edit becomes 6, never 1 or 5 again. Ordinary views show revision 5 until another successful Save.
- AC12: A delayed exact retry for mutation M applied at revision 5 returns its recorded result after revision 6 exists, without overwriting 6. Reusing M with changed acknowledgment/content conflicts.
- AC13: Two concurrent identical retries with the same mutation ID create one receipt/update. Two distinct edits at one expected revision produce one accepted update and one conflict against PostgreSQL.
- AC14: Polling discovers revision 6 while the user has dirty local revision-5 changes: local content survives and a conflict warning appears. A failed poll never claims the editor is current.
- AC15: Nonowner publication or unacknowledged removal of an original owner pin is rejected without changing saved/working state. Owner-authorized acknowledgment does not erase original pin evidence.
- AC16: Force both edit-before-Save and Save-before-edit transaction orders: the first conflicts the stale Save; the second retains the valid saved revision and the later unsaved edit. A pre-commit storage failure leaves content/revision/receipt unchanged.

## Constraints

- Use the existing ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency for realtime collaboration.
- Use a database concurrency token or conditional update so revision checking and writing are atomic.
- Use bounded polling at no more than one request every five seconds per open editor; no WebSocket/SSE requirement.
- Reuse F6 schedule fields and structural limits. Do not duplicate or weaken V1–V5 validation.
- The F6 Save endpoint remains the only way to publish or replace the group-visible validated schedule.
- Use PostgreSQL integration tests for concurrent updates, stale revisions, retry idempotency, and atomic rollback.
- The F8 iteration limit is 60 update attempts per member and schedule per minute; the request body limit is 256 KiB.

## Dependencies / Integration

| Feature | Shared responsibility |
| --- | --- |
| F5/F7 | Initial drafts remain owner-only, use existing origin/context/pin rules; no pre-Save collaboration |
| F6 | Sole publication gate, exact persisted content, current authorization/data, V1-V5 and atomic saved pointer |
| F3 | Current membership at read/write/commit; ownership is not the group-leader role |
| F9 | Correlated edit/conflict events and snapshots, no extra first-completion event on update/retry |

## Decisions / Open Questions

- Aligned for team review: saved-group-only collaboration, member edits/owner Save, separate working/saved content, one monotonic revision and durable retry receipts.
- Existing F6/F8 structural/rate limits remain team proposals, not new lecturer requirements. Working edits require complete structural shape; business-invalid work may remain unsaved.
- Database review must choose revision representation, uniqueness/locking/transaction strategy, receipt retention and event delivery. Do not expire receipts without a documented retry window; no deletion job is authorized here.
- Owner departure/transfer, personal post-Save editing, and final wire/error mappings remain open. Existing separate contracts are unchanged and need a later reconciliation pass.
