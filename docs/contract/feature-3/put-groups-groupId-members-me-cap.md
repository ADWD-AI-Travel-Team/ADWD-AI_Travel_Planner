# Feature 3 API contract — `PUT /groups/{groupId}/members/me/cap`

See the [shared F3 conventions](README.md). The target is always derived from
the authenticated session; this route accepts no member/account identifier.

## Request

- Authentication: enabled account with a valid session and current membership
  in `{groupId}`.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Path: `groupId` is a UUID.

```json
{
  "capVnd": 200000,
  "expectedRevision": 4
}
```

Both fields are required. `capVnd` is an integer from 0 through 1,000,000,000
or explicit `null`. `null` clears the caller's cap and makes the group not ready
until that member sets a numeric cap again. The creator's initial cap is null.
`expectedRevision` is a positive integer. Any `accountId`, `memberId`, or
other property is rejected.

## Processing and response

After authorization and matching idempotency-receipt lookup, compare
`expectedRevision` with the current group revision. If stale, do not write.
With a current revision, update only the caller's membership. Increment the
revision once only when the cap changes, including clearing a numeric cap to
null; sending the current value is a successful no-op.

- `200 application/json`: the updated [`GroupDetail`](README.md#groupdetail).
- `Cache-Control: no-store`.

## Errors

- `400`: malformed JSON, unknown property/query, invalid idempotency key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure.
- `404`: group does not exist or caller is not a member.
- `409 stale-revision`: `currentRevision` extension contains the current
  revision; no write occurs.
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `422 invalid-amount`: cap is not an integer in the allowed range.
- `500`: unexpected failure; cap/revision/receipt remain atomic.

## Retries and concurrency

A matching retry replays the original response before stale-revision checking.
Concurrent changed cap writes at one revision yield one success and one
`409`. A same-value write at the current revision returns `200` and leaves the
revision unchanged.
