# Implementation Plan: job-retention

## Overview

Mục tiêu: kho `JobPosts` không phình mãi. Tin không nêu hạn được coi là hết hạn sau 3 tháng (admin chỉnh được). Tin hết hạn quá một thời gian thì được dọn, bằng một hàm dùng chung có hai cách kích hoạt: nút admin có xem trước, rồi lịch EventBridge chạy một Lambda mỗi đêm.

Ngôn ngữ: C# (.NET 8) cho backend và AWS SAM (`template.yaml`), TypeScript (Angular 20) cho giao diện. Thứ tự: sửa quy tắc hạn, thêm cài đặt, viết hàm dọn, mở API cho admin, làm giao diện, cuối cùng mới bật lịch. Lịch tự động chỉ bật sau khi bạn đã dọn tay và xem kết quả đúng.

Tài liệu liên quan: `docs/admin-job-settings.md` (các thiết lập tin đăng admin chỉnh được, dùng khi style giao diện), `docs/architecture/sererless-scaling.md`.

Quy ước khi thực hiện:
- Backend đang chạy trên máy chủ dự án. Khi build kiểm tra thì build ra thư mục tạm (`-p:OutDir=... -p:UseAppHost=false`) và hỏi chủ dự án trước khi dừng tiến trình.
- Migration chỉ được tạo, không tự áp dụng lên môi trường đích. Sao lưu (snapshot RDS) trước khi áp dụng.
- API đổi dữ liệu dùng `POST` hoặc `PUT`. CORS của `JobAggregatorApi` chỉ cho `GET,POST,PUT,OPTIONS`, nên không dùng `DELETE`.
- Mỗi route API phải khai báo riêng thành một event `Type: Api` trong `template.yaml`.
- Kiểm tra bằng `dotnet run --project tests/FacebookFlow.Checks -- --<cờ>`. Kiểm tra cần DB dùng Postgres thử ở cổng 55439, không dùng DB dev.

## Hiện trạng đã kiểm tra (2026-12-10)

- `CatalogSettings`: `DefaultExpiryDays` = 30 (mặc định trong code cũng là 30), `MaxPostAgeDays` = 90.
- 48 trong 116 tin có `ExpiresAt = NULL` và `ExpiryIsEstimated = false` (Facebook 30, Vieclam24h 18, lưu trước 27/11). Lúc admin đổi cài đặt, chỉ tin `ExpiryIsEstimated = true` được tính lại, nên 48 tin này không bao giờ hết hạn.
- Không có tác vụ nền nào xoá `JobPosts`. Chỉ `NonJobVerdicts` và `AccountLinkRequests` hết hạn được tự dọn.
- 81 liên kết `UserScrapedJobs` trỏ tới 78 trong 116 tin. Khoá ngoại `FK_UserScrapedJobs_JobPosts_JobPostId` là **CASCADE**: xoá một tin sẽ xoá luôn tin đó khỏi "Tin tôi đã cào" của người dùng. `FK_JobLocations_JobPosts_JobPostId` cũng CASCADE (không sao).
- `template.yaml` có `UserApiFunction` (API, timeout 30s), `DataFetcherFunction` (SQS, 300s), `AIProcessorFunction` (SQS, 900s) dùng chung `CodeUri: ./JobAggregator.Presentation/`, handler nằm trong `Functions.cs`. Chưa có event `Schedule` nào.

## Quyết định còn mở (chốt trước khi làm tác vụ 3)

- **D1. Giữ tin bao lâu sau khi hết hạn?** Đề xuất 30 ngày, lưu thành `PurgeAfterExpiredDays`, admin chỉnh được, khoảng 7 đến 730.
- **D2. Tin đã có người dùng lưu thì sao?** Đề xuất **không xoá** (chỉ xoá tin không ai lưu), vì cascade sẽ làm mất dữ liệu của người dùng. "Có người lưu" gồm: có dòng trong `UserScrapedJobs`, **`UserJobStatuses`** (dấu đã ứng tuyển / đã từ chối, FK CASCADE) hoặc **`ApplicationEmails`** (thư ứng tuyển đã gửi; FK SET NULL nên bản ghi còn nhưng mất liên kết tới tin). Hiện 78/116 tin đã có người lưu nên nhiều tin cũ sẽ ở lại. Nếu muốn xoá cả, phải báo trước cho người dùng.
- **D3. Xoá hẳn hay lưu trữ?** Đề xuất xoá hẳn ở MVP, kèm snapshot RDS. Lưu trữ (cột trạng thái ẩn) để sau nếu cần.
- **D4. Giờ chạy lịch.** Đề xuất 02:00 giờ Việt Nam, tức `cron(0 19 * * ? *)` (EventBridge dùng UTC).

## Tasks

