# Feature 3 API contract — `PUT /groups/{groupId}/budget`

See the [shared F3 conventions](README.md).

## Request

- Authentication: enabled account with a valid session, current group
  membership, and creator role.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Path: `groupId` is a UUID.

```json
{
  "totalBudgetVnd": 600000,
  "expectedRevision": 4
}
```

Both fields are required. `totalBudgetVnd` is an integer from 0 through
1,000,000,000. `expectedRevision` is a positive integer. No identity,
membership, readiness, or revision-result field is accepted.

## Processing and response

After authorization and matching idempotency-receipt lookup, compare
`expectedRevision` with the current group revision. If stale, do not write.
With a current revision, set the total atomically. Increment the revision once
only when the value changes. Sending the current value is a successful no-op.

- `200 application/json`: the updated [`GroupDetail`](README.md#groupdetail).
- `Cache-Control: no-store`.

## Errors

- `400`: malformed JSON, unknown property/query, invalid idempotency key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure or current member is not the creator.
- `404`: group does not exist or caller is not a member.
- `409 stale-revision`: `currentRevision` extension contains the current
  revision; no write occurs.
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `422 invalid-amount`: total is not an integer in the allowed range.
- `500`: unexpected failure; total/revision/receipt remain atomic.

## Retries and concurrency

A matching retry replays the original response before stale-revision checking.
Two changed writes with the same expected revision can commit at most one;
the other receives `409`. A same-value write at the current revision returns
`200` without incrementing revision.
