# Contract Feature 7 - `GET /schedules/{scheduleId}/draft`

> Shared conventions: [`README.md`](README.md).

Status: existing behavior in the code (`ScheduleDraftsController.Read`,
`ScheduleDraftStore.ReadAsync`), written down here as a contract.

Read the owner's private draft. Only the owner can read it; other group members
do not see the content before Save (AC5).

## Request

- Authentication: required; owner only.
- No body, no query.

## Response

- `200 application/json`:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "revision": 3,
  "savedRevision": 0,
  "days": [ { "date": "2026-12-21", "stops": [ ... ] } ],
  "removedPinnedPlaceIds": []
}
```

| Field | Meaning |
| --- | --- |
| `scheduleId` | The schedule that owns the draft |
| `revision` | Current revision (use it as the expectedRevision for PUT) |
| `savedRevision` | Last saved revision, 0 if none |
| `days` | The day content (the `SaveDay` schema) |
| `removedPinnedPlaceIds` | Places removed from the itinerary |

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid session |
| `draft-not-found` | 404 | The draft does not exist or is not the caller's (not distinguished, so existence is not leaked) |

## Related acceptance criteria

- AC5: an incomplete draft is still stored privately and reads back with the same content; other members cannot read it.

## Expected test cases

1. The owner reads back exactly what was written.
2. A second group member gets 404 and sees no content.
3. `revision` and `savedRevision` are correct after Save.
