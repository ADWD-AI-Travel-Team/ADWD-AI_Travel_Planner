# F10.5 Blocking and reporting

Status: draft · Owner: team · Feature of: AI Travel Planner

Implementation note (2026-12-23): member blocking (`PUT`/`DELETE /me/blocks/{memberId}`,
`GET /me/blocks`), confidential reporting (`POST /me/reports`, `GET /me/reports/{reportId}`),
and admin report review (`GET /admin/reports`, `PUT /admin/reports/{reportId}/resolution`)
are implemented in this branch with mutual-block enforcement across feed moments,
post comments, companion discovery (F10.3/F10.4), and companion matches/group invites (F10.6).
See [the blocking and reporting contract](../contract/feature-10/blocking-and-reporting.md).

## Goal

Give members separate controls to immediately limit another member's visibility through blocking and to submit a confidential report for administrator review.

## Scope

### In

- Member-to-member block and unblock.
- Mutual hiding of companion cards and member-authored content across a block.
- Confidential reports targeting a member, post, or comment.
- Admin-only review and resolution of reports.
- Separate persistence, endpoints, permissions, and outcomes for block versus report.

### Out

- Automatic suspension or content removal merely because a report was filed.
- Automatic block when a report is filed, or automatic report when a block is created.
- Blocking business promotions; their visibility is governed by admin approval in [F10.2](./feature-10-2-business-promotions-approval.md).
- Private messages, appeals workflow, law-enforcement escalation, or automated report classification.

## Flow

1. A member may block another member from an eligible companion card or member-content surface.
2. The block takes effect immediately: both accounts stop seeing each other's companion cards and member-authored content, and cannot interact with each other's moments.
3. A member may separately report a member, post, or comment with a reason and optional context.
4. A report creates a confidential case for administrators; it does not itself block the target or hide/remove content.
5. An administrator reviews and resolves the report. Any content removal or account suspension is a separate, recorded admin action.
6. The blocker may later unblock the member. Unblocking does not delete or resolve any report and does not override companion opt-in.

## Contract

All member endpoints require an authenticated session. Reporter, blocker, and administrator identities are resolved only from the session. State-changing browser requests use F2's anti-forgery and Origin checks.

### Block and unblock

#### `PUT /me/blocks/{memberId}`

Creates a block from the session member to `memberId`. It is idempotent and returns `204` whether newly created or already present. A member cannot block themselves. Only individual member accounts may be blocked.

Responses: `204`; `400` malformed ID or self-block; `401` no session; `404` unknown/inactive member; `429` more than 30 block mutations per member per hour.

#### `DELETE /me/blocks/{memberId}`

Removes the session member's block of `memberId`. It is idempotent and returns `204` if removed or already absent. Responses also include `400`, `401`, `404`, and `429` as above.

Block effects:

- Discovery excludes the pair in both directions. F10.3 and F10.4 enforce this on every result.
- Each account cannot retrieve the other's companion card or member-authored moments/comments, and cannot like or comment on the other's moments.
- Existing posts, likes, and comments are not deleted. Other eligible members can still see them.
- No notification tells the blocked account who blocked them.
- A block does not hide or alter an approved business promotion.

### Create a report

#### `POST /me/reports`

Request:

```json
{
  "targetType": "member",
  "targetId": "member-opaque-id",
  "reason": "harassment",
  "details": "Optional context for the moderation team."
}
```

- `targetType` is `member`, `post`, or `comment`.
- `reason` is one of `harassment`, `spam`, `impersonation`, `inappropriate-content`, `safety-concern`, or `other`.
- `details` is optional, trimmed, and at most 500 Unicode characters.
- The reporter identity is taken from the session. Client-supplied reporter IDs are rejected.
- At most one open report exists for a `(reporterId, targetType, targetId)` tuple. A repeated request returns `409` with the existing report ID.
- A maximum of 10 reports per member per rolling 24 hours is accepted.

Response: `202` with an opaque `reportId` and `status: "open"`; `400` invalid fields/reason; `401` no session; `404` target missing or unavailable; `409` an open report already exists for the same reporter and target; `413` body over 8 KiB; `429` report rate limit exceeded.

Report submission alone does not block the target, hide content, remove a post, notify the target, or establish that a violation occurred. A member who wants another member's content hidden must separately block them where applicable.

### Report status and admin review

#### `GET /me/reports/{reportId}`

The reporter may read only their own report status. Returns `200`; `401` no session; `404` report does not belong to caller or does not exist. It does not reveal the reporter's identity to the target or disclose internal moderator notes.

#### `GET /admin/reports?status=open&cursor={cursor}&limit={limit}`

Administrator-only queue. Pages default to 20 and accept 1-50. Returns the report reason, details, target, reporter reference, and current status only to administrators.

Responses: `200`; `400` invalid query; `401` no session; `403` caller is not an administrator.

