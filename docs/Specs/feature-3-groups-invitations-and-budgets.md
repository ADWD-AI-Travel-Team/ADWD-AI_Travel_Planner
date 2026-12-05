# F3 - Groups, invitations and spending caps

Status: draft for continued review | Owner: Nhan - Feature of: AI Travel Planner

This revision carries the reviewed Vietnamese structure and concise acceptance wording into English. It does not claim implementation or completed tests; wire/integration proposals remain identified in Decisions / Open Questions.

## Goal

Let signed-in members form groups by invitation, configure a group total and set only their own caps, supplying trusted membership/budgets to planning and Save.

## Out of scope

Ownership transfer, kicking/leaving/deleting groups, email/SMS delivery, public group discovery, chat, payments/bill splitting, agent orchestration, draft publication or collaborative editing.

## Flow

Happy path:

1. A member creates a named group with a total; the creator membership starts with an unset cap.
2. The creator generates and shares an invitation link.
3. A second account signs in, opens the link and explicitly confirms Join.
4. Each member sets their own cap while the creator manages the total.
5. The member selects the active group and completes budget configuration.
6. F4 uses trusted bound context; final F6 Save checks current members/caps/total.

## Contract

- [POST /groups](../contract/endpoints/f3-create-group.md)
- [GET /groups](../contract/endpoints/f3-list-groups.md)
- [GET /groups/{groupId}](../contract/endpoints/f3-group-detail.md)
- [PUT /groups/{groupId}/budget](../contract/endpoints/f3-update-group-budget.md)
- [PUT /groups/{groupId}/members/{memberId}/cap](../contract/endpoints/f3-update-own-cap.md)
- [POST /groups/{groupId}/invitations](../contract/endpoints/f3-create-invitation.md)
- [DELETE /groups/{groupId}/invitations/current](../contract/endpoints/f3-revoke-invitation.md)
- [POST /group-invitations/accept](../contract/endpoints/f3-accept-invitation.md)
- [GET /me/active-group](../contract/endpoints/f3-get-active-group.md)
- [PUT /me/active-group](../contract/endpoints/f3-set-active-group.md)

Each operation has one Request / Responses / Errors / Lists / Retries / Versions document. Shared or externally owned operations are referenced rather than redefined here. [Shared schemas and business rules](../contract/shared-schemas.md) apply.

## Data

Group data: ID/name/creator/total/revision/created time. Membership: group/account,
nullable cap/joined time, unique pair; creator is a member. Invitations contain
hashes and expiry/revocation metadata with at most one active link, never stored
plaintext tokens. Active selection is session-bound and rechecked. Readiness and
minimum cap derive from current trusted members, not client summaries. PostgreSQL
transactions protect joins/revisions/link rotation; members can see group display
names/caps but outsiders cannot. Model/log identity follows F4 aliases.

These describe storage responsibility/invariants, not proof that the current schema already supports them. Migrations/dependencies require the repository approval process.

## Errors

| Condition | User-visible outcome | System behavior |
| --- | --- | --- |
| No session/invalid CSRF | Sign in or retry securely | 401/403, no writes |
| Editing another cap or noncreator management | Permission denied | 403 even for creator editing another cap |
| Bad fields/token or expired link | Correct input/link unavailable | 400/422 validation or nondisclosing 404 |
| Stale budget revision | Reload and review | 409/currentRevision, no overwrite |
| Unset cap | Configuration incomplete | GET succeeds, group planning blocked; never infer a cap |
| Unexpected persistence failure | Safe retry guidance | Rollback, no orphan group/membership or leaked tokens |

Exact bodies/headers/status/type or CLI exit semantics belong to the linked operation contracts. Do not invent a conflicting error policy here.

## Acceptance

Each criterion states an observable pass/fail condition. A failure means the feature is not yet accepted, not permission to waive a requirement. These are not claims of executed tests. Example labels/amounts are controlled examples rather than real-world venue verification.

### AC1 - Explicit initial group state

A creates a 600000 VND group and gets 201 with exactly one creator membership, revision=1 and null cap. The group is not ready and is absent from an outsider group list.

### AC2 - Join confirmation and replay

Opening a link/signing in alone does not join. Explicitly accepting a valid link adds B once; repeating it returns the existing group without a second membership or resetting an already configured cap.

### AC3 - Expired/revoked links

A link created 2026-12-05T00:00:00Z expires exactly 2026-12-12T00:00:00Z; acceptance at expiry returns 404 without joining. Revoked/replaced links also fail; revocation does not remove existing members.

### AC4 - Self-only caps including creator

With A cap=200000 and B=350000, A, even as creator, changing B to 900000 gets 403; B cap and revision remain unchanged. B changing A has the same result.

### AC5 - Null differs from zero

One null cap means budgetReady=false. Once everyone explicitly configures a cap, including 0, budgetReady=true and the minimum can be 0. An ordinary member changing the total gets 403 and leaves it unchanged.

### AC6 - Lowest cap and total are independent

Caps 200000/350000 and total 600000 reject a plan where the second member spends 250000 despite their larger own cap. Total 300000 also rejects spending 200000 each; neither rejected plan is shared.

### AC7 - Active selection is not authority

A selected G1 but does not belong to G2: selecting G2 returns 403 and keeps G1. Changing to another valid active group does not retarget an existing G1 run or its budgets/members.

### AC8 - Concurrent writes cannot silently overwrite

A cap=200000 at revision 4 receives concurrent changes to 250000 and 300000 with expectedRevision=4: exactly one 200 and one 409. Final revision is 5 and cap equals the winning request, without partial writes.

### AC9 - Rejected writes preserve state

A valid mutation body with missing CSRF/disallowed Origin gets 403 without changing group/caps/revision. Group creation failing before commit leaves no orphan membership/group or token/password/SQL in the response.

### AC10 - Group operations do not publish drafts

Noncreator B creating/revoking a link gets 403 and leaves the link unchanged. Joining, changing caps/total or selecting a group never exposes A private draft to B or the shared schedule list.

## Constraints

Use current layers/stack and controlled sessions/clocks/stores in tests. No live model or production credentials are required. Redact invitation bodies/URLs from logs, traces and committed evidence. Keep advanced group lifecycle out of this iteration.

Do not assert compatibility with the current database without checking it. Do not weaken assertions or validator rules for green checks. Behavior changes require contract review before tests/code. No automatic commit, push, PR, protection change, migration execution or deployment is authorized by this documentation revision.

## Dependencies / Integration

| Dependency | Responsibility and boundary |
| --- | --- |
| F2 | Cookie session/CSRF/Origin and current account/display name, not caller identity fields. |
| F4 | Server-held active group/readiness, no model-supplied group/user IDs. |
| F6 | Own cap plus lowest current cap and whole-schedule total, not daily allowances. |
| F5/F8 | Invitation/budget actions neither share drafts nor rewrite validated schedules. |

## Decisions / Open Questions

| State | Decision or unresolved item |
| --- | --- |
| Selected | Creator-only total/link, self-only cap, null versus zero, multiple groups/session selection, reusable seven-day invitations. |
| Technical proposals | Money bound 1 billion, revision/no-op semantics, token hash/fragment protocol and detailed per-operation mappings remain reviewable. |
| Integration | F4 pre-run not-ready error and current-budget behavior after joins/cap changes need reconciliation. |
| Open | Maximum members/group is not specified; no additional membership lifecycle is implied. |

Proposals are not completed implementation or automatically approved changes to another feature. Resolve pending items before relying on them in executable contracts.
