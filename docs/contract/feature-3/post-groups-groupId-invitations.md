# Feature 3 API contract — `POST /groups/{groupId}/invitations`

See the [shared F3 conventions](README.md).

## Request

- Authentication: enabled account with a valid session, current membership,
  and creator role.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Path: `groupId` is a UUID.
- Body: `{}`; no other properties are accepted.

## Processing and response

Generate a cryptographically random 32-byte token, store only its SHA-256 hash,
and set `expiresAt` to exactly seven days after server-generated `createdAt`.
In one transaction, revoke any prior unrevoked invitation and create the new
invitation. Invitation creation/revocation does not change group revision.
When the group already has 8 members, return `409 group-full` and do not create
a link.

- `201 application/json`

```json
{
  "invitationId": "c0a80101-0000-4000-8000-000000000011",
  "invitationUrl": "https://app.example/group-invitations#token=<43-char-secret>",
  "expiresAt": "2026-12-12T00:00:00Z"
}
```

`invitationUrl` uses the configured frontend origin and fragment format in the
[shared contract](README.md#invitation-resources). Return the raw token only in
this response. Do not log the body or URL. `Cache-Control: no-store`.

## Errors

- `400`: malformed JSON, unknown property/query, invalid idempotency key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure or caller is a current noncreator.
- `404`: group does not exist or caller is not a member.
- `409 group-full`: membership count is 8.
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `500`: unexpected failure; invitation rotation is atomic.

## Retries

A matching retry within 24 hours returns the original `201` and same URL.
The receipt response is encrypted at rest with a key held outside the database;
the invitation row still stores only the token hash. Repeating with a different
live-key body returns `409`.
