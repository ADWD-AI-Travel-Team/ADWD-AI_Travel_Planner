# PA6 · Phase 01 — Kiến trúc và thành phần dùng chung

01/01/2027 · `refactor/pa6-release-readiness` · `3ef414ed1577ef088e0c93c782ba1be9ede643fa`

**Kết luận:** Các tham chiếu project khớp bốn trường hợp mà test quy định. Tuy vậy, Application còn gọi EF Core, Domain gắn với Identity và MediatR, còn lớp lưu lịch kiêm điều phối một phần nghiệp vụ. Đây là nhận xét từ mã nguồn, không phải bốn lỗi runtime. Phần khảo sát là baseline; kết quả triển khai local ở cuối bài. Mốc dòng bên dưới áp dụng cho SHA trên.

## 1. Phụ thuộc khi biên dịch

Mũi tên `A → B` nghĩa là A khai báo `ProjectReference` đến B, không phải B luôn được gọi khi chạy.

```mermaid
flowchart LR
    WebApi --> Application
    WebApi --> Infrastructure
    Infrastructure --> Application
    Infrastructure --> Domain
    Application --> Domain
```

Đối chiếu [WebApi](../../src/WebApi/AITravelPlanner.WebApi.csproj), [Infrastructure](../../src/Infrastructure/AITravelPlanner.Infrastructure.csproj), [Application](../../src/Application/AITravelPlanner.Application.csproj), [Domain](../../src/Domain/AITravelPlanner.Domain.csproj) với [ProjectReferenceTests](../../tests/AITravelPlanner.ArchitectureTests/ProjectReferenceTests.cs). Test đọc XML và so sánh tên project, không xét `PackageReference`, logic trong từng hàm hay dịch vụ Python và React. Vì vậy không thể dùng kết quả này để khẳng định Domain độc lập với framework.

### Khởi động và DI

