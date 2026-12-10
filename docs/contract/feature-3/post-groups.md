# Feature 3 API contract — `POST /groups`

See the [shared F3 conventions](README.md). This file defines one endpoint.

## Request

- Authentication: enabled account with valid session.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Query/body properties other than those below are rejected.

```json
{
  "name": "Saigon Weekend Crew",
  "totalBudgetVnd": 600000
}
```

`name` is required; trim leading/trailing whitespace and require 1–80 Unicode
characters after trimming. Preserve the trimmed display value. `totalBudgetVnd`
is a required integer from 0 through 1,000,000,000. Clients cannot supply a
creator/account ID, member list, cap, revision, or active-group value.

## Processing and response

Create the group and the creator membership in one transaction. The new
membership has `capVnd: null`; group `revision` starts at 1. Do not select the
new group as active automatically. The new group is not budget-ready until the
creator sets a cap.

- `201 application/json`: the created [`GroupDetail`](README.md#groupdetail).
- `Cache-Control: no-store`.

The response contains the creator as its one member, with `role: "creator"`,
`capVnd: null`, and `isCurrentMember: true`.

## Errors

- `400`: malformed JSON, unknown property/query, missing/invalid idempotency
  key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure.
- `422 invalid-name` or `422 invalid-amount`: semantic field validation.
- `500`: unexpected failure. No group or creator membership may be left behind.

## Retries

A matching committed retry within 24 hours returns the original `201` response
and group ID. A request using the same live key with a different semantic body
returns `409 idempotency-key-reused`.
