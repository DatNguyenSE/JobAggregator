> Tài liệu thiết kế tham chiếu cho yêu cầu ADMIN-04 và ADMIN-05 trong [SPEC](../SPEC.md). Đây là hợp đồng v1 viết trước khi triển khai. Rà soát 30/09/2026 cho thấy nó chưa khớp hoàn toàn với code hiện tại, nên hãy đối chiếu với `AdminUserService.cs` (nghiệp vụ) và `PlanAdminEndpoints.cs` (HTTP) trước khi dựa vào chi tiết.

# Hợp đồng API khóa/mở tài khoản — v1

Trạng thái: đã chốt để triển khai backend/frontend song song. Đây là đặc tả, chưa phải API đã deploy. Backend hiện tại chưa trả các trường mới. Không sửa API subscription/policy hiện có. Không bổ sung credit, không đổi WebSocket.

## 1. Quy ước và phân công

- Đường dẫn dưới đây tính từ /api; frontend dùng API_BASE_URL hiện có, không hardcode domain/stage AWS.
- Bearer access token Cognito. Các endpoint quản trị yêu cầu Admin và tài khoản Active. Frontend không gửi actorId, role hoặc Cognito username.
- JSON camelCase; GUID là string; thời gian ISO 8601 UTC, có Z.
- Backend phụ trách API, migration, IAM/SAM, trạng thái đồng bộ và audit. Agent frontend phụ trách Angular, service/model, giao diện, xử lý lỗi.
- Không tự chạy test/build/deploy theo yêu cầu người dùng. Backend cung cấp tài liệu deploy/test sau khi code hoàn tất.

## 2. Kiểu dữ liệu dùng chung

```typescript
export type AccountStatus = 'Active' | 'Suspended';
export type StatusSyncState = 'NotRequested' | 'Pending' | 'Synced' | 'Failed';
export type StatusActionBlockReason =
  | 'self_account'
  | 'protected_admin'
  | 'sync_pending'
  | 'sync_failed'
  | 'protection_check_unavailable'
  | null;

export interface AccountStatusSync {
  state: StatusSyncState;
  operationId: string | null;
  desiredStatus: AccountStatus | null;
  updatedAt: string | null;
  errorCode: 'cognito_sync_failed' | 'identity_not_found' | null;
  message: string | null;
}
export interface AccountStatusActions {
  canSuspend: boolean;
  canActivate: boolean;
  canRetrySync: boolean;
  blockedReason: StatusActionBlockReason;
}
export interface ManagedUser {
  id: string;
  displayName: string | null;
  cognitoSub: string;
  status: AccountStatus; // Trạng thái truy cập thực tế tại ứng dụng.
  subscription: {
    planCode: 'Free' | 'Pro';
    expiresAt: string | null;
    version: number;
  } | null;
  statusVersion: number; // Số nguyên >= 1, độc lập subscription.version.
  statusSync: AccountStatusSync;
  statusActions: AccountStatusActions;
}
export interface ManagedUsersResponse {
  users: ManagedUser[];
  page: number;
  hasMore: boolean;
}
export interface AccountStatusMutationResponse {
  operationId: string; // ID lệnh được tiếp nhận; có thể khác operation hiện tại khi replay lệnh cũ.
  replayed: boolean;
  user: ManagedUser; // Snapshot MỚI NHẤT của user, không phải snapshot lịch sử của lệnh.
}
export interface AccountStatusError {
  code: string;
  message: string; // Thông báo an toàn để hiển thị bằng Angular text binding.
  currentUser?: ManagedUser;
}
```

Không bổ sung email vào danh sách vì AppUser hiện không lưu email. Hiển thị displayName; nếu trống dùng id/cognitoSub hiện có. Không lấy thông tin từ JWT chưa xác minh để quyết định quyền.

## 3. Danh sách người dùng

`GET /api/admin/users?page=1` → 200 `ManagedUsersResponse`.

Giữ page/hasMore, 20 người/trang và các trường cũ. Bổ sung statusVersion/statusSync/statusActions. Hồ sơ Google đã liên kết không xuất hiện thành dòng riêng; thao tác trên tài khoản chính áp dụng cả các danh tính liên kết.

Tài khoản chưa từng có yêu cầu đồng bộ: state=NotRequested, các trường còn lại của statusSync=null. NotRequested không phải lỗi và không khẳng định Cognito đã đồng bộ.

Frontend dựa trên statusActions để hiển thị thao tác; backend kiểm tra lại ở mỗi mutation. Không suy ra quyền chỉ từ nhãn trạng thái hoặc việc nút đã hiện.

## 4. Đổi trạng thái

`PUT /api/admin/users/{id}/status`

```json
{
  "status": "Suspended",
  "reason": "Vi phạm quy định sử dụng"
}
```

- status chỉ Active hoặc Suspended.
- reason bắt buộc, trim rồi dài 1–500 ký tự.
- Giao diện đơn giản hóa: Không dùng version hay operationId cho chức năng trạng thái này. Không cung cấp API retry.

200 → `AccountStatusMutationResponse` với snapshot user mới nhất.

### Quy tắc trạng thái thực tế

- Khóa: database chuyển Suspended trước khi gọi Cognito; API từ chối request mới của tài khoản đó dù access token còn hạn.
- Mở: giữ Suspended trong khi đồng bộ; chỉ chuyển Active khi tất cả danh tính liên quan được bật thành công.
- Khóa không xóa dữ liệu, không đổi Pro/ngày hết hạn và không tự hủy lượt cào đã được nhận.

## 5. Chống gửi lặp và xung đột
- Dự án nhỏ (phiên bản thu gọn): Bỏ qua cơ chế chống gửi lặp qua `operationId` và bảng lưu trạng thái.
- Giao diện vô hiệu hóa nút trong lúc gửi để tránh double-click.

