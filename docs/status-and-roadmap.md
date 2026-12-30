# Hiện trạng, kế hoạch và lộ trình

Cập nhật ngày 30/12/2026. Đây là tài liệu kế hoạch duy nhất của dự án: việc đã xong, việc còn mở trước khi phát hành, việc cần làm thêm, và lộ trình. Đặc tả nghiệp vụ: [SPEC](SPEC.md). Bản Word đầy đủ: [SRS toàn hệ thống v2.2](submission/JobAggregatorMVP-SRS-Toan-He-Thong-vi-v2.2.docx).

Ký hiệu: ✅ đã xong, ◐ xong một phần, ☐ chưa làm.

## 1. Chức năng đã có ở local

- **Tài khoản và bảo mật.** Angular có các màn hình đăng ký, đăng nhập, xác minh email, khôi phục mật khẩu, MFA và liên kết Google qua Cognito. Local hỗ trợ các tài khoản dev mô phỏng Admin, Pro và Free. Các luồng Cognito thật cần được nghiệm thu với cấu hình phát hành.
- **Tìm tin đã lưu.** Trang chủ có ba tab: Tất cả (Vieclam24h và mọi nhóm Facebook, mặc định), Vieclam24h và Nhóm Facebook (mặc định mọi nhóm, có thể thu hẹp về một nhóm). Nút "Lọc theo hồ sơ của tôi" nằm cạnh nút "Cào tin mới". Yêu cầu tìm chỉ đọc kho tin PostgreSQL và giữ nguyên hạn mức cào.
- **Cào chủ động.** Pro còn hạn có thể tạo lượt theo nguồn và theo chính sách gói. Facebook có chế độ quét bảng tin và tìm bài theo từ khóa qua Apify, sau đó dùng Bedrock để phân loại và trích xuất. Vieclam24h dùng scraper và workflow riêng để xử lý dữ liệu đã có cấu trúc. Hai nguồn dùng chung kho `JobPosts`.
- **Hạn mức và quản trị.** Mặc định Pro có 4 nhóm Facebook khác nhau mỗi ngày theo giờ Việt Nam và tối đa 20 tin mỗi lượt. Cào lại nhóm đã tính trong ngày dùng chung suất nhóm. Mỗi ngày Pro được yêu cầu tổng cộng 100 tin Facebook và 300 tin Vieclam24h (QUOTA-07); lượt lỗi trước khi đọc được bài nào được trả lại hạn mức và suất nhóm. Admin quản lý gói, thời hạn Pro, hạn mức và trạng thái tài khoản. Tab Tổng quan của `/admin` hiện số liệu toàn hệ thống từ `GET /api/admin/overview` (ADMIN-08).
- **Tiến độ và lịch sử cào.** Angular hỏi trạng thái theo mã lượt qua HTTP. Lịch sử hiển thị lượt theo tài khoản. Lượt lỗi hoặc hoàn tất một phần có thể xử lý lại tối đa 3 lần nếu còn dữ liệu gốc; xử lý lại cần cùng quyền như tạo lượt mới.
- **Tin tôi đã cào.** `UserScrapedJobs` nối tài khoản với tin hợp lệ từ lượt cào chủ động. Hai tài khoản có thể cùng trỏ tới một `JobPost`. Trang cá nhân hiển thị nguồn, mốc cào đầu và gần nhất, hỗ trợ lọc, phân trang và mở tin gốc. Tài khoản hết Pro vẫn xem được tin của mình.
- **Hồ sơ tìm việc.** `UserProfiles` có tối đa một bản ghi cho mỗi tài khoản. Trang `/profile` lưu nhiều nghề mong muốn, kỹ năng, tỉnh/thành (quận/huyện tùy chọn), ca làm và khoảng lương. Mọi tài khoản đang hoạt động đều lưu được (PROFILE-02); "Lọc theo hồ sơ" ở trang chủ dùng được cho mọi tài khoản. Khi tải `/api/me`, backend khởi tạo hồ sơ nếu còn thiếu.
- **Trạng thái ứng tuyển và ứng tuyển qua email** (APPLY-01 đến APPLY-07). Người dùng đánh dấu tin đã ứng tuyển hoặc đã từ chối, và lọc theo dấu ở trang chủ. Bài Facebook được trích email nhận hồ sơ, tiêu đề yêu cầu và ghi chú. Tab "Ứng tuyển qua email" của trang hồ sơ lưu họ tên, CV, mẫu thư và kết nối Gmail (`gmail.send`); cửa sổ soạn thư gửi CV qua Gmail của chính người dùng. Còn cần: OAuth client Google, secret, deploy và migration theo [hướng dẫn](operations/apply-by-email-setup.md), thử gửi thật với tài khoản test, xin Google xác minh ứng dụng trước khi mở rộng.

## 2. Các kế hoạch đã hoàn thành

