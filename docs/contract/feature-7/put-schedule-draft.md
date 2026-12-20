# Contract Feature 7 - `PUT /schedules/{scheduleId}/draft`

> Bản gốc (tiếng Việt) theo mục "English required" của rubric: tài liệu nộp dùng tiếng Anh, bản dịch tiếng Việt ở `knowledge/contract/feature-7/`. Quy ước chung:
> [`README.vi.md`](README.md).

Trạng thái: hành vi hiện có trong code (`ScheduleDraftsController.Update`,
`ScheduleDraftStore.UpdateAsync`), được đặc tả lại ở đây.

Ghi chỉnh sửa của owner thành một revision riêng tư mới (append-only). Đây là
cơ chế chống ghi đè âm thầm khi hai người cùng sửa (AC7).

## Request

- Authentication + CSRF bắt buộc (`X-CSRF-TOKEN`).
- Content type: `application/json`; không query; body tối đa 262144 byte.

```json
{
  "revision": 3,
  "days": [ { "date": "2026-12-21", "stops": [ { "start": "09:00", "end": "10:00", "place": "p001", "items": [ { "item": "i001", "qty": 2, "for": ["m1"] } ] } ] } ]
}
```

Giới hạn cấu trúc (từ code): `revision` ≥ 1; 1-7 ngày; mỗi ngày 1-12 stop; mỗi
stop tối thiểu 1 item. Vi phạm trả `400 invalid-draft-request`.

## Xử lý

1. Xác thực session, CSRF, content type và schema.
2. `revision` gửi lên là **expectedRevision**. Nếu khác `CurrentRevision` của schedule: `409 revision-conflict` (AC7). Hai người cùng sửa từ một revision thì chỉ một cái được áp dụng; cái kia không âm thầm ghi đè.
3. Nếu revision đã Save: `409 draft-already-saved`.
4. Nếu schedule chưa có draft có thể review: `409 draft-not-ready`.
5. Ghi revision mới = `expectedRevision + 1` và trả lại.

## Response

- `200 application/json`: draft mới (`scheduleId`, `revision`, `savedRevision`, `days`).

## Lỗi

| `code` | Status | Điều kiện |
| --- | --- | --- |
| `invalid-draft-request` | 400 | JSON/schema sai, có query, sai content type, vượt giới hạn |
| `unauthenticated` | 401 | Không có session hợp lệ |
| `security-validation-failed` | 403 | CSRF/origin sai |
| `draft-not-ready` | 409 | Chưa có draft có thể review |
| `draft-already-saved` | 409 | Schedule đã Save |
| `revision-conflict` | 409 | ExpectedRevision lạc hậu |

## Tiêu chí chấp nhận liên quan

- AC3: dời stop giữ nguyên giờ/item và đúng thứ tự người dùng sửa.
- AC7: hai update cùng expectedRevision thì chỉ một áp dụng, cái kia 409.
- AC9: thử lại sau lỗi không tạo thêm lần hoàn thành.

## Case test dự kiến

1. PUT hợp lệ: 200, revision tăng một.
2. Hai PUT cùng expectedRevision: một 200, một 409 `revision-conflict`.
3. PUT sau khi đã Save: 409 `draft-already-saved`.
4. Body có 13 stop trong một ngày: 400.
