# F3 - Groups, invitations and spending caps

Status: reviewed product decisions; API contracts drafted; implementation pending | Owner: Nhan - Feature of: AI Travel Planner

This specification records the user's selected product and API decisions. The endpoint contracts are in [`docs/contract/feature-3/`](../contract/feature-3/). No implementation, migration, or completed test is implied.

## Goal

Let signed-in members form groups by invitation, configure a group total and set only their own caps, supplying trusted membership/budgets to planning and Save.

## Out of scope

Ownership transfer, kicking/leaving/deleting groups, email/SMS delivery, public group discovery, chat, payments/bill splitting, agent orchestration, draft publication or collaborative editing.

## Flow

Happy path:

1. A member creates a named group and configures its total; the creator membership starts with an unset cap. A group may contain only its creator, which supports planning alone.
2. The creator generates and shares an invitation link.
3. A second account signs in, opens the link and explicitly confirms Join.
4. Each member sets their own cap while the creator manages the total.
5. The member selects a suitable group as active and completes budget configuration. A group can be reused for multiple plans; each plan gets its own planning session and remains bound to the group/membership context resolved when it starts.
6. F4 uses trusted bound context; final F6 Save checks current members/caps/total.

## Contract

The normative shared rules and endpoint request/response schemas are in
[`docs/contract/feature-3/README.md`](../contract/feature-3/README.md) and its
linked endpoint contracts. They define group creation/list/detail, total and
self-cap updates, invitation preview/create/revoke/accept, and session-bound
active-group selection. The former deferred-contract note is superseded.

## Data

Group data: ID/name/creator/total/revision/created time. Names are 1–80 Unicode
characters after trimming; VND total and member caps are integers from 0 to
1,000,000,000. Membership: group/account, nullable cap/joined time, unique pair;
creator is a member. A group has at most 8 members including its creator. A
one-member group is valid. Each member can clear their own cap with explicit
`null`; this makes the group not ready until that cap is configured again and
increments revision when it changes. A group may be used by multiple F4/F7 planning sessions
over time; each planning session has one bound group and its own
membership/budget snapshot. Changing the active group never retargets an existing
session. Invitations contain a token hash and expiry/revocation metadata with at
most one active link; the raw token is delivered in a URL fragment and is never
stored as plaintext. Active selection is session-bound and rechecked. Readiness
and minimum cap derive from current trusted members, not client summaries.
PostgreSQL transactions protect joins/revisions/link rotation; members can see
display names, roles, and caps but not email or joined time. Mutation receipts
are scoped by account, operation, and key for 24 hours; their response payloads
are encrypted at rest so invitation-token retries can replay safely. Model/log
identity follows F4 aliases.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process. Group-only planning is a team scope decision and is narrower than the course brief's individual-or-group planning scope; obtain product-owner/instructor confirmation before claiming full scope compliance.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| No valid session or disabled account | Sign in or contact support | 401, no writes |
| Invalid CSRF/Origin | Retry securely | 403, no writes |
| Current member lacks creator permission | Permission denied | 403; no state change |
| Caller is not a group member or invitation is invalid | Resource unavailable | Nondisclosing 404 |
| Bad JSON/unknown property | Correct the request | 400 |
| Invalid name/amount or stale budget revision | Correct or reload | 422 for invalid values; 409 for stale revision; no overwrite |
| Group has 8 members | Invitation cannot add another member | 409; no membership or revision change |
| Unset cap/total | Finish budget setup | Group can be read/edited; F4/F7 planning creation is blocked |
| Unexpected persistence failure | Safe retry guidance | Rollback, no orphan group/membership or plaintext token |

Exact Problem Details types, error codes, precedence, and endpoint response
bodies are normative in the linked contracts.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Explicit initial group state and one-member group

A creates a 600000 VND group and gets 201 with exactly one creator membership, revision=1 and null cap. A one-member group is valid but not ready until its creator sets a cap. The group is absent from an outsider group list.

### AC2 - Join confirmation and replay

Opening a link or previewing it does not join. Explicitly accepting a valid link adds B once; repeating it returns the existing group without a second membership or resetting an already configured cap. The same link may add other accounts while valid and while capacity remains.

### AC3 - Expired/revoked links

A link created 2026-12-05T00:00:00Z expires exactly 2026-12-12T00:00:00Z; acceptance at expiry returns 404 without joining. Revoked/replaced links also fail; revocation does not remove existing members.

### AC4 - Self-only caps including creator