| Kế hoạch | Trạng thái | Ghi chú |
| :--- | :--- | :--- |
| Tách tìm kiếm khỏi cào: tìm đọc thẳng DB, cào chạy nền qua `ScrapingQueue` → `AIProcessingQueue`, dữ liệu gốc lưu S3 | ✅ | [ADR 0001](adr/0001-two-sqs-queues.md). Theo dõi tiến độ bằng polling ([ADR 0002](adr/0002-polling-instead-of-websocket.md)), không dùng WebSocket |
| Phân gói Free / Pro / Admin, hạn mức theo `PlanPolicy`, admin cấp Pro và sửa hạn mức | ✅ | QUOTA-01 đến QUOTA-07 |
| Liên kết tài khoản email với Google, MFA, chống gộp tài khoản đã có dữ liệu riêng | ✅ | AUTH-03 đến AUTH-05 |
| Khóa / mở tài khoản của admin, chặn JWT còn hạn bằng `403 account_suspended` | ✅ | [Hợp đồng API](architecture/admin-account-status-api.md) |
| Lịch sử cào cá nhân và "Xử lý lại" từ dữ liệu gốc | ✅ | RUN-01 đến RUN-05 |
| Clean Architecture: Domain, Application, Infrastructure, Presentation trong `src/`; repository theo aggregate, Unit of Work, interface cho use case, test kiến trúc | ✅ | [ADR 0011](adr/0011-clean-architecture.md) |
| HybridCache cho nhãn nghề, OpenTelemetry (trace, log) qua OTLP | ✅ | [ADR 0009](adr/0009-observability-otlp.md), [ADR 0010](adr/0010-hybrid-cache-in-memory.md) |
| Trang tổng quan admin với số liệu thật | ✅ | ADMIN-08 |
| Hoàn suất cào khi lượt lỗi | ✅ | Làm khi kiểm tra hạn mức, không cần outbox (QUOTA-05) |
| Siết schema: hồ sơ tìm kiếm không trùng (unique theo chữ thường) và không xóa dây chuyền tin; bỏ cột `ScopeKey` không dùng; check trạng thái lượt cào; index riêng cho lượt đang chạy | ✅ | Migration `TightenScrapeRunsAndSearchProfiles` |
| Ghi chi phí mỗi lượt cào (Apify USD, token Bedrock) và hiện ở tab Tổng quan của admin | ✅ | ADMIN-08 |
| Ví tiền / mua thêm credit | ☐ | Hoãn, chưa có trong SPEC |
| Tự gộp ID số và slug URL của cùng một nhóm Facebook | ◐ | Nhóm được tìm theo URL chuẩn hoặc ID số; hai dòng tạo trước đó không tự gộp |

## 3. Trước khi phát hành MVP

Đã kiểm ở local: bộ kiểm tra CI (`tests/`), so sánh 52 response API trước và sau refactor, migration trên PostgreSQL Development. Các mục dưới đây cần môi trường AWS thật hoặc trình duyệt.

- [ ] Chạy một lượt Facebook mới từ giao diện. Xác nhận tin hợp lệ vào `JobPosts` và xuất hiện trong **Tin tôi đã cào** của chủ lượt. Cào lại và thử với tài khoản thứ hai để kiểm tra liên kết riêng, tin dùng chung.
- [ ] Kiểm tra trên trình duyệt việc mở, lưu, tải lại và đổi tài khoản ngay trên trang hồ sơ. Kiểm tra cả tài khoản Free và Pro hết hạn.
- [ ] Kiểm tra hết suất nhóm, hết hạn mức tin mỗi ngày của từng nguồn, cào lại nhóm đã dùng, đổi ngày theo giờ Việt Nam. Đối chiếu số liệu giao diện với PostgreSQL.
- [ ] Nghiệm thu trên User Pool thật các ca Google trùng email: email mới, tài khoản mật khẩu đã xác minh nhưng chưa đăng nhập ứng dụng, đăng nhập Google sau khi liên kết (AUTH-03).
- [ ] Kiểm tra cấu hình release của Angular, đăng nhập Cognito thật, route REST trong SAM và migration trên đúng database của môi trường đích. Sau khi triển khai, chạy lại các luồng chính qua API Gateway và worker. Xem [hướng dẫn local](operations/local-development.md) và [hướng dẫn phát hành](operations/release-guide.md).
- [ ] Chạy một lượt lỗi trên AWS rồi mở truy vấn đã lưu `<stack>/errors`. Lỗi của tầng nghiệp vụ phải có `level` = `ERROR` và trường `RunId`.
- [ ] Một lượt gặp lỗi S3 trên AWS phải kết thúc `failed` hoặc được SQS giao lại, không treo ở `scraping`.
- [ ] Khóa một tài khoản thử rồi mở giao diện đã deploy bằng tài khoản đó: trình duyệt phải đọc được `403 account_suspended` (header CORS đúng origin).
- [ ] Mở tab Tổng quan của `/admin` trên môi trường đã deploy và đối chiếu vài số với database.

## 4. Việc cần làm thêm (nghiệp vụ và bảo mật)

Vấn đề hạ tầng nằm ở [well-architected.md](architecture/well-architected.md).