#### `PUT /admin/reports/{reportId}/resolution`

Request:

```json
{
  "decision": "no-action",
  "internalNote": "Reviewed the report."
}
```

`decision` is `no-action`, `remove-content`, or `suspend-account`. `internalNote` is required and 1-500 characters. The admin identity and UTC resolution time are server-derived. A resolved report cannot be silently overwritten; a conflicting second resolution returns `409`.

Responses: `200` resolved report status; `400` invalid decision/note; `401` no session; `403` caller is not an administrator; `404` report missing; `409` report already resolved with a different decision.

`remove-content` or `suspend-account` is an explicit moderation action recorded separately from report submission. `no-action` closes the report without changing content or account status.

## Data

- `member_blocks`: blocker account ID, blocked account ID, created timestamp; unique directed pair, no self-block. Visibility checks consider a block in either direction.
- `member_reports`: report ID, reporter account ID, target type/ID, reason, optional details, status, created/resolved timestamps.
- A partial unique constraint permits at most one open report per reporter and target tuple.
- `report_resolutions`: report ID, administrator account ID, decision, internal note, resolved timestamp; immutable audit record.
- Report data is never returned by feed, companion, member-post, or F4 agent endpoints.
- A report does not mutate `member_blocks`; a block does not create a `member_reports` record.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | "Please sign in to continue." | Return `401`; read/write no block or report data. |
| Self-block or malformed member ID | "This block request is invalid." | Return `400`; create no block. |
| Member already blocked/unblocked | No error | Return `204`; do not create duplicate state. |
| Unknown target | "This member or content is unavailable." | Return `404`; do not confirm hidden resource existence. |
| Invalid report reason/details | "Choose a valid reason and shorten the details." | Return `400`; create no report. |
| Duplicate open report | "You already reported this item." | Return `409` with the existing report ID; create no duplicate. |
| Report submitted successfully | "Your report was sent for review." | Return `202`; do not block or hide the target. |
| Non-admin accesses report queue or resolves a report | "You do not have permission." | Return `403`; no moderation state change. |
| Rate limit exceeded | "Please wait before trying again." | Return `429`; do not apply the attempted action. |
| Persistence failure | "We could not save that change. Try again." | Roll back the affected block/report operation; return `500` or `503`. |

## Acceptance

### AC1 - Block immediately hides both ways

Given A and B can discover one another and A blocks B,
then each is excluded from the other's candidate results,
each cannot read the other's companion card or member-authored moments/comments,
and neither can like or comment on the other's moments.

The block sends no notification identifying A, deletes no old content, does not hide business promotions, and creates no report.

### AC2 - Unblock is independent

Given A has blocked B,
when A deletes the block,
then the block row is removed and each may see eligible content again, subject to opt-in and any other active block.

Unblocking does not create a connection or change a report.

### AC3 - Report queues review but does not block

Given A reports B or B's visible post/comment,
then the API returns `202`, an open case appears in the admin queue, no block is created, and B is not told who reported them.

The report alone does not remove content, hide it from A, suspend B, or create a connection.

### AC4 - Block and report are separate actions

Given A reports B and separately blocks B,
then one report and one block exist with independent state.

Given A blocks B without reporting,
then no report is created.

Given A reports B without blocking,
then no block is created and ordinary visibility is unchanged until an admin resolution or separate block.

### AC5 - Report limits and duplicate handling

Given the same reporter submits the same target while an open report exists,
then the API returns `409` and the existing report ID.

Given invalid target/reason, excessive details, or the daily rate limit,
then the request is rejected without creating a partial report.

### AC6 - Admin-only resolution and audit

Given a non-admin attempts to list or resolve reports,
then the API returns `403` and no state changes.

Given an admin resolves a report,
then the decision, admin identity, internal note, and timestamp are recorded; `remove-content` or `suspend-account` occurs only as the explicit decision.

### AC7 - Report privacy

Given the reported member requests report data,
then they cannot retrieve the report or identify the reporter.

Given the reporter requests their own report,
then they can see its status but not internal moderator notes.

### AC8 - Concurrent actions and persistence

Against PostgreSQL, simultaneous duplicate block requests create one directed block row, simultaneous duplicate open reports produce one report and one `409`, and a failed transaction leaves no partial block/report/resolution.

## Constraints

- Use existing ASP.NET Core, EF Core, PostgreSQL, and session-based identity; add no dependency for blocking or reports.
- Every visibility and authorization check runs server-side. Hiding buttons in the UI is not authorization.
- Block and report remain separate records, endpoints, user messages, and outcomes.
- Reports are private to the reporter and admins; internal notes never appear in member responses.
- Use PostgreSQL integration tests for the unique constraints and concurrent requests.
- No automatic sanction occurs on report submission; only an explicit admin resolution may remove content or suspend an account.