- [ ] 1. Tin không nêu hạn: mặc định 3 tháng và vá tin cũ
  - [ ] 1.1 Đổi mặc định `DefaultExpiryDays` thành 90
    - Sửa `CatalogSettings.DefaultExpiryDaysValue` từ 30 sang 90 (`JobAggregator.DataAccess/Entities/CatalogSettings.cs`) và giá trị khởi tạo `days = 30` trong `catalog-settings.ts` thành 90.
    - Đổi hằng số chỉ ảnh hưởng dòng mới. Dòng hiện có (đang là 30) phải đổi qua trang `/admin/settings`: nhập 90 và ghi lý do. Việc đổi sẽ tự tính lại các tin có hạn ước tính.
  - [ ] 1.2 Vá 48 tin cũ chưa có hạn
    - Trong `PUT /api/admin/settings/catalog` (`CatalogSettingsEndpoints.cs`), mở rộng câu `ExecuteUpdateAsync` tính lại: điều kiện `j.ExpiryIsEstimated || j.ExpiresAt == null`, đặt `ExpiresAt = PostedDate + days` và `ExpiryIsEstimated = true`.
    - Kết quả: một lần lưu cài đặt (đổi 30 sang 90) sửa luôn các tin cũ. Tin cũ quá 90 ngày sẽ lập tức bị coi là hết hạn, đúng theo quy tắc.
    - Cập nhật câu mô tả `.WithDescription` và dòng "N tin đã được tính lại" nếu cần.
  - [ ]* 1.3 Kiểm tra
    - Thêm `RetentionChecks.cs` và cờ `--retention` trong `tests/FacebookFlow.Checks/Program.cs`. Kiểm tra trên DB thử: tin `ExpiresAt NULL` được gán hạn ước tính; tin có hạn nguồn nêu rõ giữ nguyên; tin ước tính đổi theo số ngày.
  - _Kết quả mong đợi: không còn tin nào `ExpiresAt NULL` trong kho._

- [ ] 2. Cài đặt admin mới `PurgeAfterExpiredDays`
  - [ ] 2.1 Thêm trường vào `CatalogSettings`
    - Hằng số `DefaultPurgeAfterExpiredDaysValue = 30`, `MinPurgeAfterExpiredDays = 7`, `MaxPurgeAfterExpiredDays = 730` và thuộc tính `PurgeAfterExpiredDays`. Tạo migration EF (chỉ tạo, không áp dụng). Cột mới `NOT NULL DEFAULT 30` để dòng hiện có hợp lệ.
  - [ ] 2.2 Mở rộng API cài đặt
    - Thêm `PurgeAfterExpiredDays` (không bắt buộc) vào `CatalogSettingsUpdate`, kiểm tra khoảng hợp lệ, trả về trong `GET` và `PUT`, ghi vào `AdminAudits` như các trường khác.
  - [ ] 2.3 Giao diện `/admin/settings`
    - Thêm trường vào `CatalogSettings` trong `admin-users.service.ts` và một ô nhập trong `catalog-settings`, kèm mô tả "Tin hết hạn quá số ngày này sẽ bị dọn. Tin đã có người dùng lưu được giữ lại" (theo D2).
  - [ ] 2.4 Cập nhật `docs/admin-job-settings.md` mục 2 và 5.

- [ ] 3. Hàm dọn dùng chung `JobRetentionService`
  - [ ] 3.1 Tạo `JobAggregator.BusinessLogic/Services/JobRetentionService.cs`, đăng ký trong `Program.cs`
    - `PreviewAsync(now, ct)` trả `RetentionPreview`: số tin sẽ xoá theo nguồn, tin cũ nhất, số tin được giữ vì có người lưu, mười tiêu đề mẫu.
    - `PurgeAsync(PurgeOptions, ct)` trả `PurgeResult { Deleted, Remaining, SkippedSavedByUsers, Batches }`. `PurgeOptions`: `BatchSize` (mặc định 500), `MaxBatches` hoặc ngân sách thời gian, `Actor`.
    - Điều kiện chọn: `ExpiresAt < now - PurgeAfterExpiredDays` **và** không có dòng nào trong `UserScrapedJobs`, `UserJobStatuses` hoặc `ApplicationEmails` trỏ tới (D2). Tuyệt đối không chọn tin `ExpiresAt IS NULL`.
    - Xoá theo lô bằng `ExecuteDeleteAsync` trên danh sách id (`JobLocations` tự cascade). Dừng khi hết hạn ngạch thời gian của Lambda, trả `Remaining` để gọi tiếp.
    - Khi xoá thật, ghi `AdminAudits` (`jobs.purge`, người thực hiện là admin hoặc `system:schedule`) kèm số lượng.
  - [ ]* 3.2 Kiểm tra (`--retention`)
    - Tin hết hạn quá hạn giữ thì bị xoá; chưa quá hạn giữ thì ở lại; tin có người lưu ở lại; tin không có hạn không bao giờ bị xoá; chạy hai lần không xoá thêm; lô lớn hơn `BatchSize` được xoá hết qua nhiều lượt.

