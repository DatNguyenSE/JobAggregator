# Hiện trạng và lộ trình

Cập nhật ngày 24/11/2026. Tài liệu ghi lại phạm vi đã triển khai tại local, bằng chứng kiểm tra hiện có và thứ tự phát triển tiếp theo. Đặc tả nghiệp vụ: [SPEC](SPEC.md). Bản Word đầy đủ: [SRS toàn hệ thống v2.2](submission/JobAggregatorMVP-SRS-Toan-He-Thong-vi-v2.2.docx).

## Chức năng đã có ở local

- **Tài khoản và bảo mật.** Angular có các màn hình đăng ký, đăng nhập, xác minh email, khôi phục mật khẩu, MFA và liên kết Google qua Cognito. Local hỗ trợ các tài khoản dev mô phỏng Admin, Pro và Free. Các luồng Cognito thật cần được nghiệm thu với cấu hình phát hành.
- **Tìm tin đã lưu.** Trang chủ có ba tab: Tất cả (Vieclam24h và mọi nhóm Facebook, mặc định), Vieclam24h và Nhóm Facebook (mặc định mọi nhóm, có thể thu hẹp về một nhóm). Nút "Lọc theo hồ sơ của tôi" nằm cạnh nút "Cào tin mới". Yêu cầu tìm chỉ đọc kho tin PostgreSQL và giữ nguyên hạn mức cào.
- **Cào chủ động.** Pro còn hạn có thể tạo lượt theo nguồn và theo chính sách gói. Facebook có chế độ quét bảng tin và tìm bài theo từ khóa qua Apify, sau đó dùng Bedrock để phân loại và trích xuất. Vieclam24h dùng scraper và workflow riêng để xử lý dữ liệu đã có cấu trúc. Hai nguồn dùng chung kho `JobPosts`.
- **Hạn mức và quản trị.** Mặc định Pro có 4 nhóm Facebook khác nhau mỗi ngày theo giờ Việt Nam và tối đa 20 bài nguồn mỗi lượt. Cào lại nhóm đã tính trong ngày dùng chung suất nhóm. Vieclam24h chịu trần bài mỗi lượt và giữ nguyên quota nhóm Facebook. Admin có thể quản lý gói, thời hạn Pro, hạn mức và trạng thái tài khoản.
- **Tiến độ và lịch sử cào.** Angular hỏi trạng thái theo mã lượt qua HTTP. Lịch sử hiển thị lượt theo tài khoản. Lượt lỗi hoặc hoàn tất một phần có thể xử lý lại nếu còn dữ liệu gốc và thỏa điều kiện của API.
- **Tin tôi đã cào.** `UserScrapedJobs` nối tài khoản với tin hợp lệ từ lượt cào chủ động. Hai tài khoản có thể cùng trỏ tới một `JobPost`. Trang cá nhân hiển thị nguồn, mốc cào đầu và gần nhất, hỗ trợ lọc, phân trang và mở tin gốc. Tài khoản hết Pro vẫn có thể xem tin của mình.
- **Hồ sơ tìm việc.** `UserProfiles` có tối đa một bản ghi cho mỗi tài khoản. Trang `/profile` (tách riêng khỏi mục Tài khoản) lưu nhiều nghề mong muốn, kỹ năng, tỉnh/thành (quận/huyện tùy chọn), ca làm và khoảng lương. `GET /api/account/profile` đọc hồ sơ của chính tài khoản và `PUT` lưu hồ sơ cho mọi tài khoản đang hoạt động; "Lọc theo hồ sơ" ở trang chủ dùng được cho mọi tài khoản; cào nền theo hồ sơ (Pro) mới ở dạng kế hoạch. Khi tải `/api/me`, backend khởi tạo hồ sơ nếu còn thiếu. Local đã có hồ sơ mẫu cho ba tài khoản dev đủ quyền.
- **Trạng thái ứng tuyển và ứng tuyển qua email** (nhánh `feat/apply-by-email`, APPLY-01 đến APPLY-07). Người dùng đánh dấu tin đã ứng tuyển hoặc đã từ chối, và lọc theo dấu ở trang chủ. Bài Facebook được trích email nhận hồ sơ, tiêu đề yêu cầu và ghi chú. Tab "Ứng tuyển qua email" của trang hồ sơ lưu họ tên, CV, mẫu thư và kết nối Gmail (`gmail.send`); cửa sổ soạn thư kiểu Gmail gửi CV qua Gmail của chính người dùng. Kiểm tra: `--job-status`, `--apply-contact`, `--apply-email` trong `tests/FacebookFlow.Checks`, unit test Angular. Còn cần: OAuth client Google, secret, deploy và migration theo [hướng dẫn](operations/apply-by-email-setup.md), thử gửi thật với tài khoản test, xin Google xác minh ứng dụng trước khi mở rộng.

