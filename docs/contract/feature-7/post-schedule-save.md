# Contract Feature 7 - `POST /schedules/{scheduleId}/save`

> Bản gốc (tiếng Việt) theo mục "English required" của rubric: tài liệu nộp dùng tiếng Anh, bản dịch tiếng Việt ở `knowledge/contract/feature-7/`. Quy ước chung:
> [`README.vi.md`](README.md).

Trạng thái: hành vi hiện có trong code (`SchedulesController.Save`,
`ScheduleSave`), được đặc tả lại ở đây.

Validate rồi công bố lịch trình cho group, hoặc replay an toàn khi client thử lại.

## Request

- Authentication + CSRF bắt buộc.
- Header `Idempotency-Key`: UUID chuẩn; thiếu/sai trả `400 invalid-idempotency-key`.
- Content type: `application/json`; không query; body tối đa 262144 byte.

```json
{
  "revision": 3,
  "days": [ { "date": "2026-12-21", "stops": [ ... ] } ],
  "removedPinnedPlaceIds": []
}
```

## Xử lý

1. Xác thực session, CSRF, content type, idempotency key và schema.
2. Nếu khoá idempotency đã dùng cho cùng request: replay response trước (200), không tạo bản ghi mới (AC7, AC9).
3. Nếu `revision` lạc hậu: `409 revision-conflict`; nếu đã lưu: `409 already-saved`; nếu context group đổi: `409 planning-context-changed`.
4. Chạy validator V1-V5 trên dữ liệu backend tin cậy. Vi phạm trả `422 invalid-schedule` kèm danh sách `{rule, code, message, placeId}`; nội dung đó **không** được công bố (AC6). Giá thiếu/không đọc được không được coi là 0 hay hợp lệ (AC8).
5. Lưu thành công thì lịch trình hiện cho các thành viên của group đã gắn.

## Response

- `201 application/json`: `SaveResult` ở lần lưu đầu.
- `200 application/json`: `SaveResult` khi replay cùng `Idempotency-Key`.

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

## Lỗi

| `code` | Status | Điều kiện |
| --- | --- | --- |
| `invalid-save-request` | 400 | Body sai JSON/schema, có query, sai content type |
| `invalid-idempotency-key` | 400 | Thiếu/sai `Idempotency-Key` |
| `unauthenticated` | 401 | Không có session hợp lệ |
| `security-validation-failed` | 403 | CSRF/origin sai |
| `revision-conflict` | 409 | Revision lạc hậu |
| `already-saved` | 409 | Revision này đã lưu |
| `planning-context-changed` | 409 | Group/ngân sách đổi từ lúc planning |
| `idempotency-key-reused` | 409 | Khoá dùng cho request khác |
| `schedule-too-large` | 422 | Vượt giới hạn cấu trúc |
| `invalid-schedule` | 422 | Vi phạm V1-V5 |
| `budget-not-configured` | 422 | Tổng group/cap chưa cấu hình |

## Tiêu chí chấp nhận liên quan

- AC6: manual không được miễn V1-V5.
- AC7: Save lặp giữ một schedule chung; sau Save, cập nhật riêng tư bị từ chối.
- AC8: không đọc được giá thì không báo 0/hợp lệ.
- AC9: wall time tính cả chờ, lỗi và tiếp tục; thử lại không tạo lần hoàn thành thứ hai.

## Case test dự kiến

1. Hai POST cùng Idempotency-Key: 201 rồi 200, chỉ một schedule chung.
2. Save nội dung vi phạm V2/V3/V4/V5: 422 `invalid-schedule`, không công bố.
3. Save revision lạc hậu: 409 `revision-conflict`.
4. Group chưa cấu hình: 422 `budget-not-configured`.
