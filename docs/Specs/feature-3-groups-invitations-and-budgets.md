# Groups, invitations, and spending caps

Status: proposed for team review after design approval · Owner: team · Feature: F3, AI Travel Planner

## Goal

Let signed-in members form a travel group through an invitation link, configure
a shared total budget, and set only their own spending cap. Provide trusted
membership and budget settings to agent runs and the final Save validator.

## Scope

### In

- Create and list one's groups and read a group's current members and budgets.
- A creator role that manages the group total and invitation link, without
  permission to edit another member's cap.
- Explicit, authenticated acceptance of a reusable invitation valid for seven
  days, with creator-controlled revocation and replacement.
- A nullable cap for each member and a visible budget-readiness state.
- Membership-checked selection of an active group in the server session.
- Current-budget validation, concurrent-update protection and cross-account
  HTTP acceptance criteria.

### Out

- Ownership transfer, kicking members, leaving or deleting groups in this first
  version; no membership-management UI or endpoint is implied here.
- Email/SMS delivery, public group discovery, chat, payments or splitting bills.
- Agent orchestration, private draft confirmation and schedule publication.
- Collaborative schedule editing, which belongs to F8.

## Flow

1. A signed-in member creates a named group with a total budget. The backend
   adds the creator as its first member with a null personal cap.
2. The creator generates a link and shares it outside the application.
3. Another visitor opens the link, signs in if needed, and explicitly chooses
   Join. Opening the link alone never creates a membership.
4. The backend validates the invitation and creates at most one membership for
   that account. The new member's cap is null; joining does not copy another
   member's cap or infer a cap from the group total.
5. Each member sets their own cap. Members see names, caps, the group total and
   any missing-cap warning; no email addresses or private drafts are disclosed.
6. A member selects the group as active. Group-mode planning is available only
   after every current member has set a cap and the total is configured.
7. F4 reads trusted group context; F6 checks current membership and budgets
   again at Save. Group creation, invitations and budget edits never share a
   private schedule or bypass either confirmation.

## Contract

### Provenance and approved decisions

Brief section 4.4 requires link invitations, a group total and per-member caps.
PA3 criterion 1 and final feature F3/P1 require self-only cap editing enforced
by the API. PA3 criterion 4 requires the lowest-cap and total-budget checks.

The user approved: creator-only group-total editing; null caps that block group
planning; multiple groups with a server-held active selection; seven-day reusable
invitations with explicit acceptance and revocation; and deferring advanced group
lifecycle operations. Endpoint names, numeric bounds, revision fields and token
handling below are concrete team design proposals, not lecturer requirements.

### Authentication and common rules

- Follow F2's authenticated cookie session. All API routes below require a
  session; anonymous callers receive `401`, not an HTML sign-in redirect.
- All mutations require `X-CSRF-TOKEN` from `GET /auth/csrf` and F2's allowed
  Origin policy. Invalid/missing CSRF or a disallowed Origin returns `403`
  without changes. An invitation token is not a session or CSRF token.
- Resolve the acting account from the session. Path IDs identify resources,
  never grant authority. Reject unknown JSON members, duplicate JSON property
  names, wrong casing, malformed JSON and wrong JSON types with `400`.
- Require `application/json` for JSON mutation bodies; unsupported media types
  return `415`. Required body fields cannot be omitted or null unless stated.
- IDs are opaque, nonempty strings. Timestamps are UTC RFC 3339 strings. Money
  is integer VND, never floating-point or formatted currency text.
- Proposed money bound: 0 through 1,000,000,000 VND inclusive for totals/caps.
  Zero is a configured budget; null means unset. Range failures return `422`;
  fractional JSON amounts return `400`. Checked integer arithmetic is required.
- A member can read a group they belong to. The creator additionally changes
  its total/invitation; creator status never permits another member's cap edit.
- Authenticate first. For existing groups, check current membership before
  returning details; an outsider receives `403`. An unknown group returns `404`.
  Denials disclose no group names, member names, budgets or invitation data.
- Successful JSON responses use `application/json`. Application failures follow
  RFC 9457 as described in Errors. There are no model/network calls in this flow.

### `POST /groups`

Request: `{ "name": "Weekend trip", "totalBudgetVnd": 600000 }`.

- Trim the name, then require 1–100 Unicode scalar values and no control
  characters. Invalid name/range returns `422` with field errors.
- Return `201`, a `Location: /groups/{groupId}` header and GroupDetail.
- Atomically create the group and creator membership with `capVnd: null` and
  `revision: 1`. Do not create an invitation or select an active group implicitly.
- This POST is not idempotent. Do not automatically retry an uncertain response;
  refresh the caller's group list before deciding whether to create another.

### `GET /groups`

