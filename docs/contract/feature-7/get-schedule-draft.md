# Contract Feature 7 - `GET /schedules/{scheduleId}/draft`

> Bản gốc (tiếng Việt) theo mục "English required" của rubric: tài liệu nộp dùng tiếng Anh, bản dịch tiếng Việt ở `knowledge/contract/feature-7/`. Quy ước chung:
> [`README.vi.md`](README.md).

Trạng thái: hành vi hiện có trong code (`ScheduleDraftsController.Read`,
`ScheduleDraftStore.ReadAsync`), được đặc tả lại ở đây.

Đọc draft riêng tư của owner. Chỉ chủ draft đọc được; thành viên khác của group
không thấy nội dung trước khi Save (AC5).

## Request

- Authentication: bắt buộc; chỉ owner.
- Không body, không query.

## Response

- `200 application/json`:

```json
{
  "scheduleId": "0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0",
  "revision": 3,
  "savedRevision": 0,
  "days": [ { "date": "2026-12-21", "stops": [ ... ] } ],
  "removedPinnedPlaceIds": []
}
```

| Trường | Ý nghĩa |
| --- | --- |
| `scheduleId` | Lịch trình sở hữu draft |
| `revision` | Revision hiện tại (dùng làm expectedRevision cho PUT) |
| `savedRevision` | Revision đã Save gần nhất, 0 nếu chưa |
| `days` | Nội dung các ngày (schema `SaveDay`) |
| `removedPinnedPlaceIds` | Các địa điểm bị bỏ khỏi lịch |

## Lỗi

| `code` | Status | Điều kiện |
| --- | --- | --- |
| `unauthenticated` | 401 | Không có session hợp lệ |
| `draft-not-found` | 404 | Draft không tồn tại hoặc không thuộc người gọi (không phân biệt, để không lộ sự tồn tại) |

## Tiêu chí chấp nhận liên quan

- AC5: draft chưa đầy đủ vẫn được lưu riêng tư và đọc lại được với đúng nội dung; thành viên khác không đọc được.

## Case test dự kiến

1. Owner đọc lại đúng nội dung vừa ghi.
2. Thành viên thứ hai của group nhận 404 và không thấy nội dung.
3. Revision và savedRevision đúng sau khi Save.
