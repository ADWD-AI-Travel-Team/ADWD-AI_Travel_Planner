# F10.6 companion mutual matches and group invitations contract

Status: implemented in this branch. See [feature spec](../../Specs/feature-10-6-companion-matches-and-group-invites.md).

## Endpoints

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `POST` | `/me/companions/{memberId}/interest` | Express interest in an opted-in, non-blocked member. Returns `{ memberId, status: "pending" \| "matched" }`. | Member session + CSRF + Origin |
| `DELETE` | `/me/companions/{memberId}/interest` | Withdraw caller's interest (`204`). | Member session + CSRF + Origin |
| `GET` | `/me/companions/matches` | List mutual matches and exchanged F3 group invitations. | Member session (must be opted in) |
| `POST` | `/me/companions/{memberId}/group-invitations` | Send an F3 travel-group invitation (`{ groupId }`) to a **mutually matched** companion. | Member session + CSRF + Origin |

All responses set `Cache-Control: no-store`.

## Rules

- `POST /me/companions/{memberId}/group-invitations` reuses F3 `IGroupService.CreateOrRotateInvitationAsync` and returns `201` with `{ inviteId, groupId, groupName, invitationUrl, expiresAt }`.
- Calling `group-invitations` without a mutual match returns `409`.
- If either party opts out or becomes mutually blocked, match entries and invitations are hidden (`404` on mutations).
