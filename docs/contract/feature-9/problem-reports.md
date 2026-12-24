# F9 stop problem reports

Status: proposed; follows [shared rules](./README.md) and
[F9 spec](../../Specs/feature-9-problem-reports-and-observability.md).
These reports concern itinerary stops, not F10 member/content moderation.

## Operations

| Method | Route | Success |
| --- | --- | --- |
| POST | `/schedules/{scheduleId}/problem-reports` | `201` new; `200` identical replay |
| GET | `/problem-reports/{reportId}` | `200` authorized report |
| GET | `/schedules/{scheduleId}/problem-reports?cursor=...&limit=20` | `200` accessible report page |

POST requires session, CSRF/Origin and `Content-Type: application/json`.
Request (closed object):

```json
{
  "submissionId": "6a90e030-a314-4c78-9aac-f751d842f81b",
  "revision": 3,
  "dayIndex": 0,
  "stopIndex": 1,
  "scope": "shared",
  "category": "closed",
  "description": "The entrance was closed at the scheduled time."
}
```

- `submissionId`: required UUID, unique per reporter/schedule. `revision` is a
  positive integer; indices are zero-based nonnegative integers.
- Category: `closed`, `wrong-price`, `too-far`, or `not-suitable`.
  Description is optional/null; otherwise trim to 1–1,000 Unicode code points,
  render as plain text and exclude from model input, raw logs and trace payloads.
- `scope` declares intent, not authority. Server validates it and persists the
  effective scope. Private scope requires owner access; shared scope requires
  current group membership and the accessible saved revision. Never-saved
  drafts cannot create shared reports. Private stays private after later Save.
- Bind reporter, planning session, originating run and stop snapshot from
  authenticated persisted data. Reject client IDs/trace URLs/stop facts outside
  the closed body. No run exists for manual planning; return `runId: null`.
- Capture place, date, times and selected item IDs from the exact revision,
  not from mutable current array positions or model/client assertions. Reports
  are observations and do not alter catalog data or trigger automatic replanning.
- Authorize before replay. Same normalized body/key returns original ID and
  snapshot; changed semantic body returns `409 submission-conflict`. A stale
  revision returns `409 stale-revision`; missing stop/invalid fields `422`;
  malformed/unknown body fields `400`; oversize body `413`.
- Recheck access/revision at commit. Report + unique logical `report_created`
  event commit atomically. Concurrent retries create one report/event. Delivery
  retries reuse the event ID; they do not create extra reports or metric counts.

Response example (IDs/times below are illustrative, not live evidence):

```json
{
  "reportId": "a185bb22-29d4-405b-b9d7-75fd21e72274",
  "scheduleId": "3c1ac5ba-e65b-4a90-8284-6359987954e6",
  "revision": 3,
  "planningSessionId": "acba19aa-5da8-467c-a981-037f799f286c",
  "runId": "786503e6-c016-43c5-8b14-e62804bc2ef6",
  "scope": "shared",
  "category": "closed",
  "description": "The entrance was closed at the scheduled time.",
  "stopSnapshot": {
    "dayIndex": 0, "stopIndex": 1, "placeId": "p002",
    "date": "2026-12-24", "startTime": "10:30", "endTime": "11:00",
    "itemIds": ["item-002"]
  },
  "createdAt": "2026-12-24T03:00:00Z",
  "diagnostics": {
    "logsPath": "/agent/runs/786503e6-c016-43c5-8b14-e62804bc2ef6/events",
    "tracePath": "/agent/runs/786503e6-c016-43c5-8b14-e62804bc2ef6/trace"
  }
}
```

GET returns this shape; lists return `{ items, nextCursor }`, ordered by
`createdAt DESC, reportId ASC`. `Location` on create points at the report GET.
Only the author/owner may read private reports; shared reports require current
access to the saved group schedule; provisioned operations access is separate.
For a report reader without diagnostic authority, `diagnostics` is null and no
private log/trace is embedded. Authorized manual reports use the corresponding
planning-session event/trace paths. No URL contains credentials or a bearer key.

## Acceptance tests to implement

Snapshot survives stop reordering; stale/current revision and private/shared
permissions; scope never upgrades after Save; report access does not grant
diagnostics; identical/concurrent retries; changed-key body conflicts; atomic
rollback; collector outage recovery; closed-object validation; manual null run;
deterministic page ordering and no unauthorized counts.
