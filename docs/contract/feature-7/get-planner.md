# Contract Feature 7 - `GET /planner`

> Shared conventions: [`README.md`](README.md).

Status: proposal implemented with this entry; the route is listed in the F7 spec
as a planned operation.

List the plans the caller can reopen before creating a new manual plan: the
group's saved plans and the caller's own private manual drafts. This is the list
the manual entry screen shows. It does not replace `GET /agent/runs`.

## Request

- Authentication: required (session cookie).
- No body, no query.

## Processing

1. Validate the session.
2. Select planning sessions where the caller is a member of the bound group, ordered by `OpenedAt` descending, at most 100.
3. For each session, include it when:
   - it is saved (`SavedRevision` equals `CurrentRevision`), so any member of the group may see it; or
   - it is still private and `OwnerAccountId` is the caller.
4. A private draft of another member is never included.

## Response

- `200 application/json`:

```json
{
  "items": [
    {
      "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
      "creationMode": "manual",
      "groupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b",
      "groupName": "Saigon Weekend Crew",
      "revision": 3,
      "savedRevision": 3,
      "isSaved": true,
      "isOwner": true,
      "openedAt": "2026-12-20T07:27:00+07:00",
      "dates": ["2026-12-21"],
      "dayCount": 1,
      "stopCount": 4
    }
  ],
  "activeGroupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b"
}
```

| Field | Meaning |
| --- | --- |
| `scheduleId` | Draft/schedule to open with `GET /schedules/{id}/draft` |
| `creationMode` | `manual` or `agent` |
| `isSaved` | `savedRevision == revision`; the plan is published to the group |
| `isOwner` | The caller owns the private draft and may edit it |
| `dates` | Trip dates stored on the planning session |
| `dayCount`, `stopCount` | Quick summary read from the current revision |

`activeGroupId` is the caller's active group, or `null`.

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid session |

## Related acceptance criteria

- AC5: a private draft is listed only for its owner; other members do not see it before Save.
- AC1: after Save, the plan is visible to the group.

## Expected test cases

1. An empty account: `items: []`, `activeGroupId` set or `null`.
2. A saved manual plan is visible to another member of the same group.
3. A private manual draft is visible only to its owner.
4. Agent runs are listed with `creationMode: agent` (no regression of run history).