List only the caller's memberships. Query: `page` defaults to 1, range
1–100000; `pageSize` defaults to 10, range 1–50. Both accept ASCII-digit
integers with leading zeros and checked conversion. Unknown, repeated, empty,
wrong-case, signed, fractional or out-of-range values return `400`.

Return `200` with `items`, `page`, `pageSize`, `totalItems`, `totalPages`.
Each item has `id`, `name`, `role` (`creator` or `member`), `memberCount`,
`totalBudgetVnd`, and `budgetReady`. Filter by membership, count, sort ordinally
by group ID ascending, then paginate. Empty/beyond-last pages return empty items;
zero matches means zero totalPages. Multiple requests do not pin a snapshot.

### `GET /groups/{groupId}`

Return `200` with GroupDetail. No query parameters are supported. Its fields are
required and non-null except the explicitly nullable caps/lowest cap:

| Field | JSON type and meaning |
| --- | --- |
| `id`, `name` | Nonempty strings identifying and naming the group. |
| `creatorMemberId` | Opaque member/account identifier of the creator. |
| `revision` | Positive integer for the current membership/budget state. |
| `totalBudgetVnd` | Configured nonnegative integer within the money bound. |
| `members` | Array in ordinal memberId order; includes every current member. |
| `members[].memberId` | Opaque account identifier, consistent with F6 item allocations; not an email or an authorization token. |
| `members[].displayName` | Current F2 display name; not supplied to the model. |
| `members[].role` | `creator` or `member`. Exactly one creator. |
| `members[].capVnd` | Integer within the money bound, or null if unset. |
| `members[].joinedAt` | UTC timestamp. |
| `budgetReady` | Boolean; true only when every current member has a configured cap and a total is configured. |
| `missingCapMemberIds` | Array of unset-cap member IDs in ordinal order; empty when ready. |
| `lowestMemberCapVnd` | Minimum current member cap when budgetReady, otherwise null. |

The total is required at creation, so ordinary F3-created groups always have a
configured total. Legacy/unconfigured trusted storage must fail closed in
planning rather than inventing a total. No invitation token, email, interest
history or unsaved schedule is included in GroupDetail. Unknown/repeated query
keys on detail or invitation/mutation routes return `400`.

### `PUT /groups/{groupId}/budget`

Creator-only request:
`{ "totalBudgetVnd": 600000, "expectedRevision": 3 }`.

Return `200` with updated GroupDetail. Ordinary members receive `403`, even if
they know the creator ID. Apply the revision behavior below; no member cap changes.

### `PUT /groups/{groupId}/members/{memberId}/cap`

Request: `{ "capVnd": 200000, "expectedRevision": 3 }`.

- The path memberId must identify the authenticated caller's current membership
  in this group. A current member targeting anyone else receives `403`, including
  the creator targeting another member. Check this before any budget write.
- Set only that member's cap; null is not accepted by this endpoint. An unset
  initial cap must be explicitly configured, including explicit zero if desired.
- Return `200` with updated GroupDetail. Do not accept a caller/owner identity
  or change the total, another cap or membership as a side effect.

### Revision and current-budget behavior

- The two PUT routes require positive integer expectedRevision. Atomically
  compare it with current revision; stale values return `409` and currentRevision
  without applying any field. Clients reload and ask the user to reapply changes.
- A successful changed total/cap increments revision exactly once. An unchanged
  value with a current revision returns `200` without incrementing. A stale retry
  still returns `409`; it never overwrites a later edit.
- Each new membership also increments revision exactly once. Invitation changes
  and active-session selection do not increment the group budget revision.
- A new null-cap member makes budgetReady false immediately. A lowered total or
  cap can make a later Save fail; the UI must warn rather than silently restoring
  earlier budgets. Saving uses current group data, not client/model amounts.
- Do not modify a previously saved schedule or share an existing private draft
  as a side effect. Validation-at-save remains F6's responsibility; a prior saved
  schedule is not a guarantee that it still fits changed budgets.
- A run retains the group resolved when it started. Switching the active group
  does not retarget it. Recheck current membership/readiness before continuing
  after confirmation; apply current budgets at Save, as F4/F6 require.

### Invitations

`POST /groups/{groupId}/invitations` has no body and is creator-only. Generate
a cryptographically random 32-byte base64url token without padding. Store only
its cryptographic hash, group, createdAt, expiresAt and revocation state.

Return `201` with `invitationUrl`, `createdAt`, `expiresAt`. The URL uses the
configured frontend origin and `/join#token=<token>`; the frontend extracts the
fragment, clears it from visible history, keeps it only in memory and submits it
in an API JSON body after sign-in and explicit confirmation. Do not put it in
query strings, localStorage, analytics or return URLs. If sign-in navigation
loses the in-memory token, ask the user to reopen the original invitation.

