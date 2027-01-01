# PA6 — Nhật ký lỗi

Tổng hợp lại từ kết quả Phase 00 và commit `3ef414e`, không phải bản sao tài liệu cũ. BUG-06 phát hiện trên working tree Phase 01.

| Mục | Bằng chứng và xử lý | Giới hạn |
|---|---|---|
| 01 | [Save](../../src/Infrastructure/Schedules/ScheduleSave.cs) từng không persist FirstSavedAt. Dùng tracking; test retry đọc lại DB. | Không backfill. |
| 02 | Tab cũ Save draft đã archive trả 201 thay vì 404. [Test F7](../../tests/AITravelPlanner.ContractTests/Feature7ManualPlanningHttpContractTests.cs) kiểm tra từ chối. | Chưa thử hai tab thật. |
| 03 | [Discard](../../src/Infrastructure/Schedules/GroupPlanStore.cs) cập nhật có điều kiện chưa saved và chưa archive. | Phòng race; chưa tái hiện đồng thời. |
| 04 | [Worker test](../../src/PlannerAgent/tests/graph1_e2e_worker.py) timeout do mock không nhận verify. Dùng CA test và đọc song song hai stream. | Model giả. |
| 05 | [F8](../../tests/AITravelPlanner.ContractTests/Feature8CollaborativeWorkingCopyHttpContractTests.cs) từng trả 409 thay 429. Cố định clock và thử qua phút kế. | Chưa chứng minh nguyên nhân lần đầu. |
| 06 | [Save HTTP](../../tests/AITravelPlanner.ContractTests/ScheduleSaveHttpContractTests.cs): SingleAsync theo owner gặp nhiều session. Dùng GroupId fixture, tên member riêng và owner cụ thể. Tách 403 không phải owner khỏi 409 membership thay đổi. | Lỗi fixture, không phải lỗi production. 15/15 test lớp này đạt. |
