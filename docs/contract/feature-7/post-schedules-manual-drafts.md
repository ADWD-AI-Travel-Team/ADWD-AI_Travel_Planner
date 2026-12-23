# Contract Feature 7 - `POST /schedules/manual-drafts`

> Shared conventions: [`README.md`](README.md).

Status: implemented (`ManualScheduleDraftsController.Create`,
`ScheduleDraftStore.CreateManualAsync`). The request fields below are still a
proposal where the code and this document may differ.

Create a planning session and an empty private draft for manual mode, bound to
the selected active group. It calls no model and creates no agent run or fake
confirmation (AC1).

The member reaches this endpoint only after choosing the trip dates in the UI;
places are added afterwards to those days. Members and caps are not part of the
request: they come from the selected group, and a group with an unset total or a
member without a cap is refused before any draft is created (AC10).

## Request

- Authentication: required (session cookie).
- CSRF: required, `X-CSRF-TOKEN` header.
- Content type: `application/json`.
- Query: none.

Body (proposal, to be settled):

```json
{
  "groupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b",
  "dates": ["2026-12-21"],
  "hours": { "from": "08:00", "to": "20:00" },
  "startingPoint": "p010"
}
```

| Field | Rule |
| --- | --- |
| `groupId` | UUID of the active group the caller belongs to |
| `dates` | 1-7 days, `YYYY-MM-DD`, no duplicates |
| `hours` | Daily window, `HH:mm`, `from` before `to` |
| `startingPoint` | A supported source place ID, or omitted |

## Processing

1. Validate the session, CSRF, content type and schema.
2. Check the caller owns the session and is a member of `groupId`.
3. Read the group total and every current member cap; if the total is unset or a cap is `null`, return `422 budget-not-configured` and create **no** session or draft (AC10).
4. Create a planning session with origin `manual`, bound to no run.
5. Create draft revision 1 with an empty stop array, bound to the group context.

## Response

- `201 application/json`:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "creationMode": "manual",
  "runId": null,
  "revision": 1,
  "savedRevision": 0,
  "days": []
}
```

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `unauthenticated` | 401 | No valid session |
| `security-validation-failed` | 403 | Wrong CSRF/origin |
| `group-not-found` | 404 | The group does not exist or the caller is not a member |
| `budget-not-configured` | 422 | Group total or a member cap is unset; no draft is created |

## Related acceptance criteria

- AC1: `creationMode=manual`, `runId=null`, revision 1, no model call, the plan is bound to the selected group, and the group can be reused for another plan.
- AC10: an unconfigured group is rejected before a draft is created.
- Entry flow: the dates are chosen before any place is added, and the members shown in the editor come from the selected group.

## Expected test cases

1. A fully configured group: 201 with the body above.
2. A group missing the total or a cap: 422 and no session/draft row.
3. A caller outside the group: 404.
4. Missing CSRF: 403.
