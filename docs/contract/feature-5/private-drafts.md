# F5 private drafts - endpoint contract (draft-first binding)

Status: contract for the draft-first flow, implemented on
`feature/f5-draft-first-handoff` (pending review). It changes when the run's
schedule identity is created: the owner reads and edits the Graph 2 draft
first, and Core persists the first private revision only when the owner
persists their review. It does not rely on the removed Graph 2 draft-handoff
document; the owner-first flow is the basis.

Related: [F5 spec](../../Specs/feature-5-human-confirmations-and-private-drafts.md),
[F6 Save spec](../../Specs/feature-6-backend-validator.md), and the schedule
tables in [the schema](../../database/schema.md).

## Scope

| Method | Path | Purpose | Auth |
| --- | --- | --- | --- |
| `GET` | `/agent/runs/{runId}/itinerary-draft` | Owner reads the Graph 2 draft plus any private revision identity. | Owner session |
| `POST` | `/agent/runs/{runId}/draft` | Owner persists the run's first private revision. | Owner session + CSRF |
| `GET` | `/schedules/{scheduleId}/draft` | Owner reads the current private revision. | Owner session |
| `PUT` | `/schedules/{scheduleId}/draft` | Owner persists edits as a new private revision. | Owner session + CSRF |
| `POST` | `/schedules/{scheduleId}/save` | F6 validates and publishes. | Owner session + CSRF + Idempotency-Key |

Out of scope: owner-facing group reads after Save, collaborative editing
(F8), manual creation (F7), and any change to V1-V5.

## Flow

1. Graph 2 finishes and uploads the run's draft asset (Cloudinary
   `<runId>_drafting.json`). No schedule row is required at this point.
2. The owner reads the draft with `GET /agent/runs/{runId}/itinerary-draft`.
   `scheduleId`, `revision` and `savedRevision` are `null` until a private
   revision exists.
3. The owner reviews and edits the draft in the UI.
4. On the first persist the client calls `POST /agent/runs/{runId}/draft`
   with the reviewed days. Core creates one `schedules` row
   (`current_revision = 1`, `saved_revision = null`) and revision 1. Nothing is
   published.
5. Later edits use `PUT /schedules/{scheduleId}/draft`.
6. Save uses `POST /schedules/{scheduleId}/save`; only F6 sets
   `saved_revision`.

## Shared schedule content shape

The private draft and Save submit the same days array:

```json
[
  {
    "date": "2026-12-16",
    "stops": [
      {
        "placeId": "PLACE_001",
        "startTime": "08:30",
        "endTime": "10:00",
        "items": [{ "itemId": "ITEM_100", "travelerAlias": "M1", "quantity": 1 }]
      }
    ]
  }
]
```

- 1-7 days, 1-12 stops per day, at least one item per stop.
- `startTime`/`endTime` are `HH:mm`; `quantity` is a positive integer.
- Request objects are closed: unknown fields are rejected. All mutation
  requests are `application/json` and reject query parameters.
- Responses that carry private content set `Cache-Control: no-store`.
- Stored days are persisted as JSONB. PostgreSQL JSONB does not preserve
  property order, so clients must match stops and items by `placeId` and
  `itemId`/`travelerAlias`, never by array position.

## `GET /agent/runs/{runId}/itinerary-draft`

Reads the Graph 2 draft asset for a run owned by the caller, enriches catalog
IDs with names, categories and prices, and adds the private revision identity.

Request: no body, no query. Response `200`:

```json
{
  "runId": "…",
  "status": "draft_ready",
  "days": [ { "date": "2026-12-16", "stops": [
    { "placeId": "PLACE_001", "name": "…", "category": "…", "district": "…",
      "startTime": "08:30", "endTime": "10:00", "pinned": false, "costVnd": 120000,
      "items": [{ "itemId": "ITEM_100", "name": "…", "travelerAlias": "M1",
                  "quantity": 1, "unitPriceVnd": 120000, "totalPriceVnd": 120000 }] } ] } ],
  "totals": { "groupTotalVnd": 120000, "groupBudgetVnd": 1000000,
              "lowestCapVnd": 500000, "members": [{ "travelerAlias": "M1", "totalVnd": 120000 }] },
  "validation": { "valid": true, "issues": [] },
  "scheduleId": null,
  "revision": null,
  "savedRevision": null
}
```

- `status` is `draft_ready` or `draft_with_issues`, from the agent's
  validation result.
- `scheduleId`, `revision` and `savedRevision` are `null` until the owner binds
  the draft; afterwards they mirror the schedule row.

