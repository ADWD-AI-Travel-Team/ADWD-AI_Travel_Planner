# Feature 3 API contract — `POST /group-invitations/preview`

See the [shared F3 conventions](README.md).

## Request

- Authentication: optional; preview does not join the group.
- Headers: `Content-Type: application/json` recommended.
- CSRF and `Idempotency-Key`: not required because this operation is read-only.
- Query parameters: none.

```json
{ "token": "43-character-base64url-invitation-secret" }
```

`token` is required and must be a 43-character base64url string. The frontend
reads it from the invitation URL fragment and sends it in this POST body; it
must not put the token in a query string, path, or analytics event.

## Processing and response

Validate the token hash and current invitation/group state. Do not create a
membership, change active group, or increment revision.

- `200 application/json`

```json
{
  "groupName": "Saigon Weekend Crew",
  "memberCount": 4,
  "maxMembers": 8,
  "expiresAt": "2026-12-12T00:00:00Z",
  "joinAvailable": true
}
```

If the group is full, return the same response with `joinAvailable: false`.
Return no group ID, member list, email, cap, total budget, or token.
`Cache-Control: no-store`.

## Errors

- `400`: malformed JSON, unknown property/query.
- `404 invitation-unavailable`: malformed-length-valid but unknown, expired,
  revoked, or unavailable token; use the same response for each.
- `422 invalid-token-format`: token does not have the required format.
- `500`: unexpected failure.

## Retries

Read-only and safe to repeat. A preview never accepts an invitation. The user
must explicitly confirm Join, which invokes
[`POST /group-invitations/accept`](post-group-invitations-accept.md).
