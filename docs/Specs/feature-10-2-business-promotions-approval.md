# F10.2 Business promotions and admin approval

Status: draft · Owner: team · Feature of: AI Travel Planner

## Goal

Allow authorized business accounts to submit promotional posts while guaranteeing members cannot see them until an administrator approves them and the F4 agent never receives their content.

## Scope

### In

- Business-authenticated promotion submission and private status reads by the submitting business.
- Admin-only approval/rejection and an auditable decision record.
- Member visibility only after approval of the submitted version.
- Withdrawal and strict exclusion from all F4 agent data paths, before and after approval.

### Out

- Business account registration, verification, ad payment/targeting, promotion editing, and promotion influence on places or schedules.
- Member moments, likes, and comments, defined by [F10.1](./feature-10-1-moment-posts-and-interactions.md).
- General member reports/moderation queue, defined by [F10.5](./feature-10-5-blocking-and-reporting.md).

## Flow

1. An authenticated business account submits a promotion under its server-bound business identity.
2. The backend persists the immutable submitted content with status `pending`; it is visible only to the submitting business account and administrators.
3. An administrator reviews the pending item and records an approval or rejection.
4. Only an approved, non-withdrawn promotion appears in signed-in member feeds.
5. Any withdrawal hides the promotion immediately. A changed promotion must be submitted as a new item and approved separately.
6. Promotion data is never added to F4 tool results, prompts, tool logs, or schedule inputs, including after approval.

## Contract

All endpoints require a valid session. The backend resolves business/admin roles and identities from server-side authentication. Request bodies cannot set `businessId`, `authorId`, `adminId`, or moderation status. State-changing browser requests use the F2 CSRF and Origin checks.

### `POST /business/promotions`

Request:

```json
{
  "title": "Weekend tasting",
  "text": "Try our new menu this Saturday.",
  "placeId": "place-123"
}
```

- Caller must have an active business role.
- `title` is 1-120 trimmed Unicode characters; `text` is 1-2,000.
- `placeId` is optional and, if supplied, must identify an active catalog place.
- No HTML, arbitrary markup, or external URL fields are accepted.
- A business may have at most five pending items at once and may submit at most five promotions per rolling 24 hours.

Response: `202` with an opaque `promotionId` and `status: "pending"`. Other responses: `400` malformed body/unknown properties; `401` no session; `403` caller lacks an active business role; `404` unknown or inactive place; `413` body over 16 KiB; `422` invalid fields or pending limit reached; `429` daily submission limit reached.

### `GET /business/promotions/{promotionId}`

The submitting business may read its own promotion and status. Other businesses and ordinary members receive `404`. Administrators may read all statuses.

### `GET /admin/promotions?status=pending&cursor={cursor}&limit={limit}`

Administrator-only moderation queue. Pages default to 20 and accept 1-50 items. Only administrators receive pending content and business identity.

Responses: `200`; `400` invalid cursor/limit; `401` no session; `403` caller is not an administrator.

### `PUT /admin/promotions/{promotionId}/decision`

Request:

```json
{
  "decision": "approved",
  "reason": null
}
```

`decision` must be `approved` or `rejected`. A rejection requires a 1-500 character reason; an approval may omit the reason. The backend records the admin identity and UTC decision time. A repeated identical decision is idempotent; a conflicting decision when the item is no longer pending returns `409`.

Responses: `200` with the resulting status; `400` invalid body; `401` no session; `403` caller is not an administrator; `404` promotion missing or withdrawn; `409` promotion is already decided with a different outcome.

### `DELETE /business/promotions/{promotionId}`

The submitting business may withdraw its own promotion. Returns `204` if withdrawn or already withdrawn; `401` no session; `403` not the owning business; `404` unavailable. Withdrawal immediately removes an approved item from member-facing reads.

Promotions are immutable after submission. A business wishing to change content withdraws the existing item and submits a new pending promotion. A caller cannot set or patch status to `approved`.

### Member visibility and F4 exclusion

- F10.1 feed and post reads include only an approved, non-withdrawn submitted version.
- Pending/rejected/withdrawn promotion reads by ordinary members return `404`, without revealing status.
- No F4 tool or agent endpoint may query or return promotion records. This prohibition applies to every status, including approved promotions.
- A rejection/withdrawal does not delete the audit decision. Only authorized admin actions change moderation status.

