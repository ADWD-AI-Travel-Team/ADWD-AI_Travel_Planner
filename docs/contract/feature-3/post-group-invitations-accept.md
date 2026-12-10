# Feature 3 API contract — `POST /group-invitations/accept`

See the [shared F3 conventions](README.md).

## Request

- Authentication: enabled account with a valid session.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Query parameters: none.

```json
{ "token": "43-character-base64url-invitation-secret" }
```

`token` is required. Do not accept `groupId`, `accountId`, `memberId`, cap, or
creator identity from the client.

## Processing and responses

Validate token, expiry (`now >= expiresAt` is expired), revocation, active
group, and account status. Opening or previewing a link never joins. Serialize
the capacity check and membership insert in one transaction.

- `201 application/json`: a new membership was created; return the resulting
  [`GroupDetail`](README.md#groupdetail). The new cap is null and revision
  increments exactly once.
- `200 application/json`: caller is already a member; return current
  `GroupDetail` without inserting another membership, resetting its cap, or
  incrementing revision.
- `Cache-Control: no-store`.

Check existing membership before capacity: an existing member can replay a
still-valid invitation even when the group has since reached capacity. A
different new account cannot join a full group.

## Errors

- `400`: malformed JSON, unknown property/query, invalid idempotency key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure.
- `404 invitation-unavailable`: unknown, expired, revoked, or unavailable
  invitation; do not reveal which condition failed.
- `409 group-full`: a new membership would exceed 8 total members.
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `422 invalid-token-format`: token shape is invalid.
- `500`: unexpected failure; membership and revision remain atomic.

## Retries

A matching key/body retry replays its original `200` or `201`. A new key and
the same valid invitation for an existing member returns `200`. The same
invitation may add multiple distinct accounts while valid and while capacity
remains.
