# Lịch sử triển khai và kiểm thử thủ công (lưu trữ)

> Chỉ để tham khảo lịch sử. Nguồn sự thật hiện tại là [SPEC](../SPEC.md).
> **Ghi chú:** Đây là tài liệu lưu trữ (archive) gộp lại từ 4 file deploy-step cũ:
> - `ACCOUNT-SECURITY-DEPLOY-STEP.md` (Liên kết tài khoản & MFA - 20/09/2026)
> - `ADMIN-ACCOUNT-STATUS-DEPLOY-STEP.md` (Khóa/Mở tài khoản Admin - 30/09/2026)
> - `HISTORY-DEPLOY-STEP.md` (Lịch sử cào cá nhân & Retry)
> - `PRO-DEPLOY-STEP.md` (Cào Facebook & Vieclam24h cho gói Pro - 19/09/2026)
> 
> Toàn bộ mã nguồn của các tính năng này đã được tích hợp vào Backend và Frontend.

---

## 1. Danh sách kiểm thử: Liên kết tài khoản & 2FA/MFA
1. **Email TOTP:** Vào *Tài khoản & bảo mật* ➔ thiết lập ứng dụng ➔ quét mã QR vào Authenticator ➔ nhập mã OTP 6 số. Đăng xuất và đăng nhập lại yêu cầu TOTP; nhập mã sai báo lỗi, mã đúng vào trang.
2. **Reload trang khi thiết lập:** Khóa bí mật không được lưu trong browser. Bắt đầu lại bình thường.
3. **Liên kết Email với Google:** Đăng nhập email ➔ vào `/account` ➔ bấm liên kết Google ➔ xác thực Google chưa có dữ liệu riêng ➔ xác nhận thành công. Cả 2 cách đăng nhập đều thấy chung dữ liệu/gói cước.
4. **Chống gộp xung đột:** Nếu tài khoản Google đã có lịch sử cào riêng hoặc đã có gói Pro riêng ➔ Hệ thống từ chối gộp tự động để tránh mất dữ liệu.
5. **Hết hạn ticket:** Ticket liên kết chỉ có hiệu lực 5 phút. Quá 5 phút tự động vô hiệu hóa.

---

## 2. Danh sách kiểm thử: Khóa/Mở tài khoản Admin
1. **Khóa tài khoản bình thường:** Admin chọn User đang `Active` ➔ Bấm Khóa ➔ Nhập lý do ➔ Thành công. Tài khoản đổi sang `Suspended`, đồng bộ gọi `AdminDisableUser` của Cognito.
2. **Chặn JWT còn hạn:** Tài khoản bị khóa dù còn JWT 15 phút, khi gọi bất kỳ API nào đều bị chặn ngay lập tức với mã lỗi 403 `account_suspended`.
3. **Mở khóa tài khoản:** Admin chọn User đang `Suspended` ➔ Bấm Mở ➔ Thành công. Tài khoản đổi sang `Active`, gọi `AdminEnableUser` của Cognito.
4. **Bảo vệ tài khoản:**
   * Admin không được tự khóa chính mình (chặn với lỗi `self_account`).
   * Admin không được phép khóa tài khoản Admin khác (chặn với lỗi `protected_admin`).

---

## 3. Danh sách kiểm thử: Lịch sử cào cá nhân & Retry
1. **Hiển thị lịch sử:** Vào trang `/history` ➔ Hiển thị danh sách các lần cào mới nhất trước, kèm trạng thái (complete, partial, failed), số lượng bài lấy được, số bài lưu mới, số bài cập nhật.
2. **Quyền riêng tư (Ownership):** User A chỉ thấy lịch sử cào của User A. Gọi API xem hoặc retry ID của User B bị từ chối 403/404.
3. **Cơ chế Xử lý lại (Retry):**
   * Các lượt `complete` (thành công) ➔ Không hiện nút Retry.
   * Các lượt `failed` hoặc `partial` có lưu dữ liệu gốc (`RawDataKey` trên S3/disk) ➔ Hiện nút **Xử lý lại**.
   * Bấm Retry: Sử dụng lại dữ liệu gốc đã lưu để bóc tách lại, hoàn toàn không tốn chi phí gọi cào mới.

---

## 4. Danh sách kiểm thử: Gói Pro & Hạn mức Quota
1. **Phân quyền gói cước:**
   * Tài khoản Free: Chỉ được phép tìm kiếm dữ liệu đã có trong DB, nút Cào bị vô hiệu hóa.
   * Tài khoản Pro: Được phép cào dữ liệu từ Vieclam24h và Facebook Groups.
2. **Hạn mức cào Facebook:**
   * Mặc định tối đa 4 nhóm khác nhau/ngày, mỗi lượt lấy tối đa 20 bài.
   * Cào lại cùng 1 nhóm trong ngày không bị trừ thêm suất nhóm.
   * Hạn mức tự động reset vào 00:00 (giờ Việt Nam).
   * Vieclam24h không chiếm suất nhóm Facebook.
3. **Admin quản trị gói cước:** Admin có thể vào trang `/admin` để nâng cấp gói Pro cho user, chọn ngày hết hạn và cập nhật chính sách `PlanPolicy`.
