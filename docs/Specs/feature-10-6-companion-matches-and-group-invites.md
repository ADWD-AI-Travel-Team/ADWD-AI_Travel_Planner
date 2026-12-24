# F10.6 Companion mutual matches and travel-group invitations

Status: approved · Owner: team · Feature of: AI Travel Planner

## Goal

After two opted-in members discover each other via [F10.3](./feature-10-3-companion-discovery-opt-in.md) and [F10.4](./feature-10-4-ai-companion-match-scores.md), allow them to take a safe, explicit next step: **mutual interest** followed by an **invitation to an existing F3 travel group**, moving cleanly from *"matched"* to *"planning a trip together in HCMC"*.

This feature is deliberately separate from F10.3 and F10.4: reading discovery cards or viewing a match score **never** creates interest, a match, or a group invitation.

## Scope

### In

- Explicit one-way interest (`POST /me/companions/{memberId}/interest`) and withdrawal (`DELETE /me/companions/{memberId}/interest`).
- Mutual match detection: two members are **matched** only when both have active interest rows pointing at each other, both are active, both have `optedIn: true`, and no [F10.5](./feature-10-5-blocking-and-reporting.md) block exists in either direction.
- Listing current mutual matches (`GET /me/companions/matches`), including any active group invitations exchanged between the matched pair.
- Sending an invitation to an existing F3 travel group (`POST /me/companions/{memberId}/group-invitations`) **reusing** F3 `IGroupService.CreateOrRotateInvitationAsync`.

### Out

- Direct messaging, 1-to-1 chat, or revealing emails/phone numbers/exact locations.
- Automatic matching based on AI score or automatic group joining without accepting the F3 invitation.
- Sending a group invitation to someone who has not mutually matched.

## Flow

1. Member A expresses interest in opted-in Member B (`POST /me/companions/{memberId}/interest`).
   - If B has not expressed interest yet, status is `"pending"`.
   - If B has already expressed interest, status is `"matched"`.
2. Either member may open **Matches** (`GET /me/companions/matches`).
3. A matched member selects one of their own existing F3 travel groups and clicks **Invite to group** (`POST /me/companions/{memberId}/group-invitations`).
4. The server calls F3 `IGroupService.CreateOrRotateInvitationAsync` and records the invitation reference in `companion_group_invitations`.
5. The matched companion sees the pending invite inside **Matches** and accepts it via the existing F3 `/group-invitations#token=...` flow.
6. If either member opts out, withdraws interest, or blocks the other, the match and its displayed invitations are immediately hidden.

## Data

- `companion_interests`: `(sender_account_id, target_account_id, created_at)` composite PK, check `sender_account_id <> target_account_id`, FKs to `AspNetUsers.id` (`RESTRICT`).
- `companion_group_invitations`: `(invite_id PK, sender_account_id, target_account_id, group_id, group_name, invitation_url, expires_at, created_at)` with FKs to `AspNetUsers.id` and `groups`.

## Errors

- `401`: no valid session.
- `403`: missing/invalid CSRF token, disallowed Origin, or caller is not authorized to invite to the selected F3 group.
- `404`: target member unavailable, opted out, or mutually blocked (no state leakage).
- `409`: caller is not opted in (for interest/matches) or members are not mutually matched (for group invitations).
- `400`: malformed IDs, self-interest, or unknown JSON properties.