- expiresAt is createdAt plus exactly seven 24-hour days. It is invalid when
  now is equal to or later than expiresAt, using the backend UTC clock.
- At most one invitation is active per group. Creation replaces/revokes any
  prior link atomically; retries are not idempotent and must not be automatic.
- Do not return plaintext tokens from later group reads. The creator may generate
  a replacement if the creation response is lost.
- `DELETE /groups/{groupId}/invitations/current` is creator-only, has no body
  and returns `204`, including when no active invitation remains. It prevents
  future joins; it does not remove accounts that already joined.

`POST /group-invitations/accept` accepts `{ "token": "<invitation-token>" }`.
The token must be a string of exactly 43 base64url characters; malformed input
returns `400`. With a valid active token, atomically join the session account,
then return `201` and GroupDetail, or `200` and the existing GroupDetail if
already a member. Do not reset an existing cap or increase revision on a repeat.

Unknown, expired and revoked well-formed tokens share one nondisclosing `404`
response. Validate token availability before returning an existing membership.
Concurrent acceptance and revocation must serialize: a join authorized before
revocation commits may succeed; no later acceptance of that revoked token does.
No GET request, link preview or anonymous visit changes membership. A token lets
a signed-in user join only its stored group, never select another group or user.

### Active group

- `GET /me/active-group` returns `200` with `{ "groupId": null }` or the current
  membership-checked ID. Clear an invalid/stale selection and return null.
- `PUT /me/active-group` accepts `{ "groupId": "<group-id>" }` or null to clear.
  A nonmember selection returns `403` without changing the previous selection;
  an unknown group returns `404`. Success returns `200` with the selected value.
- The choice belongs to the authenticated server session. New sessions start
  unselected; tabs sharing a session share the selection. The UI displays it
  clearly and refreshes it before starting a run. Selection does not join a group.
- Allow selecting an incomplete group to finish configuration, but disable group
  planning while not ready. F4/tools still receive the server-resolved group;
  do not add a model-supplied groupId or bypass membership validation.

### Budget interpretation and retries

For a group with configured caps, each person's computed schedule total must be
within their own cap **and the lowest cap of all current group members**. The
sum of every member's computed total must be within totalBudgetVnd. Caps and the
group total apply to the whole schedule, not a daily amount or a remaining wallet.

Example: caps 200000/350000 and a group total of 600000 limit both people to
200000 each. With a group total of 300000, spending 200000 each fails the total
check even though both pass the cap check. Do not derive the total from the sum
of caps, divide it into replacement caps, or reject a configured total simply
because it exceeds the sum of caps.

Read requests have no membership/budget effects. Acceptance of a still-valid
link and invitation revocation have the repeat behavior above. PUT retries use
revision checks; group/invitation creation has no automatic retry guarantee.

## Data

- Group: opaque ID, name, creator account reference, total budget, revision,
  created timestamp. Names need not be globally unique.
- Membership: group/account reference, nullable cap and joined timestamp. Enforce
  a unique (group, account) key; the creator is also a member.
- Invitation: token hash, group reference, created/expiry/revocation metadata;
  enforce at most one active record per group and never persist plaintext tokens.
- Active group: session-held group reference, validated against membership on use.
- Compute readiness and the minimum from authoritative current memberships;
  do not store client-computed budget summaries as authority.
- Use PostgreSQL transactions/concurrency control so joins, revision comparisons
  and invitation rotation cannot partially succeed. Persistence design is later
  implementation work; this document does not authorize running migrations.
- All current members may see the group's display names and caps. Outside users
  receive neither; model input/logs must follow F4's aliases and privacy rules.

## Errors

All application error bodies use `application/problem+json` with project-required
type, title, status, nonempty safe detail and instance (request path, excluding
token/body/query data). These are project conventions, not claims that RFC 9457
requires every member. HTTP/body statuses agree. Validation errors add `errors`,
a dictionary of field names to nonempty message arrays. Conflict errors add
currentRevision where applicable. Clients use type/status/field keys, not exact
English message text. Never return a token, exception, SQL or stack trace.

| Condition | Status | Problem type suffix under `urn:travel-planner:problem:` |
| --- | --- | --- |
| Malformed body/query, unknown/duplicate property, wrong JSON type, invalid token syntax | 400 | `invalid-request` |
| No valid session | 401 | `authentication-required` |
| Nonmember, noncreator management, or editing another member's cap | 403 | `group-access-denied` |
| Invalid CSRF token or disallowed Origin | 403 | `csrf-validation-failed` |
| Unknown group | 404 | `group-not-found` |
| Unknown, expired or revoked well-formed invitation | 404 | `invitation-unavailable` |
| Stale group revision | 409 | `group-revision-conflict` |
| Unsupported JSON mutation media type | 415 | `unsupported-media-type` |
| Invalid name or out-of-range money | 422 | `validation-failed` |
| Unexpected application failure | 500 | `internal-error` |

