# Tiến độ JobAggregatorMVP — 30/09/2026

Đây là file theo dõi tiến độ hiện hành. Đối chiếu bằng đọc code và xác nhận của người dùng; không chạy build/test, migration, deploy hoặc kiểm tra AWS/DB trực tiếp trong đợt rà soát này. “Có code” không đồng nghĩa bản đó đã được deploy/nghiệm thu.

## Đã làm

- **Bước 0–1, 4:** kế hoạch, Cognito email/mật khẩu + Google, đăng ký/xác minh/reset mật khẩu, tự khôi phục/refresh phiên. Người dùng xác nhận bước 1, bước 4 và 2FA/QR đã test OK. Token vẫn dùng sessionStorage qua Amplify.
- **Bước 2:** có AppUser, subscription Free/Pro, PlanPolicy, audit, quota nhóm/ngày và migration. Schema nền tảng đã có ghi nhận áp dụng trước đây; migration mới nhất trong repo là `20260920093000_AddAccountIdentityLinks`, trạng thái DB thực tế không được truy vấn lại.
- **Bước 3:** có xác thực JWT, /api/me, phân quyền Admin, ownership status/history/retry và chặn AppUser bị khóa. Còn các điểm cần sửa ở dưới; chưa coi toàn bộ bảo mật đã nghiệm thu.
- **Bước 5:** code cho Pro cào Facebook và Vieclam24h; hạn mức mặc định 4 nhóm Facebook/ngày, 20 bài/lượt, chỉnh từ policy. Vieclam24h không chiếm suất nhóm Facebook; Free chỉ xem/tìm dữ liệu.
- **Luồng cào:** tách đọc DB/cào, phân trang, lưu raw S3, xử lý theo queue, chống trùng và retry dữ liệu đã lưu. Có tiến trình và trang lịch sử cá nhân.
- **Bước 7:** hạ tầng Lambda/SQS/DLQ và WebSocket hiện có được giữ. Đã có ghi nhận vận hành trước đây, không kiểm tra lại trong đợt này.
- **Bước 8:** có UI/API cấp-thu hồi Pro, sửa policy và audit. Agent khác đã thêm PUT status, hộp thoại khóa/mở, lý do và xử lý account_suspended trên frontend. Phần đồng bộ lỗi chưa hoàn tất.
- **Liên kết:** đã có Google chưa có dữ liệu riêng → tài khoản email chính. Không tự gộp theo email. Google đã có Pro/lịch sử vẫn bị từ chối; chưa hỗ trợ trường hợp người dùng yêu cầu thêm.

## Chuẩn bị làm — thứ tự ưu tiên

### 1. Sửa phần khóa/mở đang có trước khi nghiệm thu

Nguồn: `JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs`, `Entities/AppUser.cs`, frontend `features/admin/components/membership`.

- [ ] Giữ bản gọn: không thêm bảng idempotency/StatusVersion mới; không bỏ version của subscription/policy.
- [ ] Bổ sung trạng thái đồng bộ, trạng thái đích và thời gian cập nhật như đã thống nhất; hiện AppUser chưa có ba thông tin này.
- [ ] Không trả `Synced` cố định hoặc `statusVersion=1` giả. Hiện GET và PUT đang trả các giá trị này dù không lưu kết quả đồng bộ.
- [ ] Khóa phải có hiệu lực trong DB trước khi gọi Cognito; mở chỉ có hiệu lực khi đồng bộ đủ các danh tính. Hiện transaction commit sau vòng gọi AWS: nếu một lệnh AWS thành công rồi lệnh sau lỗi, DB rollback nhưng Cognito không rollback theo.
- [ ] Có đường thử đồng bộ lại sau lỗi/timeout, lưu audit kết quả thất bại; hiện không có trạng thái bền vững hoặc endpoint retry.
- [ ] Sửa statusActions: hiện chỉ dựa vào Active/Suspended, chưa phản ánh self_account/protected_admin. Mutation có kiểm tra nhưng danh sách vẫn có thể cho hiện nút sai.
- [ ] Xử lý đúng Cognito username của Google, không mặc định mọi CognitoSub đều dùng được làm Username; duyệt đủ phân trang nhóm khi kiểm tra Admin. Chặn mutation vào ID hồ sơ phụ đã liên kết.
- [ ] Không trả raw `ex.Message` AWS cho client. Bỏ phản chiếu Origin tùy ý trong nhánh lỗi Program.cs, dùng chính sách CORS đã cấu hình.
- [ ] Đồng bộ hợp đồng và hướng dẫn deploy với bản gọn thực tế. `ADMIN-ACCOUNT-STATUS-API-CONTRACT.md` còn mô tả bản đầy đủ đã bỏ; tài liệu deploy hiện ghi hoàn thành nhưng chưa bao quát lỗi đồng bộ.

### 2. Hoàn thiện liên kết tài khoản theo nhu cầu mới

Nguồn: `JobAggregator.Presentation/Auth/AccountSecurityEndpoints.cs`.

- [ ] Hỗ trợ Google đã có Pro/lịch sử liên kết với email/mật khẩu mới sau khi chứng minh sở hữu hai tài khoản, giữ dữ liệu/gói của Google.
- [ ] Nếu cả hai đã có dữ liệu/gói: xác định quy tắc xử lý rõ, không tự cộng Pro hoặc làm mất dữ liệu.
- [ ] Sửa replay xác nhận: hiện kiểm tra “đã liên kết”/audit chạy trước CompletedBySub nên gửi lại sau thành công có thể bị từ chối.
- [ ] Kiểm tra subscription/dữ liệu nguồn sau khi lấy khóa phù hợp; hiện lấy khóa source sau các truy vấn kiểm tra xung đột.
- [ ] Sửa mô tả trên trang xác nhận đúng chiều liên kết được hỗ trợ; test hủy, hết hạn, gửi lại và xung đột dữ liệu.

