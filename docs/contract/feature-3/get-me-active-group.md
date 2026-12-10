# Feature 3 API contract — `GET /me/active-group`

See the [shared F3 conventions](README.md). Active group is session selection,
not authorization.

## Request

- Authentication: enabled account with valid session.
- Query parameters and body: none.

## Processing and response

Return the group selected for this authenticated session:

- `200 application/json`

```json
{ "groupId": "c0a80101-0000-4000-8000-000000000001" }
```

If no group is selected, return `{ "groupId": null }`. If the saved selection
no longer points to a group the account belongs to, clear it for this session
and return null. Do not change another session or any planning session.
- `Cache-Control: no-store`.

## Errors

- `400`: unknown query parameter.
- `401`: no valid session or disabled account.
- `500`: unexpected failure.

## Retries

Read-only to the client and safe to repeat. Internal clearing of an invalid
session selection does not change group revision.
