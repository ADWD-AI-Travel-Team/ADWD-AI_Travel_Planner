# Feature 3 API contract — `GET /groups`

See the [shared F3 conventions](README.md). This endpoint lists groups for the
authenticated account only.

## Request

- Authentication: enabled account with valid session.
- Headers: `Accept: application/json` recommended.
- Query parameters and body: none.

## Processing and response

Return every group for which the authenticated account has a current
membership. Sort by `createdAt` descending, then `groupId` ascending using
ordinal UUID text order. The selected active group is scoped to the current
session, not the account globally. If that session's stored active group is no
longer a valid membership, clear the selection and return `activeGroupId: null`
with every item's `isActive: false`.

- `200 application/json`

```json
{
  "items": [
    {
      "groupId": "c0a80101-0000-4000-8000-000000000001",
      "name": "Saigon Weekend Crew",
      "role": "creator",
      "totalBudgetVnd": 600000,
      "currentMemberCapVnd": null,
      "revision": 1,
      "memberCount": 1,
      "budgetReady": false,
      "isActive": true
    }
  ],
  "activeGroupId": "c0a80101-0000-4000-8000-000000000001"
}
```

`items` is always present and may be empty. `activeGroupId` is a UUID string or
`null`. Each item follows `GroupSummary` in the [shared contract](README.md).

## Errors

- `400`: unknown query parameter.
- `401`: no valid session or disabled account.
- `500`: unexpected failure.

## Lists and retries

The list is unpaginated and contains all current memberships. This endpoint is
read-only and safe to repeat; no idempotency key is used.
