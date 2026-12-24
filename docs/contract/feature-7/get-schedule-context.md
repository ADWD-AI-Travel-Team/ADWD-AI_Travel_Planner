# Contract Feature 7 - `GET /schedules/{scheduleId}/context`

> Shared conventions: [`README.md`](README.md).

Status: proposal implemented with this entry.

Read the planning context of a manual draft: the dates, daily window, starting
place, bound group and members. The manual editor needs it after
`POST /schedules/manual-drafts`, which does not return this context itself.
Only the owner may read it.

## Request

- Authentication: required; owner only.
- No body, no query.

## Response

- `200 application/json`:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "creationMode": "manual",
  "groupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b",
  "groupName": "Saigon Weekend Crew",
  "groupTotalVnd": 12000000,
  "dates": ["2026-12-21", "2026-12-22"],
  "hours": { "from": "08:00", "to": "20:00" },
  "startingPointId": "p010",
  "members": [
    { "travelerAlias": "traveler-1", "accountId": "…", "displayName": "Minh", "capVnd": 3000000, "isCurrentMember": true }
  ]
}
```

| Field | Meaning |
| --- | --- |
| `creationMode` | `manual` or `agent` |
| `groupTotalVnd` | Group total budget, or `null` when unset |
| `dates` | Trip dates chosen when the draft was created |
| `hours` | Daily window |
| `startingPointId` | Source place ID, or `""` |
| `members` | Every planning member, ordered by account ID, with the alias used in `items[].travelerAlias` |
| `capVnd` | Member cap, or `null` when unset |

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid session |
| `draft-not-found` | 404 | The schedule does not exist or is not the caller's |

## Related acceptance criteria

- AC10: a member with `capVnd: null` is visible, so the UI can warn before Save.
- AC4: each allocation names a member alias from this list.

## Expected test cases

1. The owner reads the context of a manual draft: dates, hours, group and members match the stored session.
2. Another group member gets 404.
3. A member without a cap appears with `capVnd: null`.