The cap operation targets the authenticated member only and accepts no member/account ID. If A submits an unknown `memberId` property while attempting to change B's cap, it gets 400; B's cap and group revision remain unchanged. B uses the same self-only route for their own cap.

### AC5 - Null differs from zero

One null cap means budgetReady=false. Once everyone explicitly configures a cap, including 0, budgetReady=true and the minimum can be 0. A member can unset only their own cap with null; this makes the group not ready and increments revision if the value changed. An ordinary member changing the total gets 403 and leaves it unchanged.

### AC6 - Lowest cap and total are independent

Caps 200000/350000 and total 600000 reject a plan where the second member spends 250000 despite their larger own cap. Total 300000 also rejects spending 200000 each; neither rejected plan is shared.

### AC7 - Active selection is not authority and a group supports multiple plans

A selected G1 but does not belong to G2: selecting G2 returns 403 and keeps G1. Changing to another valid active group does not retarget an existing G1 run or its budgets/members.

After G1 is bound to one F4 or F7 planning session, the same authorized members may start another planning session using G1. The new session is distinct and binds its own context; a one-member G1 can be reused for multiple solo plans.

### AC8 - Concurrent writes cannot silently overwrite

A cap=200000 at revision 4 receives concurrent changes to 250000 and 300000 with expectedRevision=4: exactly one 200 and one 409. Final revision is 5 and cap equals the winning request, without partial writes.

### AC9 - Rejected writes preserve state

A valid mutation body with missing CSRF/disallowed Origin gets 403 without changing group/caps/revision. Group creation failing before commit leaves no orphan membership/group or token/password/SQL in the response.

### AC10 - Group operations do not publish drafts

Noncreator B creating/revoking a link gets 403 and leaves the link unchanged. Joining, changing caps/total or selecting a group never exposes A private draft to B or the shared schedule list.

### AC11 - Capacity and member visibility

A group with 8 memberships including its creator rejects a ninth new account with
409 and leaves membership and revision unchanged. A current member can see each
member's display name, role, and cap, including which row is their own; responses
contain no email, account ID, or joined time. An outsider cannot retrieve group
details. A creator cannot create/rotate an invitation when the group is already
full; the existing link state and revision remain unchanged.

### AC12 - Invitation token and retry protection

Invitation preview is read-only and does not add membership. The returned
invitation URL puts the secret in its fragment; the browser sends it to the API
only in a JSON body after preview/explicit user action. The database stores only
the token hash. An authorized retry with the same idempotency key and request
replays the original response for 24 hours from an encrypted receipt; no token
appears in logs, traces, or plaintext database fields.

## Constraints

Use current layers/stack and controlled sessions/clocks/stores in tests. No live model or production credentials are required. Redact invitation bodies/URLs from logs, traces and committed evidence. Keep advanced group lifecycle out of this iteration. A disabled account cannot call F3; its membership remains and counts toward capacity. A disabled creator is not replaced; other active members may use a ready group, but creator-only operations remain unavailable.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F2 | Cookie session/CSRF/Origin and current account/display name, not caller identity fields. |
| F4/F7 | Server-held active group/readiness, no model-supplied group/user IDs; one group per planning session, with groups reusable across sessions. Reject an unready group with `422 budget-not-configured` before creating a run/draft. |
| F6 | Own cap plus lowest current cap and whole-schedule total, not daily allowances; every plan is group-bound. A membership change after planning starts returns `409 planning-context-changed`; cap/total changes are checked against current values and budget violations remain F6 `422` validation failures. |
| F5/F8 | Invitation/budget actions neither share drafts nor rewrite validated schedules. |

## Decisions and remaining approval

| State | Decision or unresolved item |
| --- | --- |
| User-selected | Group-only planning; solo uses a one-member group; group reuse; max 8 members including creator; visible display name/role/cap only; multi-use seven-day invitation; revision/no-op and `expectedRevision`; readiness gate; VND 0–1 billion; active-group revalidation; no creator transfer; 24-hour idempotency receipts. |
| User-selected security details | Fragment-based invite URL; POST the token only after preview/explicit action; hash-only invitation storage; encrypted idempotency response receipt for 24-hour safe replay; self-cap route uses `/members/me/cap`; disabled creator does not block other active members from using a ready group. |
| Remaining product approval | Group-only scope is narrower than the course brief's individual-or-group planning scope; obtain product-owner/instructor confirmation before claiming full scope compliance. |

The contracts are documentation targets only; they do not claim implementation,
migration, or test completion. No other group lifecycle is implied.
