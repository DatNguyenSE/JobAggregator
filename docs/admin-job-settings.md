# Thiết lập tin tuyển dụng mà admin chỉnh được

Ngày ghi: 2026-12-10. Dùng làm tài liệu tham chiếu khi thiết kế lại giao diện admin. Mục 1 đến 4 là hiện trạng đã kiểm tra trong code và DB local. Mục 5 là phần dự kiến, chưa làm (xem `.kiro/specs/job-retention/tasks.md`).

## 1. Tóm tắt

| Nhóm | Admin sửa được? | Trang | Ghi chú |
|---|---|---|---|
| Thời hạn tin (hết hạn, tuổi tối đa bài Facebook) | Có | `/admin/settings` | Có audit, có lý do, khóa lạc quan theo `Version` |
| Hạn mức gói Pro (nhóm Facebook mỗi ngày, tin phù hợp mỗi lượt) | Có | `/admin/users` | Liên quan gián tiếp: giới hạn số tin mỗi lượt cào |
| Gói và hạn Pro của từng người dùng | Có | `/admin/users` | Liên quan gián tiếp: ai được cào tin mới |
| Từng tin tuyển dụng (tiêu đề, lương, địa điểm...) | **Không** | không có | Mọi trường do scraper hoặc AI ghi |
| Chạy cào ở chế độ admin | Có | `/admin/sources` | Dùng lại `scrape-workspace` với `adminWorkspace = true` |
| Dọn tin cũ | Chưa có | dự kiến | Mục 5 |

## 2. Thời hạn tin tuyển dụng (`/admin/settings`)

Component `features/admin/components/catalog-settings`. API `GET` và `PUT /api/admin/settings/catalog`, nhóm `/api/admin/settings` yêu cầu quyền `Admin`. Dữ liệu nằm ở bảng `CatalogSettings`, luôn một dòng (`Id = 1`).

| Trường | Nhãn trên giao diện | Kiểu, khoảng | Mặc định trong code | Giá trị DB local | Tác dụng |
|---|---|---|---|---|---|
| `DefaultExpiryDays` | Số ngày mặc định | số nguyên 1 đến 365 | 30 | 30 | Tin **không nêu hạn nộp** được coi là hết hạn sau số ngày này kể từ ngày đăng. Hạn được lưu ở `JobPosts.ExpiresAt` kèm `ExpiryIsEstimated = true` |
| `MaxPostAgeDays` | Tuổi tối đa của bài Facebook (ngày) | số nguyên 1 đến 365 | 90 | 90 | Bài Facebook đăng cũ hơn số ngày này bị bỏ qua **trước khi** gọi AI và không được lưu. Áp dụng mọi chế độ cào, không tác động ngược lên tin đã lưu |
| `Reason` | Lý do thay đổi | chuỗi, bắt buộc, tối đa 500 ký tự | | | Ghi vào `AdminAudits` (`catalog.settings.update`) cùng JSON trước và sau |
| `Version` | (ẩn) | số nguyên | 1 | 1 | Khóa lạc quan. Lệch phiên bản thì trả 409 "Cài đặt đã thay đổi. Hãy tải lại." |

Hành vi khi lưu:
- Mọi tin có `ExpiryIsEstimated = true` được tính lại ngay: `ExpiresAt = PostedDate + DefaultExpiryDays`. Giao diện báo "N tin có hạn ước tính đã được tính lại".
- Tin có hạn do nguồn nêu rõ (Vieclam24h, hoặc bài Facebook ghi hạn) giữ nguyên.
- Nút lưu bị khóa khi không đổi gì hoặc form chưa hợp lệ. Dòng "Hiện tại" hiện hai giá trị và giờ cập nhật.

**Khoảng trống đã biết (kiểm tra 2026-12-10):** 48 trong 116 tin local có `ExpiresAt = NULL` và `ExpiryIsEstimated = false` (Facebook 30, Vieclam24h 18, lưu trước 27/11). Việc tính lại chỉ chạm tin `ExpiryIsEstimated = true`, nên các tin này không bao giờ hết hạn. Cần backfill, xem tác vụ 1 trong plan.

## 3. Hạn mức Pro và gói người dùng (`/admin/users`)

Component `features/admin/components/membership`. Nhóm `/api/admin`.

