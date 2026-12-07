# Kế hoạch cũ (lưu trữ)

> Chỉ để tham khảo lịch sử. Nguồn sự thật hiện tại là [SPEC](../SPEC.md).
> **Ghi chú:** Đây là bản lưu trữ tóm tắt các kế hoạch ban đầu của dự án, bao gồm:
> - `job-aggregator-plan.md`: Kế hoạch tổng quan ban đầu (Event-Driven Architecture).
> - `SCRAPING-REDESIGN-PLAN.md`: Kế hoạch tái thiết kế luồng cào tách biệt (Tách biệt DB search và background crawl).
> - `COGNITO-PRO-CREDITS-IMPLEMENTATION-PLAN.md`: Kế hoạch phân tầng Free/Pro/Credits ban đầu.

---

## 1. Kế hoạch cào tách biệt (Decoupled Scraping)
* **Ý tưởng cốt lõi:** Người dùng tìm kiếm việc làm thì đọc trực tiếp từ Database để có kết quả ngay trong 100ms. Chỉ khi người dùng yêu cầu cào dữ liệu mới hoặc DB không có dữ liệu, hệ thống mới khởi chạy tiến trình cào ngầm.
* **Luồng triển khai:**
  1. API lưu bản ghi yêu cầu vào bảng `JobSearchRequests` với trạng thái `pending`.
  2. Bắn tin nhắn qua SQS `ScrapingQueue`.
  3. `DataFetcher` nhận việc, gọi scraper (Vieclam24h hoặc Facebook qua Apify).
  4. Lưu dữ liệu thô (raw JSON) lên S3 `RawDataBucket` và cập nhật khóa `RawDataKey`.
  5. Bắn tiếp sang `AIProcessingQueue` để bóc tách và chuẩn hóa, ghi vào bảng `JobPosts`.
  6. Frontend tự động Polling hoặc nhận WebSocket để cập nhật giao diện.

---

## 2. Kế hoạch Gói cước & Phân quyền (Pro vs Free)
* **Quy tắc Free/Pro:**
  * Free User: Xem và tìm kiếm công việc đã có.
  * Pro User: Được phép kích hoạt cào từ nguồn Facebook Groups và Vieclam24h với quota kiểm soát.
  * Admin: Có toàn quyền quản trị người dùng, cấp gói Pro, điều chỉnh hạn mức quota và khóa/mở tài khoản.
* **Các tính năng đã hoãn (Deferred):**
  * Hệ thống Ví tiền / Mua thêm Credit (credits payment).
  * Outbox pattern tự động đối soát và hoàn suất cào khi lỗi.
  * Hợp nhất tự động ID số và slug URL của nhóm Facebook.
