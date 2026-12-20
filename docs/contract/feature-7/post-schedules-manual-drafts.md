# Contract Feature 7 - `POST /schedules/manual-drafts`

> Bản gốc (tiếng Việt) theo mục "English required" của rubric: tài liệu nộp dùng tiếng Anh, bản dịch tiếng Việt ở `knowledge/contract/feature-7/`. Quy ước chung:
> [`README.vi.md`](README.md).

Trạng thái: **đề xuất**; route này chưa có trong code. Tài liệu mô tả hành vi F7
dự kiến để nhóm rà soát trước khi triển khai.

Tạo một planning session và draft riêng tư rỗng cho chế độ manual, gắn với active
group đã chọn. Không gọi model, không tạo agent run hay confirmation giả (AC1).

## Request

- Authentication: bắt buộc (cookie session).
- CSRF: bắt buộc, header `X-CSRF-TOKEN`.
- Content type: `application/json`.
- Query: không có.

Body (đề xuất, cần chốt):

```json
{
  "groupId": "8f14e45f-ea6e-4c48-a1b2-1f7c2d3e4a5b",
  "dates": ["2026-12-21"],
  "hours": { "from": "08:00", "to": "20:00" },
  "startingPoint": "p010"
}
```

| Trường | Quy tắc |
| --- | --- |
| `groupId` | UUID của active group mà người gọi là thành viên |
| `dates` | 1-7 ngày, `YYYY-MM-DD`, không trùng |
| `hours` | Khung giờ mỗi ngày, `HH:mm`, `from` trước `to` |
| `startingPoint` | Source place ID hỗ trợ, hoặc bỏ trống |

## Xử lý

1. Xác thực session, CSRF, content type và schema.
2. Kiểm tra owner của session và thành viên của `groupId`.
3. Đọc tổng group và cap của mọi thành viên hiện tại; nếu tổng chưa đặt hoặc một cap là `null` thì trả `422 budget-not-configured` và **không** tạo session hay draft (AC10).
4. Tạo planning session origin `manual`, không gắn run.
5. Tạo draft revision 1 với mảng stop rỗng, gắn context group.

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

## Lỗi

| `code` | Status | Điều kiện |
| --- | --- | --- |
| `unauthenticated` | 401 | Không có session hợp lệ |
| `security-validation-failed` | 403 | CSRF/origin sai |
| `group-not-found` | 404 | Group không tồn tại hoặc người gọi không là thành viên |
| `budget-not-configured` | 422 | Tổng group hoặc cap thành viên chưa đặt; không tạo draft |

## Tiêu chí chấp nhận liên quan

- AC1: `creationMode=manual`, `runId=null`, revision 1, không model call, plan gắn group đã chọn, group dùng lại cho plan khác được.
- AC10: group chưa cấu hình bị từ chối trước khi tạo draft.

## Case test dự kiến

1. Group đã cấu hình đủ: 201 với body như trên.
2. Group thiếu tổng hoặc cap: 422 và không có bản ghi session/draft nào.
3. Người gọi không thuộc group: 404.
4. Thiếu CSRF: 403.