## Kết quả kiểm tra và phần cần chốt

### Google dùng email đã đăng ký

Khi người dùng đăng nhập Google lần đầu, `GET /api/me` kiểm tra email trong Cognito. Nếu email đã thuộc một tài khoản mật khẩu đã xác minh, API trả `409 google_link_required` trước khi tạo thêm `AppUser` hoặc `UserProfile`. Màn hình đăng nhập hướng dẫn đăng xuất phiên Google, đăng nhập bằng mật khẩu rồi vào **Tài khoản & bảo mật → Liên kết Google**.

Luồng liên kết hiện có yêu cầu xác thực cả hai phương thức. Sau khi liên kết thành công, `AccountIdentities` ánh xạ danh tính Google về tài khoản gốc để dùng chung gói, hồ sơ và lịch sử. Email chỉ dùng để phát hiện trùng. Tài khoản Google đã có bản ghi riêng từ trước tiếp tục theo quy tắc liên kết hiện tại và dữ liệu cũ không được tự gộp.

Google có thể đã tạo danh tính trong Cognito trước khi ứng dụng trả thông báo. Nếu Cognito chưa trả được dữ liệu để kiểm tra, API yêu cầu thử lại trước khi tạo tài khoản nội bộ. Cần nghiệm thu trên User Pool thật các ca trùng email, email mới, tài khoản mật khẩu đã xác minh nhưng chưa đăng nhập ứng dụng và đăng nhập Google sau khi liên kết. [Tài liệu Cognito ListUsers](https://docs.aws.amazon.com/cognito-user-identity-pools/latest/APIReference/API_ListUsers.html)

- Backend và Angular đã build thành công trong các lượt kiểm tra local. Hai migration `AddUserScrapedJobs` và `AddUserProfiles` đã được áp dụng trên PostgreSQL Development.
- Đã xác nhận một lượt Vieclam24h có 10 tin hợp lệ. Sau khi sửa chênh lệch cách viết tên nguồn, hệ thống bổ sung đủ 10 liên kết và API chỉ trả chúng cho tài khoản đã cào. Việc bổ sung dữ liệu áp dụng riêng cho lượt đó.
- API hồ sơ đã qua các ca tạo, lưu lại, đọc lại, chặn dữ liệu không hợp lệ và chặn Free ghi hồ sơ. Bốn tài khoản dev đã được đối chiếu để xác nhận hồ sơ thuộc đúng chủ và gọi lại `/api/me` giữ dữ liệu đã lưu.

**Trước khi phát hành MVP**

- [ ] Chạy một lượt Facebook mới từ giao diện. Xác nhận tin hợp lệ vào `JobPosts` và xuất hiện trong **Tin tôi đã cào** của chủ lượt. Cào lại và thử với tài khoản thứ hai để kiểm tra liên kết riêng, tin dùng chung.
- [ ] Kiểm tra trên trình duyệt việc mở, lưu, tải lại và đổi tài khoản ngay trên trang hồ sơ. Kiểm tra cả tài khoản Free và Pro hết hạn.
- [ ] Kiểm tra hết quota, cào lại nhóm đã dùng, đổi ngày theo giờ Việt Nam và lượt Vieclam24h. Đối chiếu số liệu giao diện với PostgreSQL.
- [ ] Kiểm tra cấu hình release của Angular, đăng nhập Cognito thật, route REST trong SAM và migration trên đúng database của môi trường đích. Sau khi triển khai, chạy lại các luồng chính qua API Gateway và worker. Xem [hướng dẫn local](operations/local-development.md) và [hướng dẫn phát hành](operations/release-guide.md).

## Lộ trình sau khi MVP ổn định

1. **Theo dõi nhóm Facebook.** Pro còn hạn có thể theo dõi hoặc bỏ theo dõi nhóm. Dùng `UserFollowedGroups` để lưu một đăng ký cho mỗi tài khoản và nhóm. Bắt đầu bằng API và giao diện, sau đó kiểm tra phân quyền và danh sách theo dõi riêng.
2. **Cào nền buổi tối.** Đếm các tài khoản Pro còn hạn đang bật theo dõi. Ưu tiên nhóm có nhiều người theo dõi nhất. Nếu bằng nhau, ưu tiên nhóm lâu chưa cào thành công. Gom cùng nhóm và cấu hình thành một lượt trong mỗi khung lịch. Dừng khi chạm trần số nhóm hoặc ngân sách của đêm. Lượt nền dùng lại worker hiện tại, lưu tin hợp lệ vào `JobPosts` và không trừ quota cá nhân. Chốt giờ chạy theo giờ Việt Nam, trần bài và ngân sách trước khi bật.
3. **Tin mới từ nhóm theo dõi.** Hiển thị tin từ các nhóm người dùng đang theo dõi và mốc cập nhật gần nhất. Lượt nền không thêm liên kết vào **Tin tôi đã cào**, vốn phản ánh các lượt cào chủ động.
4. **CV và AI gợi ý việc làm.** Bổ sung tải CV và xác nhận thông tin trích xuất. Dùng hồ sơ, nghề, khu vực, ca làm và khoảng lương để chọn, xếp hạng và giải thích tin phù hợp. Đánh giá chất lượng và chi phí trước khi mở rộng.
5. **Index cho tìm kiếm tin khi bảng lớn.** Các bộ lọc từ khóa (`FacebookJobKeyword`, `SkillPhrases`) viết dạng `ToLower().Contains(...)`, tức `LOWER(cột) LIKE '%từ khóa%'` trong SQL. Kiểu này không dùng được index thường nên PostgreSQL quét tuần tự cả bảng `JobPosts`, và hiện chưa có index trigram, GIN hay `tsvector` nào. Chưa cần làm khi dữ liệu còn nhỏ. Làm khi bảng bắt đầu lớn (đề xuất: khoảng 100.000 dòng, hoặc khi tìm kiếm thường chậm hơn 1 giây). Hướng xử lý: thêm index GIN với `pg_trgm` cho các cột tìm (`Title`, `EmployerName`, `Requirements`, `JobInfo`, và `Roles` nếu cần), viết trên đúng biểu thức `LOWER(cột)` mà EF sinh ra; hoặc chuyển sang full-text search (`tsvector`) nếu cần xếp hạng kết quả. Việc này là một migration: cần `CREATE EXTENSION pg_trgm` (RDS PostgreSQL có hỗ trợ), và nên tạo index bằng `CREATE INDEX CONCURRENTLY` để không khóa bảng khi đang chạy, nghĩa là migration đó phải tắt transaction (`suppressTransaction: true`). Trước khi làm, đo bằng `EXPLAIN (ANALYZE)` trên bản sao dữ liệu lớn để xác nhận quét tuần tự đúng là nút thắt, và đo lại sau khi thêm index. Hai truy vấn của bước xử lý AI (tra theo `ExternalId` và mã băm) đã có index và không thuộc việc này.
