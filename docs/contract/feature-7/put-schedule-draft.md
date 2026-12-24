# Contract Feature 7 - `PUT /schedules/{scheduleId}/draft`

> Shared conventions: [`README.md`](README.md).

Status: existing behavior in the code (`ScheduleDraftsController.Update`,
`ScheduleDraftStore.UpdateAsync`), written down here as a contract.

Persist the owner's edits as a new private revision (append-only). This is the
mechanism that prevents silent overwrites when two people edit at once (AC7).

## Request

- Authentication + CSRF required (`X-CSRF-TOKEN`).
- Content type: `application/json`; no query; body at most 262144 bytes.

```json
{
  "revision": 3,
  "days": [ { "date": "2026-12-21", "stops": [ { "start": "09:00", "end": "10:00", "place": "p001", "items": [ { "item": "i001", "qty": 2, "for": ["m1"] } ] } ] } ]
}
```

Structural limits (from the code): `revision` >= 1; 1-7 days; 1-12 stops per
day; at least 1 item per stop. A violation returns `400 invalid-draft-request`.

## Processing

1. Validate the session, CSRF, content type and schema.
2. The sent `revision` is the **expectedRevision**. If it differs from the schedule's `CurrentRevision`: `409 revision-conflict` (AC7). When two people edit from the same revision, only one write is applied; the other never silently overwrites.
3. If that revision was already saved: `409 draft-already-saved`.
4. If the schedule has no reviewable draft: `409 draft-not-ready`.
5. Write revision `expectedRevision + 1` and return it.

## Response

- `200 application/json`: the new draft (`scheduleId`, `revision`, `savedRevision`, `days`).

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `invalid-draft-request` | 400 | Bad JSON/schema, a query is present, wrong content type, limits exceeded |
| `unauthenticated` | 401 | No valid session |
| `security-validation-failed` | 403 | Wrong CSRF/origin |
| `draft-not-ready` | 409 | No reviewable draft yet |
| `draft-already-saved` | 409 | The schedule is saved |
| `revision-conflict` | 409 | The expectedRevision is stale |

## Related acceptance criteria

- AC3: moving a stop keeps its times/items and the user's order.
- AC7: two updates from the same expectedRevision apply one, the other gets 409.
- AC9: retrying after an error does not create another completion.

## Expected test cases

1. Valid PUT: 200 and revision increases by one.
2. Two PUTs with the same expectedRevision: one 200, one 409 `revision-conflict`.
3. PUT after Save: 409 `draft-already-saved`.
4. A body with 13 stops in one day: 400.
