# F5 private drafts - target contract (draft-first binding)

Status: proposed target contract, not yet approved. It changes when the run's
schedule identity is created: the owner reads and edits the Graph 2 draft
first, and Core persists the first private revision only when the owner
persists their review. It does not rely on the removed Graph 2 draft-handoff
document; the owner-first flow is the basis.

Related: [F5 spec](../../Specs/feature-5-human-confirmations-and-private-drafts.md),
[F6 Save spec](../../Specs/feature-6-backend-validator.md), and the schedule
tables in [the schema](../../database/schema.md).

## Scope

- `POST /agent/runs/{runId}/draft` - the owner persists the run's first private
  schedule revision from the Graph 2 draft.
- `GET /schedules/{scheduleId}/draft` - the owner reads the current private
  revision (existing).
- `PUT /schedules/{scheduleId}/draft` - the owner persists edits as a new
  private revision (existing).
- `POST /schedules/{scheduleId}/save` - F6 validates and publishes
  (existing, unchanged by this contract).

Out of scope: owner-facing group reads after Save, collaborative editing
(F8), manual creation (F7), and any change to V1-V5.

## Flow

1. Graph 2 finishes and uploads the run's draft asset (Cloudinary
   `<runId>_drafting.json`). No schedule row is required at this point.
2. The owner reads the draft with `GET /agent/runs/{runId}/itinerary-draft`.
   The response carries `scheduleId`, `revision` and `savedRevision` only if a
   private revision already exists; otherwise they are `null`.
3. The owner reviews and edits the draft in the UI.
4. On the first persist, the client calls `POST /agent/runs/{runId}/draft`
   with the reviewed days. Core creates one `schedules` row
   (`current_revision = 1`, `saved_revision = null`) and revision 1. Nothing is
   published.
5. Later edits use `PUT /schedules/{scheduleId}/draft`.
6. Save uses `POST /schedules/{scheduleId}/save`; only F6 can set
   `saved_revision`.

## Owner-first binding

`POST /agent/runs/{runId}/draft`

Authentication: an enabled owner session (`401` without one) plus CSRF token
and Origin validation (`403` on failure), like the other owner mutations.
`Cache-Control: no-store`.

Request body (closed object, `application/json`):

```json
{
  "days": [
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
}
```

Rules:

- `days` has 1-7 days, each with 1-12 stops, each stop with at least one item;
  extra fields are rejected (`400 invalid-draft-request`).
- The run must exist, belong to the caller, and be in
  `candidates_confirmed` (`409 draft-not-ready` otherwise). Only the planning
  owner may bind the draft (`403 not-schedule-owner`).
- The run maps to at most one schedule (`schedules.planning_session_id` is
  unique). If one already exists, the operation returns the current revision
  with `200` and creates nothing.
- The first revision stores `removed_pinned_place_ids = []`, a canonical
  `content_hash`, and `edited_by_account_id` set to the owner.
- The operation never validates against the catalog and never sets
  `saved_revision`. F6 remains the only publication path.

Success response:

```json
{
  "scheduleId": "…",
  "revision": 1,
  "savedRevision": null,
  "days": [ … ]
}
```

`201` is returned when the schedule is created; `200` when it already existed.

## Errors

Safe `application/problem+json` with `type`, `title`, `status`, `detail`,
`instance` and `code`.

| HTTP | Code | Condition |
| --- | --- | --- |
| `400` | `invalid-draft-request` | Invalid JSON, closed-object violation or structural bounds. |
| `401` | `unauthenticated` | Missing or invalid session. |
| `403` | `security-validation-failed` | Missing/invalid CSRF token or Origin. |
| `403` | `not-schedule-owner` | Caller is not the planning owner. |
| `404` | `run-not-found` | Unknown run for the caller. |
| `409` | `draft-not-ready` | The run has no reviewable Graph 2 draft. |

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

## Bản tiếng Việt

**Trạng thái:** contract đề xuất, chưa được duyệt. Nó thay đổi thời điểm tạo
schedule cho một run: trước đây Core tạo schedule ngay khi Graph 2 handoff;
theo hướng của teammate, owner đọc và sửa draft trước, và Core chỉ ghi revision
riêng tư đầu tiên khi owner lưu phần đã xem lại.

**Phạm vi**

- `POST /agent/runs/{runId}/draft` - owner lưu revision riêng tư đầu tiên của
  run từ draft của Graph 2.
