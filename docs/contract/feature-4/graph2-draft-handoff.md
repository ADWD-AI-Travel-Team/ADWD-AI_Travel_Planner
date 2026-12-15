# Graph 2 draft handoff - target contract

Status: proposed target contract, not implemented. It describes the single
internal operation the PlannerAgent uses to hand a finished Graph 2 itinerary
draft to Core so that Core stores it as the run's private schedule draft.
It is a service-to-service operation, not an additional model-callable MCP tool.

Related: [Graph 1 internal operations](graph1-internal-operations.md),
[Graph 2 design](../../graph-2-ai-travel.md),
and the schedule tables in [the schema](../../database/schema.md).

## Scope

Graph 2 ends with `draft_ready`, `limit_reached` or `failed`
(see [Graph 2 design](../../graph-2-ai-travel.md)). Core is authoritative for
run ownership, group context and persisted state. This contract covers only
the handoff:

- `POST /internal/agent/runs/{runId}/itinerary-drafts` - the worker stores the
  draft produced by Graph 2 as the run's private schedule revision.

It does not cover owner review/edit (F5 Update draft), the owner-facing read
route, or Save (F6). Those are F5/F6 work and remain out of scope here. The
handoff never publishes a schedule: it never sets `schedules.saved_revision`
and never makes the plan group-visible.

## Where the draft is stored

The draft lives in the two schedule tables. They are not two copies of the
same thing; one is the identity/pointer row and the other is the versioned
content:

- **`schedules`** - one row per plan (unique `planning_session_id`). It is the
  identity and pointer row: `current_revision` points at the latest persisted
  revision, and `saved_revision` points at the last F6-validated revision.
  `saved_revision = null` means the plan is still private. Owner and group
  derive from the planning session.
- **`schedule_revisions`** - immutable content rows keyed by
  `(schedule_id, revision)`. Each row holds the itinerary JSON (`days`), the
  owner pin-removal acknowledgments, a canonical `content_hash`, the editor,
  and an advisory `preview`. A row is never edited after insert; a change is a
  new revision.

So "draft state" is expressed by revisions plus the nullable
`saved_revision` pointer, not by a status column: a revision that is current
but not saved is the private draft; after F6 Save, `saved_revision` points at
the validated revision. This is why the handoff has no separate draft table
and why `agent_runs.best_result` stays only a fallback copy.

## Identity and storage rules

One run maps to at most one schedule, and one planning session maps to at most
one schedule (`schedules.planning_session_id` is unique). The first accepted
draft creates:

- one `schedules` row with `current_revision = 1` and `saved_revision = null`;
- one `schedule_revisions` row `(scheduleId, revision = 1)` holding the closed
  draft JSON in `days`, a canonical `content_hash`,
  `removed_pinned_place_ids = []`, and `edited_by_account_id` set to the run
  owner.

Later handoffs for the same run insert a new revision and move
`current_revision`. They never overwrite an existing revision row. The insert
cycle uses deferred composite pointers (or nullable staging) so no pointer is
dangling at commit, as required by the schema notes.

## Worker operation

`POST /internal/agent/runs/{runId}/itinerary-drafts`

Authentication matches the other internal operations: HTTPS, the worker
credential in `X-MCP-Secret-Key` (`Graph1:WorkerSecret`), plus
`X-Run-Capability`, `X-Lease-Id` and `X-Fencing-Token`. Core resolves the owner
and group from trusted storage and rejects a capability that belongs to
another run or lease. `Cache-Control: no-store`.

Request body (closed object, `application/json`):

```json
{
  "schemaVersion": 1,
  "status": "draft_ready",
  "warning": null,
  "schedule": {
    "days": [
      {
        "date": "2026-12-16",
        "stops": [
          {
            "placeId": "PLACE_001",
            "startTime": "08:30",
            "endTime": "10:00",
            "items": [
              { "travelerAlias": "M1", "itemId": "ITEM_100", "quantity": 1 }
            ]
          }
        ]
      }
    ]
  },
  "validation": {
    "valid": true,
    "violations": []
  },
  "counters": {
    "toolCalls": 7,
    "repairRounds": 1,
    "activeExecutionMs": 42000
  }
}
```

Rules:

- `status` is one of `draft_ready` or `limit_reached`. `warning` is required
  (non-null) for `limit_reached` and is one of `REPAIR_LIMIT`, `TIME_LIMIT`,
  `TOOL_CALL_LIMIT`; it is `null` for `draft_ready`.