| HTTP | Code | Condition |
| --- | --- | --- |
| `200` | - | Draft read. |
| `400` | `invalid-agent-request` | Query parameters, a body or chunked transfer. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `403` | `group-membership-required` | The owner is no longer a group member. |
| `404` | `run-not-found` | Unknown run for the caller. |
| `404` | `draft-not-ready` | Graph 2 has not uploaded the draft yet. |
| `502` | `draft-unavailable` | The draft asset or its companion assets are unreadable. |

## `POST /agent/runs/{runId}/draft`

Creates the run's first private revision from the owner's reviewed days.

Request body (closed object):

```json
{ "days": [ { "date": "2026-12-16", "stops": [ … ] } ] }
```

Rules:

- The run must exist, belong to the caller, and be `candidates_confirmed`.
- The run maps to at most one schedule (`schedules.planning_session_id` is
  unique). If one already exists, the current revision is returned with `200`
  and nothing is created.
- The first revision stores `removed_pinned_place_ids = []`, a canonical
  `content_hash` (SHA-256 of the stored days JSON) and
  `edited_by_account_id = owner`.
- The operation never validates against the catalog and never sets
  `saved_revision`.

Success `201` (created) or `200` (already bound):

```json
{ "scheduleId": "…", "revision": 1, "savedRevision": null, "days": [ … ] }
```

| HTTP | Code | Condition |
| --- | --- | --- |
| `201`/`200` | - | Created / already bound. |
| `400` | `invalid-draft-request` | Invalid JSON, closed-object violation or structural bounds. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `403` | `security-validation-failed` | Missing/invalid CSRF token or Origin. |
| `403` | `not-schedule-owner` | Caller is not the planning owner. |
| `404` | `run-not-found` | Unknown run for the caller. |
| `409` | `draft-not-ready` | The run is not `candidates_confirmed`. |

## `GET /schedules/{scheduleId}/draft`

Reads the owner's current private revision.

Request: no body, no query. Response `200`:

```json
{
  "scheduleId": "…",
  "revision": 2,
  "savedRevision": null,
  "days": [ … ],
  "removedPinnedPlaceIds": []
}
```

- A non-owner, an unknown schedule and an invalid session all receive the same
  `404 draft-not-found` so private content and schedule existence do not leak
  beyond the owner.

| HTTP | Code | Condition |
| --- | --- | --- |
| `200` | - | Revision read. |
| `400` | `unknown-query` | Query parameters. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `404` | `draft-not-found` | Not the owner, unknown schedule, or unavailable draft. |

## `PUT /schedules/{scheduleId}/draft`

Persists the owner's edits as a new immutable revision
(`current_revision + 1`).

Request body (closed object):

```json
{ "revision": 1, "days": [ … ] }
```

`revision` is the revision the edits were based on.

Response `200`: `{ "scheduleId", "revision", "savedRevision", "days" }` with the
new revision number.

| HTTP | Code | Condition |
| --- | --- | --- |
| `200` | - | New revision stored. |
| `400` | `invalid-draft-request` | Invalid JSON, closed-object violation, `revision < 1` or structural bounds. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `403` | `security-validation-failed` | Missing/invalid CSRF token or Origin. |
| `403` | `not-schedule-owner` | Caller is not the planning owner. |
| `404` | `schedule-not-found` | Unknown schedule. |
| `409` | `draft-already-saved` | The current revision is already saved; drafts cannot change after publication. |
| `409` | `revision-conflict` | `revision` is not the current revision; reload before editing. |

## `POST /schedules/{scheduleId}/save`

F6 validates the exact persisted revision against V1-V5 and atomically makes it
group-visible. See the [F6 spec](../../Specs/feature-6-backend-validator.md) for
the rules.

Headers: `X-CSRF-TOKEN`, optional `Origin`, and a canonical UUID
`Idempotency-Key`.

Request body (closed object):

```json
{
  "revision": 2,
  "days": [ … ],
  "removedPinnedPlaceIds": []
}
```

- `days` must equal the persisted revision exactly; otherwise `409
  draft-changed`.

Response `201` on the first successful Save, `200` for an exact retry with the
same `Idempotency-Key` and body:

```json
{
  "scheduleId": "…",
  "revision": 2,
  "savedRevision": 2,
  "groupTotalVnd": 480000,
  "members": [{ "travelerAlias": "M1", "totalVnd": 240000 }],
  "savedAt": "2026-12-16T07:30:00+00:00"
}
```