## 6. Lỗi và quyền thao tác

Lỗi nghiệp vụ trả `AccountStatusError`. Không trả raw exception AWS, token, username bí mật hoặc nội dung cấu hình.

- 400 `validation_error`: body/lý do/status/version/UUID không hợp lệ.
- 401: thiếu/hết hạn token; middleware có thể trả body rỗng. Giữ luồng đăng nhập lại hiện có.
- 403 `forbidden`: không phải Admin; middleware có thể trả body rỗng.
- 403 `account_suspended`: tài khoản người gọi bị khóa; áp dụng cả /api/me và API khác được bảo vệ.
- 403 `self_account`: không được thay đổi trạng thái chính mình.
- 403 `protected_admin`: không khóa/mở tài khoản thuộc nhóm Admin qua tính năng này. V1 bảo vệ TẤT CẢ Admin, tránh bài toán khóa Admin cuối cùng; không cung cấp API đổi vai trò.
- 404 `user_not_found`: không có tài khoản chính tương ứng; ID hồ sơ phụ đã liên kết cũng bị từ chối.
- 409 `version_conflict`: kèm currentUser.
- 409 `operation_conflict`: trùng operationId nhưng khác yêu cầu.
- 409 `status_sync_pending`: đã có thao tác đang xử lý, kèm currentUser.
- 409 `status_sync_failed`: cần retry thao tác cũ trước, kèm currentUser.
- 409 `status_sync_not_retryable`: retry khi không có thao tác cần retry hoặc chưa được retry, kèm currentUser.
- 503 `protection_check_unavailable`: không xác minh được quyền Admin của tài khoản đích; KHÔNG tiếp nhận thay đổi mới.
- 429/5xx hoặc timeout khác: kết quả có thể chưa rõ. Tải lại trạng thái hoặc thử lại đúng operationId; không báo chắc chắn rằng thao tác chưa được lưu.

Ví dụ:
```json
{
  "code": "version_conflict",
  "message": "Trạng thái tài khoản đã thay đổi. Hãy tải lại trước khi tiếp tục."
}
```
Thực tế version_conflict luôn kèm currentUser đầy đủ theo ManagedUser; ví dụ rút gọn chỉ minh họa code/message.

Phân biệt: Cognito lỗi SAU khi yêu cầu được lưu → 202 với statusSync.state=Failed (hoặc Pending nếu kết quả chưa chốt). Không trả 503 như thể chưa tiếp nhận lệnh. Bảo vệ Admin kiểm tra cả danh tính chính và các danh tính Google liên kết; lỗi xác minh thì không cho thao tác.

blockedReason dùng cho thao tác đổi trạng thái. `sync_failed` vẫn có thể đi cùng canRetrySync=true. `self_account`, `protected_admin`, `protection_check_unavailable` thì cả ba quyền=false. Trong Pending, chỉ backend có quyền bật canRetrySync khi phát hiện thao tác có thể phục hồi an toàn.

## 8. Yêu cầu giao diện và interceptor

- Tên trạng thái: Active → Hoạt động; Suspended → Bị khóa.
- Pending → Đang đồng bộ; Failed → Đồng bộ chưa hoàn tất; Synced → Đã đồng bộ; NotRequested → Chưa có yêu cầu đồng bộ.
- Modal ghi đúng tài khoản, hành động, lý do bắt buộc. Không gọi mutation khi chỉ mở modal.
- Disable submit/retry trong lúc request; không cập nhật thành công trước response.
- 202: giữ trạng thái thực tế từ response; thông báo mục tiêu chưa hoàn tất. Nút retry theo canRetrySync.
- Dùng currentUser khi có; sau mutation thay dòng bằng response.user. Nếu response replay lệnh cũ, ưu tiên trạng thái user mới nhất, không suy ra thành công từ body đã gửi.
- GET danh sách giữ phân trang cũ. Có nút tải lại; không cần thêm polling nền liên tục.
- Khi account_suspended: dừng thao tác/theo dõi yêu cầu cần auth, hiện “Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.” và cho đăng xuất. Không tự refresh/retry vòng lặp, không đổi thành thông báo sai mật khẩu/hết phiên.
- Frontend hiện normalizeHttpError làm mất code/currentUser: cần bổ sung trường tùy chọn vào AppError và whitelist mã lỗi hợp đồng này trong interceptor/normalizer. Giữ tương thích scrape_access_denied và account_link_conflict hiện có. Không hiển thị tùy ý nội dung lỗi AWS/HTML.
- Backend chưa deploy: không có statusActions/statusVersion thì disable thao tác mới và hiển thị cần cập nhật backend, không crash hoặc mặc định cho phép.
- Không thêm màn hình audit trong v1; backend ghi audit để truy vết. Không thêm API xóa tài khoản, đổi role, hủy Pro hoặc hủy liên kết.

## 9. Checklist bàn giao

Frontend có thể triển khai ngay theo hợp đồng này; kết nối thực tế sau khi backend được deploy. Không cần chờ backend viết xong để làm component/service/models.

- Backend: thực hiện đầy đủ schema trên, quản lý idempotency/concurrency/sync bền vững, bảo vệ Admin và alias, audit, IAM/SAM, tài liệu deploy/test.
- Frontend: chỉ sửa Angular; thông báo rõ các thay đổi cần thiết ở AppError/interceptor/guard cho account_suspended, không tự đổi backend.
- Test do người dùng thực hiện: khóa/mở User, API bị chặn khi token còn hạn, danh tính Google liên kết, tự khóa/Admin khác bị chặn, version cũ, request lặp/mất phản hồi, sync lỗi rồi retry, giữ nguyên Pro/lịch sử.
