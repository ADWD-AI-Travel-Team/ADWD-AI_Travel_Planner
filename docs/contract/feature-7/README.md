# Contract Feature 7 - Lập lịch trình thủ công

> Bản gốc (tiếng Việt) theo mục "English required" của rubric: tài liệu nộp dùng tiếng Anh, bản dịch tiếng Việt ở `knowledge/contract/feature-7/`. Spec gốc:
> [`docs/Specs/feature-7-manual-planning.md`](../../../docs/Specs/feature-7-manual-planning.md),
> bản dịch: [`feature-7-manual-planning.vi.md`](../../../knowledge/Specs/feature-7-manual-planning.vi.md).

Trạng thái: đề xuất để nhóm rà soát; không khẳng định đã được triển khai đầy đủ.

Bộ contract này gồm một file cho mỗi endpoint:

- [`POST /schedules/manual-drafts`](post-schedules-manual-drafts.md) - tạo planning session và draft riêng tư rỗng cho chế độ manual (đề xuất; chưa có trong code).
- [`GET /schedules/{scheduleId}/draft`](get-schedule-draft.md) - đọc draft riêng tư của owner.
- [`PUT /schedules/{scheduleId}/draft`](put-schedule-draft.md) - ghi chỉnh sửa thành revision riêng tư mới.
- [`POST /schedules/{scheduleId}/save`](post-schedule-save.md) - validate và công bố lịch trình cho group.

Ba endpoint cuối đã có route và hành vi trong code hiện tại (`ScheduleDraftsController`,
`SchedulesController`, `ScheduleDraftStore`, `ScheduleSave`); phần mô tả bám theo
code đó, và những điểm còn là đề xuất được ghi rõ. Mọi giá trị, giới hạn và mã lỗi
đã ghi đều lấy từ code tại thời điểm viết; nếu code thay đổi thì contract phải cập
nhật theo.

## 1. Quy ước chung

### Mục đích, quyền truy cập và định danh

Các endpoint phục vụ một thành viên dựng lịch trình thủ công cho group của mình:
tạo draft riêng tư, đọc/sửa draft, rồi Save để công bố cho group. Không endpoint
nào gọi model: F7 không tạo agent run, `runId` là `null`.

- Xác thực: session hợp lệ và đang hoạt động bắt buộc (cookie). Thiếu hoặc hết hạn trả `401 unauthenticated`.
- Thao tác ghi (POST/PUT) cần CSRF: header `X-CSRF-TOKEN` hợp lệ và origin đúng. Sai trả `403 security-validation-failed`.
- Quyền sở hữu: chỉ chủ draft đọc/sửa được draft của mình; thành viên khác của group không đọc được draft trước khi Save.
- Định danh lịch trình là `scheduleId` (UUID) trong path.

### Wire format

- Request/response JSON UTF-8; request ghi phải có `Content-Type: application/json`.
- Tên property phân biệt chữ hoa/thường (camelCase); property lạ bị từ chối (`UnmappedMemberHandling.Disallow`).
- Thành công dùng `application/json`; lỗi dùng `application/problem+json`.
- Mọi response có `Cache-Control: no-store`.
- Query string không được hỗ trợ: có query trên các endpoint này bị từ chối `400`.
- Kích thước request body ghi tối đa 262144 byte.

### Định dạng lỗi

Lỗi ứng dụng là Problem Details (RFC 9457) với `type` dạng
`https://ai-travel.example/problems/{code}`, `title`, `status`, `detail`,
`instance` (đường dẫn request) và extension `code`. `status` trùng HTTP status.
Không đưa exception, SQL, đường dẫn local hay secret vào response.

## 2. Bảng lỗi chung

| `code` | Status | Điều kiện |
| --- | --- | --- |
| `unauthenticated` | 401 | Không có session hợp lệ/đang hoạt động |
| `security-validation-failed` | 403 | CSRF token hoặc origin không hợp lệ |
| `invalid-draft-request` | 400 | Body draft sai JSON/schema, có query, sai content type, vượt giới hạn cấu trúc |
| `invalid-save-request` | 400 | Body Save sai JSON/schema, có query, sai content type |
| `invalid-idempotency-key` | 400 | Thiếu hoặc sai header `Idempotency-Key` (phải là UUID chuẩn) |
| `draft-not-found` | 404 | Draft không tồn tại hoặc không thuộc người gọi |
| `run-not-found` | 404 | Run liên quan không tồn tại khi tạo draft |
| `draft-not-ready` | 409 | Run chưa có draft có thể review |
| `draft-already-saved` | 409 | Schedule đã Save, không sửa draft được nữa |
| `revision-conflict` | 409 | `revision` gửi lên khác revision hiện tại (có người đã ghi trước) |
| `planning-context-changed` | 409 | Thành viên/ngân sách group thay đổi từ lúc lập kế hoạch |
| `idempotency-key-reused` | 409 | Cùng `Idempotency-Key` dùng cho request khác |
| `already-saved` | 409 | Revision này đã được Save |
| `budget-not-configured` | 422 | Tổng group hoặc cap thành viên chưa cấu hình |
| `schedule-too-large` | 422 | Vượt giới hạn cấu trúc |
| `invalid-schedule` | 422 | Vi phạm V1-V5 (kèm danh sách vi phạm) |

## 3. Bất biến chung

- Draft là riêng tư; chỉ Save mới công bố. Revision bất biến, không sửa tại chỗ.
- `incomplete` (form chưa đầy đủ), `complete` (đủ dữ liệu) và `validator-valid`
  (qua V1-V5) là ba trạng thái khác nhau (AC5).
- Thứ tự stop đúng như người dùng sửa; dời stop không tự đổi giờ (AC3).
- Allocation thuộc thành viên cụ thể, không tự nhân bản hay tính phí trùng (AC4).
- Không tự bịa giờ, giá hay item miễn phí để Save được.
- Wall time của một request tính cả chờ, lỗi và tiếp tục (AC9).