- `GET /schedules/{scheduleId}/draft` - owner đọc revision hiện tại (đã có).
- `PUT /schedules/{scheduleId}/draft` - owner lưu chỉnh sửa thành revision mới
  (đã có).
- `POST /schedules/{scheduleId}/save` - F6 kiểm tra và công bố (đã có, không đổi).

Ngoài phạm vi: màn hình cho nhóm đọc sau khi Save, chỉnh sửa cộng tác (F8),
tạo thủ công (F7), và mọi thay đổi cho V1–V5.

**Luồng xử lý**

1. Graph 2 chạy xong và upload draft của run lên Cloudinary
   (`<runId>_drafting.json`). Lúc này chưa cần có schedule trong DB.
2. Owner đọc draft qua `GET /agent/runs/{runId}/itinerary-draft`. Response chỉ
   có `scheduleId`, `revision`, `savedRevision` nếu đã có revision riêng tư;
   ngược lại các trường này là `null`.
3. Owner xem và sửa draft trên UI.
4. Lần lưu đầu tiên: client gọi `POST /agent/runs/{runId}/draft` với các ngày
   đã xem lại. Core tạo một dòng `schedules` (`current_revision = 1`,
   `saved_revision = null`) và revision 1. Không có gì được công bố.
5. Các lần sửa tiếp theo dùng `PUT /schedules/{scheduleId}/draft`.
6. Save dùng `POST /schedules/{scheduleId}/save`; chỉ F6 được đặt
   `saved_revision`.

**Quy tắc cho `POST /agent/runs/{runId}/draft`**

- Xác thực: session enabled của owner (`401` nếu không có), cộng CSRF token và
  kiểm tra Origin (`403` nếu sai), giống các thao tác ghi khác. Response
  `Cache-Control: no-store`.
- Body là object đóng, `application/json`:
  `{ "days": [ { "date": "...", "stops": [ { "placeId", "startTime",
  "endTime", "items": [ { "itemId", "travelerAlias", "quantity" } ] } ] } ] }`
  với 1–7 ngày, mỗi ngày 1–12 stop, mỗi stop ít nhất một item; trường lạ bị từ
  chối (`400 invalid-draft-request`).
- Run phải tồn tại, thuộc caller và ở trạng thái `candidates_confirmed`
  (ngược lại `409 draft-not-ready`). Chỉ owner của planning được bind draft
  (`403 not-schedule-owner`).
- Một run ứng với tối đa một schedule (`schedules.planning_session_id` là
  unique). Nếu đã có, API trả revision hiện tại với `200` và không tạo gì.
- Revision đầu tiên lưu `removed_pinned_place_ids = []`, `content_hash` chuẩn
  hóa, và `edited_by_account_id` là owner.
- Thao tác này không validate với catalog và không bao giờ đặt
  `saved_revision`. F6 là đường công bố duy nhất.

**Response thành công**

`{ "scheduleId": "…", "revision": 1, "savedRevision": null, "days": [ … ] }`,
trả `201` khi tạo mới, `200` khi schedule đã tồn tại.

**Lỗi**

| HTTP | Code | Điều kiện |
| --- | --- | --- |
| `400` | `invalid-draft-request` | JSON sai, vi phạm object đóng hoặc vượt giới hạn. |
| `401` | `unauthenticated` | Thiếu hoặc sai session. |
| `403` | `security-validation-failed` | Thiếu/sai CSRF token hoặc Origin. |
| `403` | `not-schedule-owner` | Caller không phải owner của planning. |
| `404` | `run-not-found` | Run không tồn tại với caller. |
| `409` | `draft-not-ready` | Run chưa có draft Graph 2 để xem. |

**Bất biến**

- Chưa có schedule cho run cho đến khi owner lưu revision đầu tiên.
- Draft riêng tư chỉ owner thấy: đọc, ghi và Save cần owner, session hiện tại,
  và tư cách thành viên nhóm (đối với Save).
- Revision là bất biến; mỗi thay đổi là revision mới với `current_revision`
  tăng dần.
- Một handoff nội bộ từ Graph 2 vẫn có thể tạo revision nếu Core chủ động,
  nhưng luồng cho owner không phụ thuộc vào nó.

**Câu hỏi mở**

1. Có nên kiểm tra `days` gửi lên khớp với asset `_drafting.json` để client
   không bind nội dung không liên quan?
2. Thời gian lưu giữ các revision riêng tư không bao giờ được Save vẫn chưa
   chốt.

