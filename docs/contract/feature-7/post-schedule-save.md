# Contract Feature 7 - `POST /schedules/{scheduleId}/save`

> Shared conventions: [`README.md`](README.md).

Status: existing behavior in the code (`SchedulesController.Save`,
`ScheduleSave`), written down here as a contract.

Validate the schedule and publish it to the group, or replay safely when the
client retries.

## Request

- Authentication + CSRF required.
- `Idempotency-Key` header: a canonical UUID; missing or malformed gives `400 invalid-idempotency-key`.
- Content type: `application/json`; no query; body at most 262144 bytes.

```json
{
  "revision": 3,
  "days": [ { "date": "2026-12-21", "stops": [ ... ] } ],
  "removedPinnedPlaceIds": []
}
```

## Processing

1. Validate the session, CSRF, content type, idempotency key and schema.
2. If the idempotency key was already used for the same request: replay the earlier response (200) and create no new row (AC7, AC9).
3. If `revision` is stale: `409 revision-conflict`; if already saved: `409 already-saved`; if the group context changed: `409 planning-context-changed`.
4. Run validator V1-V5 over trusted backend data. A violation returns `422 invalid-schedule` with a `{rule, code, message, placeId}` list; that content is **never** published (AC6). A missing/unreadable price is never treated as 0 or valid (AC8).
5. A successful write makes the schedule visible to the members of its bound group.

## Response

- `201 application/json`: `SaveResult` on the first save.
- `200 application/json`: `SaveResult` when replaying the same `Idempotency-Key`.

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "revision": 3,
  "savedRevision": 3,
  "groupTotalVnd": 180000,
  "members": [ { "travelerAlias": "m1", "totalVnd": 120000 } ],
  "savedAt": "2026-12-20T07:27:00+07:00"
}
```

## Errors

| `code` | Status | Condition |
| --- | --- | --- |
| `invalid-save-request` | 400 | Body is bad JSON/schema, a query is present, wrong content type |
| `invalid-idempotency-key` | 400 | Missing/malformed `Idempotency-Key` |
| `unauthenticated` | 401 | No valid session |
| `security-validation-failed` | 403 | Wrong CSRF/origin |
| `schedule-not-found` | 404 | Schedule is missing or its private draft has been discarded; a stale client cannot publish it |
| `revision-conflict` | 409 | Stale revision |
| `already-saved` | 409 | This revision was saved |
| `planning-context-changed` | 409 | Group/budget changed since planning |
| `idempotency-key-reused` | 409 | The key was used for another request |
| `schedule-too-large` | 422 | Structural limits exceeded |
| `invalid-schedule` | 422 | V1-V5 violation |
| `budget-not-configured` | 422 | Group total/cap not configured |

## Related acceptance criteria

- AC6: manual planning gets no exemption from V1-V5.
- AC7: a repeated Save keeps one shared schedule; after Save, private updates are refused.
- AC8: an unreadable price is not reported as 0/valid.
- AC9: wall time includes waiting, failures and resume; a retry creates no second completion.

## Expected test cases

1. Two POSTs with the same Idempotency-Key: 201 then 200, one shared schedule.
2. Save of content violating V2/V3/V4/V5: 422 `invalid-schedule`, nothing published.
3. Save with a stale revision: 409 `revision-conflict`.
4. Unconfigured group: 422 `budget-not-configured`.