- `schedule` follows the Graph 2 closed schema
  (`ItinerarySchedule` in `contracts.py`): 1-7 days, at most 12 stops per day,
  `HH:mm` times, at least one item per stop, extra fields forbidden.
- `validation` is the Graph 2 advisory result. Core stores it with the revision
  but does not treat it as proof; F6 re-runs V1-V5 at Save.
- `counters` must not be lower than previously stored counters for the run;
  counters are monotonic and an HTTP retry cannot reset them.
- Core validates references against the run's own confirmed selection, saved
  menu snapshot and catalog. A `placeId` outside `selectedPlaceIds`, a missing
  pinned place, or an `itemId` that does not belong to its place is rejected
  with `422 invalid-itinerary-draft`.
- Prices and money totals are never accepted from the worker. Core computes
  them from catalog data for the revision preview.

Success response:

```json
{
  "scheduleId": "…",
  "revision": 1,
  "status": "draft_ready",
  "warning": null
}
```

`200` is returned both for the first draft and for a later revision. An exact
retry with the same content hash returns the existing revision (`200`, no new
row). A `limit_reached` draft is stored with its warning attached, explicitly
unvalidated. A `failed` Graph 2 result is recorded through `POST /failures`
and creates no schedule.

## Errors

Safe `application/problem+json` with `type`, `title`, `status`, `detail`,
`instance` and `code`. HTTP and body status agree.

| HTTP | Code | Condition |
| --- | --- | --- |
| `400` | `invalid-internal-request` | Invalid JSON, header or body format. |
| `401` | `service-unauthenticated` | Invalid worker credential. |
| `403` | `run-capability-invalid` | Missing, invalid or revoked capability/lease. |
| `404` | `internal-run-not-found` | Run not found for an authorized caller. |
| `409` | `lease-not-current` | Lease expired or fencing token stale. |
| `409` | `draft-already-saved` | The schedule's saved revision is current; no new handoff. |
| `422` | `invalid-itinerary-draft` | Schema, reference, pin or counter violation. |
| `500` | `internal-error` | Unexpected internal or storage failure. |
| `503` | `internal-dependency-unavailable` | A known dependency is unavailable. |

## Resolved decisions

1. **The first accepted draft creates the schedule immediately.** Core inserts
   the `schedules` row and revision 1 as soon as Graph 2 hands off, rather than
   waiting for the owner to open the draft. The draft is already private
   (`saved_revision = null`), so creating it early exposes nothing to the group.
   A lazy alternative would force retries to distinguish "handoff accepted but
   not yet materialized" from "not accepted", while eager creation reduces an
   exact retry to "a revision with this `content_hash` exists, return `200`".
   The only cost is rows for abandoned runs, which retention handles.
2. **Counter authority.** For now Core stores
   `max(previously stored value, payload value)` for `toolCalls`,
   `repairRounds` and `activeExecutionMs`, keeping them monotonic. Once Core's
   active-time ledger exists, the ledger is authoritative and the payload is
   only a floor used to detect drift. A payload value lower than the stored
   value never lowers a counter and is never a reason to reject a valid retry.
3. **Retention of superseded private revisions.** Every revision is kept while
   the run is active. After the run reaches a terminal state, Core keeps the
   current revision and the revision referenced by `saved_revision`, and may
   delete superseded private revisions after a retention window (for example
   30 days) for incident investigation. A revision referenced by
   `saved_revision` is never deleted, because it is owner-validated content.

## Why the handoff is `POST`

- It creates a new member of a collection: every accepted request inserts a new
  immutable `schedule_revisions` row. The revision number is assigned by Core,
  so the client cannot name the resource in advance; `PUT` requires a
  client-known URI such as `.../revisions/3`.
- It carries a request body (schedule, validation, counters) and has write
  side effects, so `GET` does not apply.
- It is not a partial update of an existing resource: the body is a closed
  document (`ItinerarySchedule`, extra fields forbidden), and each handoff is a
  whole new revision rather than a `PATCH` of the previous one.
- Retry safety is handled at the content level, not by the method: an exact
  retry with the same `content_hash` returns the existing revision with `200`
  and creates no row.
- It is a submission: the worker proposes, and Core decides the outcome
  (`200` with a `revision`, `409 draft-already-saved`, `422`). That
  server-decides semantics is what `POST` expresses.
