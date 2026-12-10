# Feature 3 API contract — `DELETE /groups/{groupId}/invitations/current`

See the [shared F3 conventions](README.md).

## Request

- Authentication: enabled account with a valid session, current membership,
  and creator role.
- Headers: `X-CSRF-TOKEN`, valid `Origin` when present, and required
  `Idempotency-Key` UUID.
- Path: `groupId` is a UUID.
- Query/body: none.

## Processing and response

Revoke the group's current unrevoked invitation, if one exists. If there is no
current invitation, succeed without a state change. Existing memberships are
never removed. Invitation revocation does not increment group revision.

- `204 No Content`, with no response body.
- `Cache-Control: no-store`.

## Errors

- `400`: unknown query, invalid idempotency key, or unexpected request body.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure or caller is a current noncreator.
- `404`: group does not exist or caller is not a member.
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `500`: unexpected failure.

## Retries

A matching retry returns the original `204`. Repeating under a new key when no
invitation exists is also a successful no-op.