Missing caps are a successful group configuration state, not a GET error. Group
planning must be blocked with a visible budget-not-configured reason; F6 already
defines `budget-not-configured` under its `422` schedule-validation response.
F4's future detailed contract must specify its pre-run not-ready error before
implementation; this F3 spec does not silently change F4's response catalog.

## Acceptance

### AC1 — Create and read a group

A signed-in account creates a group and receives 201/Location, one creator
membership, revision 1, its exact total, null cap and budgetReady false. Its list
contains the group; an unrelated account's list does not. Check JSON types/body,
pagination, content type and persistence across a new read, not only statuses.

### AC2 — Invitation works across accounts

The creator generates a link. Opening it or signing in does not join. A second
account explicitly accepts, receives 201, and appears exactly once with null cap
and one revision increment. Reaccepting the valid link returns 200 without a new
membership or reset cap. Exercise the actual frontend sign-in/confirmation flow.

### AC3 — Expiry, rotation and revocation

Use a fake UTC clock to test just-before expiry and exact expiry. Unknown,
expired and revoked tokens return the same 404 problem type without group data.
A replacement invalidates the old link. Revoking twice returns 204 and does not
remove existing members. Concurrent accepts create one membership; acceptance
racing revocation follows the documented transaction ordering.

### AC4 — Self-only caps, including creator restrictions (P1)

Two separate HTTP clients set their own caps. Each tries to PUT the other's cap,
including the creator editing an ordinary member: all receive 403
group-access-denied, no amount/revision changes, and a subsequent authorized GET
proves the original value remains. Forged account/owner JSON fields return 400.

### AC5 — Creator-only total and missing caps

The creator changes the total; an ordinary member gets 403 with unchanged state.
One null cap keeps planning unavailable. After all caps are explicitly set,
budgetReady becomes true and the minimum is exact. Zero cap/total are configured
values. Fractional, negative, excessive and null submitted amounts fail safely.

### AC6 — Cap minimum and group total integration

With caps 200000/350000, prove F6 rejects a 250000 spend for the second member
despite their higher own cap. With total 300000, prove 200000 each fails the group
total. Costs come from code/catalog, never caller-supplied amounts. A late null-cap
join blocks planning; Save reevaluates changes made after draft generation.

### AC7 — Active selection and access isolation

A member in two groups can select either; an outsider/unknown selection returns
403/404 and preserves the prior selection. Clearing returns null. A new session
starts unselected. A run binds its initial group and does not switch when a tab
changes active selection. Direct tool arguments cannot override its identity.

### AC8 — Concurrency and retry safety

Two cap/total requests with the same expected revision cannot both apply a
changed value: one succeeds, one returns 409/currentRevision. Verify no partial
update or lost write. Joining also makes an older expectedRevision stale.
Unchanged current-value PUT does not bump revision. Failed operations leave all
other members' caps and the total untouched.

### AC9 — Authentication, CSRF and safe errors

HTTP tests cover every error type in Errors with its body status/type, headers
and relevant field errors. Anonymous APIs return 401, not redirects. Missing CSRF
and disallowed Origin fail without writes. Use a fake store failure for 500;
never add a debug endpoint. Assert responses/logs do not disclose tokens, emails,
SQL or exceptions. Infrastructure rejection before routing is outside this API.

### AC10 — Group boundaries and draft privacy

Outsiders cannot read budgets or manage invitations. Ordinary members cannot
create/revoke links. All membership/budget operations leave private drafts hidden;
only the existing F5/F6 confirmation and Save flow can publish a schedule.

## Constraints

- Use the declared ASP.NET Core, React/TypeScript, EF Core/PostgreSQL stack and
  repository checks. No new dependency or migration execution is authorized.
- Keep ownership/budget rules in backend domain/application logic, with HTTP
  parsing/errors in WebApi and storage/transactions in Infrastructure.
- Tests use controlled accounts, cookie sessions, clocks and stores, without
  model calls, production services or real credentials.
- Invitation links are sensitive user-generated access data; redact accept-body
  tokens and creation-response links from logs/traces, and do not commit real
  invitation URLs as examples or evidence.
- Cross-spec follow-up: specify F4's not-ready pre-run failure in a reviewed
  contract; keep F6's current-budget Save enforcement and F8's member access.
- This is a specification only. No API, database schema, executable test or
  deployment result is claimed implemented or verified by this document.