| # | Vấn đề | Mức | Trạng thái |
| :--- | :--- | :--- | :--- |
| 1 | "Xử lý lại" không kiểm tra gói, lệnh tạm tắt, số lần | Cao | ✅ |
| 2 | Hạn mức đếm nhóm, không đếm lượt; chi phí không có trần | Cao | ◐ còn: giới hạn admin, trần chi phí toàn hệ thống |
| 3 | Đồng hồ "lượt kẹt" tính cả thời gian chờ trong queue | Cao khi đông người | ☐ |
| 4 | Callback Gmail chỉ dựa vào `state` | Trung bình | ☐ |
| 5 | URL tải CV không giới hạn dung lượng, tệp bỏ dở không bị dọn | Trung bình | ☐ |
| 6 | Kho tin dùng chung nhận tin từ mọi nhóm, không có duyệt hay báo cáo | Trung bình | ☐ |
| 7 | Chưa có xóa tài khoản và dữ liệu cá nhân | Trung bình | ☐ |
| 8 | Message lỗi được giao lại làm lượt đã `failed` chạy lại | Trung bình | ☐ |
| 9 | ImageSharp 2.1.13 có lỗ hổng mức cao | Trung bình | ☐ |
| 10 | Gửi trùng thư ứng tuyển cho cùng một tin | Thấp | ☐ |
| 11 | Route trong code và `template.yaml` lệch nhau | Thấp | ◐ đã sửa 2 route, chưa có cơ chế chặn |
| 12 | Suất nhóm bị trừ khi lượt không chạy được | Thấp | ✅ |
| 13 | Hoàn tất liên kết Google lần thứ hai trả 409 | Thấp | ☐ |

### Schema, cần chốt nghiệp vụ trước khi làm

| Việc | Trạng thái | Cần chốt |
| :--- | :--- | :--- |
| `ScrapeRuns` dùng `AppUserId` (có khóa ngoại) thay chuỗi `OwnerId` | ☐ | Đổi chủ lượt cào khi liên kết tài khoản |
| Xóa tài khoản theo yêu cầu (Nghị định 13/2023): các khóa ngoại `Restrict` đang chặn | ☐ | Xóa hẳn hay ẩn danh hóa |
| Gói và hạn mức thành dữ liệu (`PlanLimits`), lịch sử gói, bảng thanh toán | ☐ | Mô hình bán gói |
| Thời hạn lưu tin cào (có số điện thoại, email người đăng) | ☐ | Giữ bao lâu |
| Khóa chính Guid v7 thay v4 cho bảng lớn | ☐ | Không cần, làm khi bảng lớn |

## 5. Lộ trình sau khi MVP ổn định

1. ☐ **Theo dõi nhóm Facebook.** Pro còn hạn có thể theo dõi hoặc bỏ theo dõi nhóm. Dùng `UserFollowedGroups` để lưu một đăng ký cho mỗi tài khoản và nhóm. Bắt đầu bằng API và giao diện, sau đó kiểm tra phân quyền và danh sách theo dõi riêng.
2. ☐ **Cào nền buổi tối.** Đếm các tài khoản Pro còn hạn đang bật theo dõi. Ưu tiên nhóm có nhiều người theo dõi nhất; nếu bằng nhau, ưu tiên nhóm lâu chưa cào thành công. Gom cùng nhóm và cấu hình thành một lượt trong mỗi khung lịch. Dừng khi chạm trần số nhóm hoặc ngân sách của đêm. Lượt nền dùng lại worker hiện tại, lưu tin vào `JobPosts` và không trừ quota cá nhân. Chốt giờ chạy, trần bài và ngân sách trước khi bật.
3. ☐ **Tin mới từ nhóm theo dõi.** Hiển thị tin từ các nhóm người dùng đang theo dõi và mốc cập nhật gần nhất. Lượt nền không thêm liên kết vào **Tin tôi đã cào**.
4. ☐ **CV và AI gợi ý việc làm.** Xác nhận thông tin trích xuất từ CV. Dùng hồ sơ, nghề, khu vực, ca làm và khoảng lương để chọn, xếp hạng và giải thích tin phù hợp. Đánh giá chất lượng và chi phí trước khi mở rộng.
5. ☐ **Index cho tìm kiếm khi bảng lớn.** Bộ lọc từ khóa sinh `LOWER(cột) LIKE '%từ khóa%'`, nên PostgreSQL quét cả bảng `JobPosts`. Làm khi bảng khoảng 100.000 dòng hoặc tìm kiếm thường chậm hơn 1 giây: index GIN với `pg_trgm` trên đúng biểu thức `LOWER(cột)`, hoặc full-text search (`tsvector`) nếu cần xếp hạng. Tạo bằng `CREATE INDEX CONCURRENTLY` trong migration tắt transaction (`suppressTransaction: true`). Đo `EXPLAIN (ANALYZE)` trước và sau.
6. ☐ **Tìm kiếm theo nghĩa (vector, hybrid search) và trợ lý RAG.** Tạo vector cho từng tin (không gộp cả đợt cào thành một vector), lưu cạnh dữ liệu gốc bằng `pgvector` trên RDS, kết hợp với bộ lọc hiện có (hybrid search), rồi dùng kết quả truy xuất cho trợ lý tư vấn việc làm. Vector chỉ bổ sung, không thay dữ liệu tin. Giữ kiến trúc .NET, SQS, Lambda, RDS hiện tại.