| Thiết lập | API | Trường | Ghi chú |
|---|---|---|---|
| Hạn mức Pro mỗi ngày | `GET /policies`, `PUT /policies/pro` | `FacebookGroupLimit` (nhóm Facebook mỗi ngày), `PostsPerRun` (tin phù hợp tối đa mỗi lượt, trần 20 với Pro), `FacebookJobsPerDay` và `Vieclam24hJobsPerDay` (tổng tin yêu cầu mỗi ngày của mọi lượt theo nguồn, mặc định 100 và 300, QUOTA-07; bỏ trống thì giữ giá trị cũ), `ScrapingEnabled` (ô "Cho phép tài khoản Pro cào tin mới"), `Version`, `Reason` | Tắt `ScrapingEnabled` để tạm dừng mọi lượt cào mới của tài khoản Pro; Admin không bị ảnh hưởng |
| Gói của một người dùng | `PUT /users/{id}/subscription` | `Plan` (Free hoặc Pro), `ExpiresAt` (bắt buộc với Pro), `Version`, `Reason` | Gói chỉ là quyền thương mại, không cấp quyền Admin Cognito |
| Khóa hoặc mở tài khoản | `PUT /users/{id}/status`, `POST /users/{id}/status/retry-sync` | `Status`, `Reason` | Đồng bộ với Cognito |

## 4. Thuộc tính của một tin tuyển dụng (`JobPosts`)

Admin **không** sửa được từng tin. Bảng này để biết giao diện có thể hiển thị hoặc chỉnh những gì nếu sau này thêm chức năng sửa tin.

| Nhóm | Trường | Nguồn ghi |
|---|---|---|
| Nguồn | `Platform`, `ExternalId`, `SourceUrl`, `FacebookGroupId`, `ContentHash`, `SearchKeywordId` | Scraper |
| Nội dung | `Title`, `JobInfo`, `Roles[]`, `Requirements` | Scraper (Vieclam24h) hoặc AI (Facebook) |
| Yêu cầu | `Experience` (chữ), `ExperienceLevel`, `SeniorityLevel`, `Gender`, `AgeRequirement`, `Vacancies` | Scraper hoặc AI. Hai mức là bộ lọc độc lập |
| Nhà tuyển dụng | `EmployerName`, `EmployerLogoUrl`, `ContactPhone`, `Industry` | Scraper hoặc AI |
| Địa điểm | `Location`, `Locations[]` (`Province`, `District`, `ExactAddress`) | Scraper hoặc AI |
| Điều kiện làm việc | `WorkingFormat`, `WorkingHours`, `WorkingDays`, `SalaryInfo`, `HolidayBonuses`, `OtherBenefits` | Scraper hoặc AI |
| Phân loại | `Occupations[]` (tối đa 3 nhãn từ `OccupationCatalog`) | Scraper hoặc AI |
| Thời gian | `PostedDate`, `ExpiresAt`, `ExpiryIsEstimated`, `CreatedAt`, `LastScrapedAt` | Hệ thống |

## 5. Dự kiến thêm (chưa làm)

| Thiết lập | Gợi ý | Ghi chú |
|---|---|---|
| Mặc định tin không hạn | `DefaultExpiryDays` mặc định 90 (3 tháng) | Đã có sẵn trường và giao diện, chỉ đổi mặc định và đặt lại giá trị DB |
| Giữ tin sau khi hết hạn | `PurgeAfterExpiredDays`, đề xuất 30, khoảng 7 đến 730 | Trường mới trong `CatalogSettings` |
| Dọn tin cũ | Nút "Xem trước" rồi "Dọn" ở trang admin | Dùng chung một hàm với lịch chạy EventBridge |

## 6. Gợi ý khi thiết kế lại giao diện

- Gom thành ba nhóm: **Thời hạn tin** (`DefaultExpiryDays`), **Nguồn dữ liệu** (`MaxPostAgeDays`), **Dọn dẹp** (mục 5).
- Mỗi trường cần: nhãn, đơn vị (ngày), khoảng hợp lệ, giá trị hiện tại, mô tả tác dụng, và nếu có thể một dòng xem trước hậu quả (ví dụ "sẽ tính lại 32 tin").
- Mọi thay đổi cần ô lý do (đã có audit). Xử lý lỗi 409 bằng nút "Tải lại".
- Có thể thêm các mốc chọn nhanh cho số ngày: 30, 60, 90, 180.
