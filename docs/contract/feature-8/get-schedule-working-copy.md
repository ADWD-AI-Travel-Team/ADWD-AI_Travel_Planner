# Contract Feature 8 - `GET /schedules/{scheduleId}/working-copy`

> Shared conventions: [`README.md`](README.md).

Status: proposal for team review; not implemented yet.

Read the current working copy of a schedule that has already passed F6 Save. If
no unsaved working revision exists, the response contains the last saved
revision and does not create a new revision or a duplicate schedule (AC3).

## Request

- Authentication: required (session cookie).
- No query, no body.
- Bounded polling: at most once every five seconds per open editor, one in-flight
  poll at a time. Refresh immediately after a `409` conflict.

## Processing

1. Validate the session.
2. Load the schedule and its bound planning context. If the schedule is missing,
   has `savedRevision == null` (never saved), or is an individual schedule,
   return `404 schedule-not-found` without revealing existence or draft content
   (AC2).
3. Check current membership in the bound group. A nonmember gets
   `403 group-membership-required` with no content (AC1).
4. Return the current working revision (`CurrentRevision`) content, together
   with the `savedRevision` pointer. Reading is side-effect free.
5. Before returning any content, recheck current authorization.

## Response

- `200 application/json`:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "creationMode": "agent",
  "groupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b",
  "currentRevision": 5,
  "savedRevision": 4,
  "isOwner": true,
  "hasUnsavedChanges": true,
  "days": [
    {
      "date": "2026-12-21",
      "stops": [
        {
          "placeId": "p001",
          "startTime": "09:00",
          "endTime": "10:00",
          "items": [
            { "itemId": "p001-m1", "travelerAlias": "traveler-1", "quantity": 1 }
          ]
        }
      ]
    }
  ],
  "removedPinnedPlaceIds": [],
  "pinRemovalAcknowledged": false,
  "updatedAt": "2026-12-24T04:10:00+07:00"
}
```

| Field | Meaning |
| --- | --- |
| `currentRevision` | Monotonic content revision of the working copy |
| `savedRevision` | Exact revision last validated and published by F6 |
| `isOwner` | Caller may publish through F6; owner must also be a current member |
| `hasUnsavedChanges` | `currentRevision != savedRevision`; ordinary group views still show `savedRevision` |
| `days`, `removedPinnedPlaceIds` | Complete F6 working-copy content |
| `pinRemovalAcknowledged` | Recorded owner acknowledgment for the pin removals, kept apart from immutable original pin evidence |

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid session |
| `group-membership-required` | 403 | Caller is not a current member of the bound group |
| `schedule-not-found` | 404 | Missing, never-saved private draft, or individual schedule |

## Related acceptance criteria

- AC1: unauthenticated gets 401, nonmember gets 403, neither sees schedule data.
- AC2: a never-saved agent/manual draft returns 404 to other members.
- AC3: no unsaved edits means `currentRevision == savedRevision` with saved content.
- AC6, AC14: polling detects newer revisions; a failed poll never claims synchronization.