- [ ] 4. API admin (Lambda API hiện có)
  - [ ] 4.1 Hai route trong nhóm `/api/admin` (đã yêu cầu quyền `Admin`)
    - `GET /api/admin/jobs/retention`: xem trước, không xoá gì.
    - `POST /api/admin/jobs/retention/purge`: body `{ reason }` bắt buộc (như các thao tác admin khác). Xoá trong tối đa khoảng 20 giây rồi trả `Deleted` và `Remaining` để giao diện gọi lại cho tới khi `Remaining = 0` (API Lambda chỉ có 30 giây).
  - [ ] 4.2 Khai báo trong `template.yaml`
    - Thêm hai event `Type: Api` vào `UserApiFunction` theo mẫu `AdminUsers` (`RestApiId: !Ref JobAggregatorApi`, `Path`, `Method`).
  - [ ]* 4.3 Kiểm tra quyền (`tests/Auth.Checks`)
    - Người dùng thường nhận 403 ở cả hai route. Admin nhận 200. `GET` không xoá gì. `POST` thiếu lý do bị từ chối.

- [ ] 5. Giao diện admin dọn tin
  - [ ] 5.1 Thẻ "Dọn tin cũ" trong `/admin/settings`
    - Nút "Xem trước" hiện số tin sẽ xoá, theo nguồn, số tin được giữ vì có người lưu và các tiêu đề mẫu. Nút "Dọn" hỏi xác nhận và ô lý do, rồi gọi `POST` lặp lại tới khi `Remaining = 0`, hiện tiến độ. Có trạng thái đang tải, lỗi và không có gì để dọn.
    - Style giao diện làm sau, dựa trên `docs/admin-job-settings.md` mục 6.

- [ ] 6. Lambda dọn theo lịch (EventBridge)
  - [ ] 6.1 Handler
    - Thêm `CleanupHandler(ILambdaContext)` vào `Functions.cs`, gọi `PurgeAsync` với actor `system:schedule`, lặp các lô tới khi hết tin hoặc gần hết thời gian, ghi log số tin đã xoá và `Remaining`.
  - [ ] 6.2 `template.yaml`
    - Thêm `CleanupFunction`: `CodeUri: ./JobAggregator.Presentation/`, `Handler: JobAggregator.Presentation::JobAggregator.Presentation.Functions::CleanupHandler`, `Timeout: 300`, cùng biến môi trường và quyền lấy bí mật DB như `DataFetcherFunction`.
    - Event `Type: Schedule` với `Schedule: cron(0 19 * * ? *)` (D4). Thêm tham số `CleanupScheduleEnabled` (mặc định `false`) để deploy trước, bật sau.
    - Đặt thử lại không quá 1 lần cho lần gọi bất đồng bộ (hàm này idempotent nên an toàn).
  - [ ] 6.3 Cảnh báo
    - CloudWatch Alarm cho `Errors` của `CleanupFunction`. Ghi vào `docs/architecture/sererless-scaling.md` mục giám sát.
  - [ ] 6.4 Triển khai theo thứ tự
    - Snapshot RDS, deploy với lịch tắt, dùng nút admin xem trước rồi dọn tay một lần ở môi trường thật, kiểm tra kết quả, rồi mới bật `CleanupScheduleEnabled=true`.

- [ ] 7. Tài liệu
  - Cập nhật `docs/SPEC.md` (quy tắc hạn mặc định 90 ngày, dọn tin, giữ tin có người lưu), `docs/status-and-roadmap.md`, `docs/admin-job-settings.md` (chuyển mục 5 sang hiện trạng).

- [ ] 8. Checkpoint
  - Chạy `--retention`, các check hiện có, `npm run lint`, `npm test`, `npm run build`, `sam validate --lint`. Hỏi người dùng nếu có câu hỏi.

- [ ]* 9. Tuỳ chọn, làm sau: phát hiện tin đã bị xoá ở nguồn
  - Chỉ làm được chắc chắn với Vieclam24h: một tác vụ qua SQS mở lại `SourceUrl` của tin còn hạn lâu chưa được thấy lại và đánh dấu nếu nguồn báo 404 hoặc đã gỡ. Cần cột mới (ví dụ `SourceCheckedAt`, `SourceStatus`) và một quy tắc ẩn tin. Facebook không làm được chắc chắn, vì lượt cào chỉ đọc N bài mới nhất nên bài vắng mặt chưa chắc đã bị xoá.

## Ghi chú

- Tác vụ có dấu `*` là kiểm tra hoặc tuỳ chọn, có thể bỏ qua cho MVP nhưng nên làm với tác vụ 1 và 3 vì chúng xoá dữ liệu.
- Tác vụ 1 độc lập, làm trước được và đã giải quyết 48 tin không hạn. Tác vụ 3 trở đi cần chốt D1 và D2.