| HTTP | Code | Condition |
| --- | --- | --- |
| `201` | - | Published. |
| `200` | - | Exact idempotent retry. |
| `400` | `invalid-save-request` | Invalid JSON, closed-object violation or missing fields. |
| `400` | `invalid-idempotency-key` | Missing or non-canonical UUID header. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `403` | `security-validation-failed` | Missing/invalid CSRF token or Origin. |
| `403` | `not-schedule-owner` | Caller is not the planning owner. |
| `403` | `group-membership-required` | The owner is no longer a group member. |
| `404` | `schedule-not-found` | Unknown schedule. |
| `409` | `planning-context-changed` | The planning group membership changed. |
| `409` | `idempotency-key-reused` | The key was used for a different request. |
| `409` | `already-saved` | This revision is already saved. |
| `409` | `revision-conflict` | The revision is stale; the problem carries `currentRevision`. |
| `409` | `draft-changed` | The submitted days are not the persisted revision. |
| `422` | `schedule-too-large` | More than 7 days or 12 stops per day. |
| `422` | `invalid-schedule` | V1-V5 violations; the problem carries `violations`. |
| `503` | `validation-data-unavailable` | Catalog, travel matrix or weather data is unavailable. |

## Errors

Every failure is a safe `application/problem+json` with `type`, `title`,
`status`, `detail`, `instance` and `code`; Save and revision conflicts may add
`currentRevision`, and Save validation adds `violations`. Errors never include
private draft content.

## Invariants

- No schedule exists for a run until the owner persists the first revision.
- The private draft is owner-only: reads, writes and Save require the owner,
  the current session and membership in the bound group (Save).
- Revisions are immutable; every change is a new revision with an incremented
  `current_revision`.
- A graph-2 internal handoff may still create a revision when Core itself
  initiates it, but the owner-facing flow never depends on it.

## Open questions

1. Should `POST /agent/runs/{runId}/draft` verify the submitted days against
   the Cloudinary draft asset, so a client cannot bind unrelated content?
2. Exact retention of private revisions that are never saved remains open.
3. `PUT /schedules/{scheduleId}/draft` does not currently add `currentRevision`
   to a `revision-conflict` problem; Save does.

## Bản tiếng Việt (tóm tắt)

**Trạng thái:** contract của luồng draft-first, đã được cài đặt trên nhánh
`feature/f5-draft-first-handoff` (chờ review). Owner đọc và sửa draft của
Graph 2 trước; Core chỉ tạo schedule và revision riêng tư đầu tiên khi owner
lưu phần đã xem lại.

**Năm endpoint**

- `GET /agent/runs/{runId}/itinerary-draft`: owner đọc draft Graph 2 kèm
  `scheduleId`, `revision`, `savedRevision` (là `null` nếu chưa bind). Lỗi:
  `401 unauthenticated`, `404 run-not-found`, `404 draft-not-ready`,
  `502 draft-unavailable`.
- `POST /agent/runs/{runId}/draft`: owner gửi `{ "days": [...] }`, Core tạo
  schedule (`current_revision = 1`, `saved_revision = null`) và revision 1.
  Trả `201` khi tạo, `200` nếu run đã có schedule. Lỗi:
  `400 invalid-draft-request`, `401 unauthenticated`,
  `403 security-validation-failed`, `403 not-schedule-owner`,
  `404 run-not-found`, `409 draft-not-ready`.
- `GET /schedules/{scheduleId}/draft`: owner đọc revision hiện tại
  (`scheduleId`, `revision`, `savedRevision`, `days`,
  `removedPinnedPlaceIds`). Không phải owner, schedule không tồn tại hay
  session sai đều nhận cùng `404 draft-not-found` để không lộ nội dung riêng
  tư.
- `PUT /schedules/{scheduleId}/draft`: owner gửi `{ "revision", "days" }`, tạo
  revision mới (`current_revision + 1`). Lỗi: `409 revision-conflict` khi
  revision cũ, `409 draft-already-saved` khi bản hiện tại đã Save,
  `403 not-schedule-owner`, `404 schedule-not-found`.
- `POST /schedules/{scheduleId}/save`: F6 kiểm tra đúng revision đã lưu với
  V1–V5 rồi công bố. Cần `Idempotency-Key`. `201` lần đầu, `200` khi retry
  giống hệt. `422 invalid-schedule` kèm `violations`, `409 revision-conflict`
  kèm `currentRevision`, `409 draft-changed` nếu `days` khác bản đã lưu.

**Dạng dữ liệu chung:** `days` gồm 1–7 ngày, mỗi ngày 1–12 stop, mỗi stop ít
nhất một item `{ itemId, travelerAlias, quantity }` cùng `placeId`, `startTime`,
`endTime`. Object đóng: trường lạ bị từ chối. Dữ liệu lưu dạng JSONB nên thứ
tự key không được giữ nguyên - client phải ghép stop/item theo `placeId` và
`itemId`/`travelerAlias`, không theo vị trí trong mảng.
