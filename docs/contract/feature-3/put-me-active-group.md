# Feature 3 API contract — `PUT /me/active-group`

See the [shared F3 conventions](README.md). Selection applies only to the
current authenticated session and is not an authorization grant.

## Request

- Authentication: enabled account with valid session.
- Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`, valid `Origin`
  when present, and required `Idempotency-Key` UUID.
- Query parameters: none.

Select a group:

```json
{ "groupId": "c0a80101-0000-4000-8000-000000000001" }
```

Clear the selection:

```json
{ "groupId": null }
```

`groupId` is required and is either a UUID or null. No caller identity is
accepted.

## Processing and response

For a non-null ID, verify the authenticated account is a current group member
before changing the session. On failure, leave the prior active selection
unchanged. A null value clears only this session's selection. Do not retarget
an existing planning session or increment group revision.

- `200 application/json`

```json
{ "groupId": "c0a80101-0000-4000-8000-000000000001" }
```

The response value is null when cleared. `Cache-Control: no-store`.

## Errors

- `400`: malformed JSON, unknown property/query, invalid idempotency key.
- `401`: no valid session or disabled account.
- `403`: CSRF/Origin failure; or the requested group is unknown or caller is
  not its member (`active-group-membership-required`).
- `409 idempotency-key-reused`: a live key has a different request fingerprint.
- `500`: unexpected failure; the session selection is unchanged.

## Retries

A matching retry replays the original response. Setting the already selected
group or clearing an already empty selection is a successful no-op and does
not change group revision.
