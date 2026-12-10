# Feature 3 API contract — `GET /groups/{groupId}`

See the [shared F3 conventions](README.md).

## Request

- Authentication: enabled account with valid session and current membership in
  `{groupId}`.
- Path: `groupId` is a UUID.
- Query parameters and body: none.

## Response

- `200 application/json`: the [`GroupDetail`](README.md#groupdetail) resource.
- `Cache-Control: no-store`.

The member list contains display name, role, cap, and `isCurrentMember` only.
Do not return email, account/member IDs, or joined times.

## Errors

- `400`: malformed group ID or unknown query parameter.
- `401`: no valid session or disabled account.
- `404 not-found`: group does not exist or caller is not a member; responses
  are indistinguishable.
- `500`: unexpected failure.

## Retries

Read-only and safe to repeat. No idempotency key or pagination is defined.