### 3. Người dùng triển khai/nghiệm thu phần thay đổi

- [ ] Sau khi sửa xong, đối chiếu migration đã áp dụng và bản backend/frontend đang chạy; chỉ chạy migration còn thiếu.
- [ ] Test API thiếu/sai token, User gọi Admin, Free gọi cào, tài khoản B đọc/retry tác vụ A.
- [ ] Test khóa/mở và Cognito lỗi một phần; token còn hạn bị chặn; danh tính Google liên kết; Admin không tự khóa/khóa Admin khác; gói và lịch sử giữ nguyên.
- [ ] Chốt kết quả triển khai lịch sử cào, Pro hai nguồn và phần liên kết mới; không lặp lại luồng đăng nhập/2FA đã được xác nhận OK.
- [ ] Bước 9 chỉ hoàn tất khi bản code mới được người dùng deploy và nghiệm thu. Sau mỗi lần nghiệm thu cập nhật file này.

### 4. Khi đưa lên domain công khai

- [ ] HTTPS callback/logout, CORS đúng origin, hosting security headers và cấu hình gửi email phù hợp.
- [ ] Bảo vệ xác thực/quyền sở hữu WebSocket trước khi mở công khai. ConnectHandler hiện lưu connection mà chưa kiểm tra danh tính trong handler; cần đối chiếu cả cấu hình authorizer khi triển khai. Giữ WebSocket, không tự tắt.

## Tạm hoãn / chưa thuộc bản nhanh

Credit/thanh toán; quota bổ sung/hoàn suất; outbox và phục hồi worker nâng cao; hợp nhất slug/ID nhóm; vector search/RAG. Chưa có UI hủy liên kết hoặc khôi phục MFA mất thiết bị. Không đánh dấu các mục hoãn là hoàn tất.

## Tài liệu

- Xóa 4 tài liệu bước cũ đã được thay thế: COGNITO-STEP-1.md, COGNITO-BACKEND-STEP.md, COGNITO-FRONTEND-STEP.md, PRO-FOUNDATION-STEP.md.
- Giữ tài liệu setup/deploy/API, kiến trúc frontend, mô tả luồng cào và ý tưởng chưa triển khai. Các kế hoạch dài cũ chỉ dùng tham khảo lịch sử, không dùng checkbox cũ để kết luận tiến độ.
- Không đổi/xóa Cognito User Pool đã có người dùng; giữ cấu hình GoogleOAuthSecretName hiện hành khi deploy. Đợt dọn tài liệu này không sửa code nghiệp vụ.


## Điều chỉnh màn chờ đăng nhập — 30/09/2026

- Callback dùng khung chờ gọn, biểu tượng đang xử lý, nội dung chuyển trang tự động; lỗi có tiêu đề riêng và giữ nút thử lại.
- Guard tái dùng profile vừa xác nhận trong 10 giây (cùng phiên), tránh gọi /me ngay lần thứ hai khi login chuyển jobs/admin. restore() chủ động vẫn gọi API; backend vẫn kiểm tra mọi request.
- Chỉ sửa frontend, không cần migration/SAM. Chưa chạy build/test hoặc đo thời gian thực; chưa kết luận độ trễ Cognito/Lambda/DB.
- Người dùng thử Google login: màn chờ rõ ràng → jobs/admin; lỗi mạng có thử lại; logout không tái dùng profile cũ. Có thể xem Network để đo /oauth2/token và /me, không chia sẻ token/code.


## Điều chỉnh form cấp Pro
- Đưa form đổi gói lên trước danh sách, tự cuộn/focus khi bấm Đổi gói, hiện tài khoản đang sửa và giữ ngày hết hạn đã lưu. Kiểm tra ngày tương lai trước gửi, chặn gửi thiếu trường, thông báo gói vừa lưu.
- Chỉ sửa frontend; chưa chạy build/test/deploy hoặc xác minh subscription thực tế trên AWS. Người dùng thử chọn Pro + ngày tương lai + lý do, lưu rồi tải lại danh sách để xác nhận API lưu bền vững.


## Email trên danh sách quản trị
- API Admin lấy email từ Cognito theo sub cho tối đa 20 tài khoản/trang; UI ưu tiên email trong thẻ và form thao tác, giữ sub phân biệt hai tài khoản cùng email. Không lưu email thêm vào DB, không dùng email để gộp/cấp quyền.
- Bổ sung IAM ListUsers đúng User Pool trong template; cần sam build/deploy rồi tải lại Angular, không có migration. Tra email giới hạn đồng thời 4, tối đa 5 giây; lỗi/thiếu email vẫn giữ danh sách và mã tài khoản.
- Chưa build/test/deploy. Người dùng kiểm tra email, tải lại, đổi gói/khóa đúng tài khoản; nếu chưa có email kiểm tra bản deploy/IAM.

- Tên trên thẻ quản trị: ưu tiên displayName nếu đã có, nếu thiếu lấy phần trước @ của email; bên dưới giữ email đầy đủ và mã tài khoản. Đây là tên hiển thị dự phòng ở UI, không ghi thêm vào DB, không bắt nhập tên khi đăng ký. Chưa chạy build/test.
