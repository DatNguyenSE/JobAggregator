# Angular frontend — cấu trúc và quy ước

Ứng dụng Angular 20 standalone, chia theo tính năng, lazy-load trang. Không tạo NgModule hoặc một service tổng cho mọi nghiệp vụ. Hướng dẫn tham chiếu: https://v20.angular.dev/style-guide và https://angular.dev/guide/http/interceptors.

## Cấu trúc
```text
src/
  environments/environment.ts         Cấu hình public API/Cognito/redirect
  app/
    core/
      config/                         Khởi tạo Amplify và DI token API_BASE_URL
      auth/                           SDK adapter, session state, auth service, guard, model user
      http/                           Token interceptor, error interceptor, timeout context
      errors/                         AppError, thông báo và GlobalErrorHandler
    features/
      auth/pages/login/               Form đăng nhập và các bước xác thực
      admin/pages/dashboard/          Dashboard riêng, guard Admin
      jobs/
        pages/jobs-page.ts           Trang người dùng
        components/job-workspace/     Component nghiệp vụ dùng chung với admin
        data/locations.ts             Dữ liệu địa danh
        services/job.service.ts    HTTP nghiệp vụ việc làm
        models/job.model.ts           DTO của tính năng jobs
    app.config.ts                     Đăng ký providers một lần
    app.routes.ts                     Điều hướng lazy và guard
    app.ts/html/scss                   Shell tài khoản, đăng xuất, thông báo toàn app
```

Chỉ tạo shared/components, shared/pipes khi thực sự có thành phần dùng lại giữa nhiều feature; không tạo thư mục rỗng để làm bộ khung. Kiểm thử đặt cạnh file được kiểm thử. Một file chứa một service/component chính.

## Trách nhiệm
- Page xử lý form và trạng thái hiển thị, không import Amplify trực tiếp.
- CognitoClient là biên SDK có thể mock. AuthService điều phối /me và session.
- SessionState cung cấp readonly signals; response cũ không được phục hồi user sau logout/401.
- JobService chỉ gọi API, không nhận token từ component và không hardcode URL riêng.
- Guard hỗ trợ điều hướng. Phân quyền thực sự vẫn do backend kiểm tra.
- Form hiện dùng FormsModule/template-driven với validation Angular, không trộn thêm ReactiveForms cho cùng form. Khi tách các form phức tạp có thể chuyển nguyên form sang typed reactive forms.

## HTTP và lỗi
Chuỗi request: apiErrorInterceptor → authInterceptor → API. Lỗi đi ngược về component dưới dạng AppError.
- Chỉ gắn access token cho đúng origin và prefix /Prod/api/. Không gửi ID token làm bearer.
- Amplify refresh token theo SDK; không tự viết thuật toán JWT/SRP.
- Không có session: chặn request trước khi gửi; 401 xóa identity trên UI và chuyển tới login.
- 403 giữ phiên, thông báo thiếu quyền; không gây vòng lặp đăng nhập.
- Network, 400/404/409/429/5xx và timeout có thông báo an toàn; không in raw backend response/token/password.
- Không tự retry POST cào/retry xử lý. Idempotency-Key tiếp tục do flow cào sử dụng.
- Timeout mặc định 35 giây; /me 15 giây; chờ SDK khôi phục session 10 giây.
- GlobalErrorHandler chỉ dành cho lỗi chưa được xử lý; lỗi HTTP dự kiến vẫn hiện tại form/trang.
- /me dùng HttpClient chuẩn, không bỏ qua interceptor bằng HttpBackend.
- Polling dừng khi nhận 401/403; subscription nhóm cũ bị hủy khi tải lại hoặc rời trang.

## Bảo mật và giới hạn
- environment.ts được đóng vào bundle: chỉ lưu public identifiers, không có secret/password/API key.
- Redirect hiện là localhost:4200, phục vụ môi trường kiểm thử. Trước publish, khai báo URL HTTPS thật ở Cognito/SAM và cập nhật environment; không suy ra redirect tùy ý từ query URL.
- Token trong sessionStorage vẫn có thể bị đọc nếu xảy ra XSS; đây không phải HttpOnly cookie/BFF. Không tuyên bố chống XSS tuyệt đối.
- Giữ Angular escaping/sanitization; không dùng bypassSecurityTrust cho dữ liệu bài viết. Link mở tab mới có noopener/noreferrer.
- WebSocket chưa xác thực đã bỏ khỏi frontend; backend WebSocket vẫn cần bảo vệ trước production.
- CSP, HSTS, frame-ancestors và các header triển khai phải cấu hình ở nơi host frontend/API khi chọn hạ tầng; chưa được cấu hình bởi bước refactor này.
- Đăng nhập thật, Google callback và API /me trên AWS vẫn cần thử sau deploy. MFA enrollment/selection và liên kết tài khoản đã có code ngày 20/09; chờ người dùng nghiệm thu theo ACCOUNT-SECURITY-DEPLOY-STEP.md.
- Pro/credit/policy không nằm trong bước refactor này.

## Kiểm tra
```powershell
npm run build
npm run format:check
node node_modules/@angular/cli/bin/ng.js test --watch=false --browsers=ChromeHeadless
npm audit
```
Kết quả 18/09/2026: production build đạt (initial khoảng 434 kB), format đạt, 23 tests đạt, npm audit 0 vulnerabilities tại thời điểm chạy.
Đã thêm Prettier và script format/format:check; không ép thay Angular major version.


## Rà soát sau khi tách Admin
- Dashboard không import page người dùng: cả hai dùng component JobWorkspace trong feature jobs.
- JobsPage không bật adminWorkspace; dashboard bật chế độ quản lý, và component vẫn kiểm tra quyền từ AuthService.
- Sử dụng component nghiệp vụ chung không có nghĩa dùng chung trang Admin/User.
- Dữ liệu địa danh đặt trong jobs/data. Core không import feature; data-access không import UI.
- TypeScript strict và strictTemplates đang bật. Không cần đổi toàn bộ tên file sang *.component.ts: tên file ngắn đang dùng là nhất quán với Angular standalone hiện tại.
- Component JobWorkspace vẫn phụ trách khá nhiều state tìm kiếm/polling; trước khi thêm Pro/policy nên tách logic tác vụ thành facade riêng. Đây là giới hạn bảo trì hiện tại, không đánh dấu đã giải quyết.
- Chưa có ESLint kiểm tra ranh giới import tự động; Prettier chỉ kiểm tra định dạng, không thay thế lint.
- Build và 27 kiểm thử đạt sau lần rà soát này. Không đổi database hoặc backend.


Service đăng nhập đặt tại core/auth/services; service nghiệp vụ jobs và facade đặt tại features/jobs/services. Tests đặt cạnh service.

Liên kết Google/email: AccountLinkService điều phối ticket ngắn hạn; backend kiểm tra hai chứng minh đăng nhập và ánh xạ về AppUser chính. ID token chỉ gửi trong body hai endpoint liên kết để chứng minh nhà cung cấp/thời điểm đăng nhập, không dùng thay access bearer.