## Data

Moments and promotions use the same physical `posts` table. `kind` is the
server-owned discriminator (`moment` or `promotion`) and the common columns are
`post_id`, `account_id`, `text`, optional `place_id`, `created_at`, and
`deleted_at`. Promotion-only columns are nullable for moments: `title`,
`moderation_status`, and `withdrawn_at`. Database check constraints reject
mixed rows, so a moment cannot carry promotion state and a promotion cannot omit
its title or moderation status.

`promotion_decisions` stores the immutable decision audit: post ID, admin
account ID, decision, optional rejection reason, and decision timestamp. Its
primary key is the post ID, allowing at most one decision per immutable
submission.

The member feed uses a shared post projection and includes a promotion only
when its `kind` is `promotion`, `moderation_status` is `approved`, and
`withdrawn_at` is null. This shared storage does not change the F4 exclusion:
promotion rows must still be excluded from every agent data path.
- Business account role and ownership are read-only authorization inputs; this feature does not create business accounts.

## Errors

| Condition | What the user sees | System behavior |
| --- | --- | --- |
| No session | "Please sign in to continue." | Return `401`; return no promotion data. |
| Member or wrong business submits/reads another business's item | "You do not have permission." or "Promotion unavailable." | Return `403` for submission role failure, `404` for inaccessible resource; no data leak. |
| Non-admin decides moderation | "You do not have permission." | Return `403`; status remains unchanged. |
| Invalid title/text/place | "Check the promotion fields." | Return `400`, `404`, or `422`; persist no pending item. |
| Member requests pending/rejected item | "Promotion unavailable." | Return `404`; do not reveal its existence or status. |
| Conflicting or stale decision | "This promotion has already changed." | Return `409`; do not overwrite the current decision. |
| Promotion rate limit reached | "Please wait before submitting another promotion." | Return `429`; create no item. |
| Persistence failure | "We could not submit that promotion. Try again." | Roll back; no partial promotion or decision is created. |

## Acceptance

### AC1 - Pending promotion is private

Given an authorized business submits a valid promotion,
then it returns `202` with `pending`,
the owner and administrators can read its status,
and a normal member cannot find it in the feed or retrieve it by ID.

### AC2 - Business and admin authorization

Given a member or a different business submits, reads, withdraws, or decides another business's promotion,
then the backend returns `403` or non-disclosing `404` as specified and makes no unauthorized change.

Given a non-admin submits an approval decision,
then the backend returns `403` and the promotion remains pending.

### AC3 - Approval is the only member-visibility gate

Given a pending promotion,
when an administrator approves it,
then its approved version appears in the signed-in member feed with an explicit promotional label.

Given an administrator rejects it or the business withdraws it,
then it remains absent from member feed and direct member reads return `404`.

### AC4 - P3: promotional content never reaches the agent

Given a promotion in any status,
when each F4 agent tool is called and an agent run is performed,
then no promotion title, text, identifier, or moderation status appears in tool results, model input, tool logs, or schedule output.

Run this test for both pending and approved promotions with deterministic data and a fake model; no live model call is required.

### AC5 - P3 on the running build

On the public running build, use separate business, admin, and member accounts:
the business submits a promotion,
the member cannot see it before approval,
the admin approves it,
the member can then see it in the feed,
and a real agent run still receives none of its content.

### AC6 - Decision audit, retries, and races

Given an admin decision commits but its response is lost,
when the identical decision is retried,
then the same status is returned and no duplicate decision record is created.

Given approval races with business withdrawal,
then no withdrawn promotion becomes visible, and the final state is consistent with the committed transaction.

### AC7 - Input and limits

Given an invalid field, inactive place, oversized body, more than five pending promotions, or a sixth submission in 24 hours,
then the API returns the specified error and does not create a partially approved or visible item.

## Constraints

- Use the existing React + TypeScript, ASP.NET Core, EF Core, and PostgreSQL stack; add no dependency for approval workflow.
- Moderation status is backend-owned and changes only through an authorized admin decision or business withdrawal.
- Pending content is private; never rely only on hiding it in the frontend.
- Promotional content must never influence travel planning or enter F4 data access, regardless of approval status.
- Use PostgreSQL integration tests for concurrent decision/withdrawal behavior and audit uniqueness.
- No payment, ad targeting, external URL, or model integration is required for promotion submission/approval.