- [Program.cs](../../src/WebApi/Program.cs#L183) lắp ghép Application và Infrastructure. [Application DI](../../src/Application/DependencyInjection.cs) đăng ký validators, MediatR và `ValidationPipelineBehavior`. Chỉ những request đi qua pipeline tương ứng mới hưởng kiểm tra đó.
- [Infrastructure DI](../../src/Infrastructure/DependencyInjection.cs#L41) cấu hình `AppDbContext`, interceptor `Graph1CommitClock`, các port scoped như `IScheduleSave → ScheduleSave` (dòng 84), event bus singleton và hai job Quartz (dòng 97–123). WebApi biết Infrastructure để lắp ghép; interface Save nằm trong Application, không cần tham chiếu ngược.
- [HTTP pipeline](../../src/WebApi/Program.cs#L231): exception handler → đặt no-store cho một số route nhóm → OpenAPI ở Development hoặc forwarded headers ngoài Development → HTTPS redirection → CORS → endpoints (`MapPlaces`, controllers, health). Save đặt `SetNoStore()` riêng. CORS không cấp quyền ghi.

## 2. Request: công bố nháp thủ công

```mermaid
sequenceDiagram
    actor U as Người lập lịch
    participant UI as ManualPlanningPage
    participant API as SchedulesController
    participant S as ScheduleSave
    participant DB as PostgreSQL
    participant V as ScheduleValidator
    U->>UI: Save
    UI->>API: POST /schedules/{id}/save qua saveSchedule
    API->>API: Session, CSRF, Origin, JSON, Idempotency-Key
    API->>S: IScheduleSave.SaveAsync(caller, schedule, key, request)
    S->>DB: Giao dịch, khóa và đọc lịch, nhóm, mutation
    alt Đã xử lý cùng key và nội dung
        S-->>API: 200, kết quả đã lưu
    else Yêu cầu mới hợp lệ về quyền và revision
        S->>V: Validate(context, request, out totals)
        alt Có vi phạm
            S-->>API: 422, không công bố
        else Đạt
            S->>DB: Lưu revision, mutation, FirstSavedAt nếu lần đầu và commit
            S-->>API: 201, SaveResult
        end
    end
    API-->>UI: SaveResult hoặc ProblemDetails
    UI-->>U: Tổng chi phí hoặc lý do từ chối
```

| Trách nhiệm | Bằng chứng và ranh giới |
|---|---|
| Tương tác | [ManualPlanningPage:664](../../src/WebFrontend/src/pages/ManualPlanningPage.tsx#L664) chuyển stops thành days, tạo UUID, gọi [saveSchedule:205](../../src/WebFrontend/src/apis/itinerary.ts#L205). UI chỉ báo thành công sau response. Bấm lại sinh UUID mới, không đồng nghĩa với replay cùng key. |
| Xác thực và chống giả mạo | [GroupApiControllerBase:42–70](../../src/WebApi/Controllers/GroupApiControllerBase.cs#L42) lấy cookie `session_id`, kiểm tra caller qua auth service, CSRF và Origin nếu có. [Controller](../../src/WebApi/Controllers/SchedulesController.cs#L40) trả 401 nếu thiếu caller, 403 khi kiểm tra bảo vệ mutation thất bại. |
| Parsing và kiểm tra đầu vào | Controller đọc JSON, từ chối thuộc tính lạ, trùng khóa cấp đầu, revision không hợp lệ hoặc header UUID sai định dạng (400). Sau đó gọi port trực tiếp ở dòng 88, không qua `ISender.Send`. |
| Kiểm tra cần I/O | [SaveOnceAsync:101–142](../../src/Infrastructure/Schedules/ScheduleSave.cs#L101): lịch bị bỏ → 404; sai owner hoặc không còn trong nhóm → 403; thành viên thay đổi, dùng lại key với nội dung khác hoặc sai revision → 409. Kiểm tra replay trước khi từ chối revision cũ nhưng sau kiểm tra quyền. |
| Quy tắc nghiệp vụ | Giới hạn 1–7 ngày, 1–12 điểm/ngày được kiểm tra trong store. [ScheduleValidator](../../src/Application/Schedules/ScheduleValidator.cs) nhận dữ liệu đã tập hợp để kiểm tra và tính tổng. Không giao quyết định này cho React. |
| Ghi bền vững | [ScheduleSave:256–260](../../src/Infrastructure/Schedules/ScheduleSave.cs#L256) chỉ đặt `FirstSavedAt` khi chưa có; `SaveChangesAsync` và commit là hai thao tác riêng. Xem [test F7](../../tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs) cho replay và nháp đã bỏ. |

## 3. Background job: Graph 1 tìm địa điểm

Luồng này bắt đầu khi tạo run, **không phải** bước kế tiếp của Save ở trên.

```mermaid
sequenceDiagram
    participant R as Graph1RunCreator
    participant DB as PostgreSQL
    participant Q as Quartz Outbox job
    participant H as MediatR handler
    participant B as RabbitMQ
    participant W as Python worker
    participant C as Core API
    R->>DB: Ghi session, run, dispatch intent và outbox trong giao dịch
    Q->>DB: Đọc message chưa processed
    Q->>H: Publish PlanningRequestedIntegrationEvent
    H->>B: IntegrationEventPublisher qua RabbitMqEventBus
    H-->>Q: Publish trả về thành công
    Q->>DB: Ghi ProcessedOnUtc và lưu batch
    B-->>W: Giao lệnh bất đồng bộ
    W->>C: Claim với runId và commandId, đọc context
    W->>C: Gọi tool, gửi proposal, complete khi hợp lệ
```

1. [Graph1RunCreator:175–190](../../src/Infrastructure/Graph1/Graph1RunCreator.cs#L175) tạo `PlanningRequestedIntegrationEvent` và ghi outbox **tường minh**. `command.Id` nối dispatch intent với outbox. Đây không phải đường gom domain events tự động của [AppDbContext:111–134](../../src/Infrastructure/Persistence/Contexts/AppDbContext.cs#L111). Context gom event từ entity, ghi qua EF rồi mới xóa danh sách event trong bộ nhớ.
2. Hai trigger riêng chạy mỗi 5 giây: outbox và `Graph1RecoveryJob`. [OutboxProcessingBackgroundService:47–139](../../src/Infrastructure/BackgroundJobs/OutboxProcessingBackgroundService.cs#L47) đọc hàng chưa xử lý, giải tuần tự rồi gọi MediatR. [PublishPlanningRequestedHandler](../../src/Application/Graph1/PlanningRequestedIntegrationEvent.cs) chuyển tiếp qua port phát sự kiện. Lỗi publish sau retry để message pending; nhánh `MarkAsFailed` có ghi `ProcessedOnUtc` kèm lỗi. Không suy ra thành công chỉ từ timestamp.
3. [FastAPI lifespan](../../src/PlannerAgent/app/main.py#L42) khởi động consumer. [Handler:54](../../src/PlannerAgent/app/messaging/integration_event_handlers.py#L54) gọi `execute_command(settings, run_id, event.id)`. [Runtime](../../src/PlannerAgent/app/agent/graph1_runtime.py#L699) giao tiếp với Core; [WorkerClaims](../../src/Infrastructure/Graph1/Graph1WorkerClaims.cs#L147) tra intent. Worker không tự quyết định quyền hoặc ghi lịch qua luồng này.
4. Broker có thể giao lệnh trước khi batch outbox được lưu. Nếu publish xong nhưng tiến trình dừng trước khi lưu trạng thái, có thể phát lại. Không hứa exactly-once. Cần kiểm thử giao lặp cùng command và kiểm tra trạng thái run bên Core; [test tích hợp F4](../../tests/AITravelPlanner.ContractTests/Feature4Graph1FullIntegrationTests.cs) là điểm bắt đầu, chưa phải bằng chứng cho mọi tình huống crash.

## 4. Các điểm lệch so với kiến trúc mục tiêu

| Mã | Bằng chứng | Hệ quả và đề xuất review |
|---|---|---|
| A01 | [PagedList.CreateAsync](../../src/Application/Shared/PagedList.cs) gọi `CountAsync` và `ToListAsync` của EF. Caller: [MemberProfileRepository:94](../../src/Infrastructure/Persistence/Repositories/MemberProfileRepository.cs#L94), [PlaceRepository:120](../../src/Infrastructure/Persistence/Repositories/PlaceRepository.cs#L120). | Application phụ thuộc cách chạy truy vấn. Đề xuất giữ kết quả phân trang tại Application, chuyển phần chạy query xuống Infrastructure. Kiểm tra caller khác trước khi bỏ API/package. |
| A02 | [User:6](../../src/Domain/Entities/User.cs#L6) kế thừa `IdentityUser<Guid>`; [IDomainEvent:5](../../src/Domain/Common/IDomainEvent.cs#L5) kế thừa `INotification`. | Domain không thuần framework. Đây là đánh đổi hiện hữu, chưa có bằng chứng cần thay trước demo. Tách Identity có thể ảnh hưởng mapping; đổi event có thể ảnh hưởng định tuyến và đọc outbox cũ. Hoãn. |
| A03 | `SaveOnceAsync` vừa khóa và truy vấn, vừa so tập thành viên, quyết định replay, giới hạn số điểm và gọi validator (dòng 101–215). | Quy tắc và I/O đan xen khiến test chính sách phải dựng DB. Tách trước phép kiểm tra cấu trúc thuần, giữ nguyên vị trí gọi và thứ tự mã lỗi. Không đưa khóa DB ra ngoài transaction. |
| A04 | [GroupMembershipLock](../../src/Infrastructure/Persistence/GroupMembershipLock.cs#L8) khóa `groups` rồi `group_memberships` bằng `FOR UPDATE`; được dùng cả trong [draft](../../src/Infrastructure/Schedules/ScheduleDraftStore.cs), Save và [working copy](../../src/Infrastructure/Schedules/ScheduleWorkingCopyStore.cs). | Tên gợi ý chỉ dùng cho Graph 1 trong khi đây là khóa dùng chung. Là vấn đề đặt tên, không phải bằng chứng deadlock. |

## 5. Bảng review đổi tên và di chuyển — chưa áp dụng

| Hiện tại | Trách nhiệm | Đề xuất / tầng | Lý do | Rủi ro | Kiểm thử trước và sau |
|---|---|---|---|---|---|
| `Graph1GroupLock` | Khóa nhóm và thành viên | `GroupMembershipLock` / Infrastructure | Nêu tài nguyên, dùng chung | Thấp nếu giữ nguyên SQL và thứ tự khóa | F4 tạo run, F7 Save, F8 working copy; thêm thử song song |
| `PagedList<T>.CreateAsync` | Đếm, cắt trang qua EF | `EfPageReader.ReadAsync` / Infrastructure | Tách truy vấn khỏi kiểu kết quả | Trung bình: caller, phân trang | Want-to-go và visited: trang đầu, cuối, vượt tập, page size sai |
| Điều kiện `request.Days.Count` trong `SaveOnceAsync` | Giới hạn kích thước | `ScheduleSizeLimits.Allows` / Application | Test thuần mà không thêm interface | Trung bình: thứ tự lỗi | 0/1/7/8 ngày, 0/1/12/13 điểm; giữ 422 và ưu tiên 409 |
| `OutboxProcessingBackgroundService` | Job do Quartz kích hoạt | `ProcessOutboxJob` / Infrastructure, hoãn | Phân biệt `IJob` với hosted service | Cao: DI tạo `JobKey` từ `nameof`, trigger phụ thuộc key | Kiểm tra đăng ký, tên job/trigger và publish/retry trước khi đổi |
| `Graph1RunCreator`, `Graph1WorkerClaims` | Tạo run và claim của Graph 1 | Giữ tên | Phạm vi đúng workflow | Đổi đồng loạt dễ lẫn tên nội bộ và dữ liệu | F4 replay, claim và integration |
| F1: [PlacesEndpoints](../../src/WebApi/Places/PlacesEndpoints.cs), `ListPlaces` | HTTP catalog và use case | Giữ tên | Đã mô tả nghiệp vụ, F1 là nhãn yêu cầu ở đây | Không đổi route | Filters, invalid query, khoảng giờ mở cửa ở phase tiếp |
| `PlanningRequestedIntegrationEvent` | Định danh lệnh đã lưu | Giữ nguyên | Outbox lưu `AssemblyQualifiedName` | Cao: bản ghi cũ có thể không giải tuần tự được | Đọc bản ghi phiên bản cũ và kiểm tra consumer |

## Kết quả triển khai local, chưa commit

- A01 hoãn vì caller thuộc F2; A02 hoãn để tránh đổi mapping và định danh event.
- A03: [ScheduleSizeLimits](../../src/Application/Schedules/ScheduleSizeLimits.cs) chia sẻ giới hạn 1–7 ngày, 1–12 stop. Save kiểm tra revision trước kích thước, rồi mới đối chiếu draft. F8 giữ riêng con trỏ lỗi và status. Không áp vào draft rỗng ban đầu.
- A04: GroupMembershipLock và [PostgresTransactionErrors](../../src/Infrastructure/Persistence/PostgresTransactionErrors.cs) thuộc persistence. So với HEAD, chỉ đổi namespace và tên lớp. Khóa không thay kiểm tra quyền.
- F3/F4/F7 dùng TravelGroup.IsBudgetReady() khi đã tải đủ thành viên. F1 dùng chung ValidHours, không đổi overlap thành V2.
- 7 ca biên Save qua trước khi đổi. Lần chạy toàn bộ đầu lộ BUG-06. Sau sửa: 4 architecture + 481 contract/integration, không fail/skip. Format, lint, types đạt; một cảnh báo Fast Refresh. Chưa thử demo, stress concurrency hay LLM thật. Chờ review và rà tiếp từng feature.
