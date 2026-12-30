# Angular frontend — cấu trúc và quy ước

Ứng dụng Angular 20 standalone, chia theo tính năng, lazy-load trang. Không tạo NgModule hoặc một service tổng cho mọi nghiệp vụ. Hướng dẫn tham chiếu: https://v20.angular.dev/style-guide và https://angular.dev/guide/http/interceptors.

## Cấu trúc
```text
src/
  assets/locations.json               Dữ liệu địa danh tĩnh (asset)
  environments/environment.ts         Cấu hình public API/Cognito/redirect
  app/
    core/
      config/                         Khởi tạo Amplify (auth.config.ts) và DI token API_BASE_URL (api.config.ts)
      auth/                           SDK adapter, session state, auth/account-link service, guards, model user, auth-error
        services/                     CognitoClientService, AuthService, SessionStateService, AccountLinkService
      http/                           Token interceptor, error interceptor, timeout/request context
      errors/                         AppError, AppNoticeService và GlobalErrorHandler
    core/theme/                       ThemeService: sáng/tối, lưu localStorage, mặc định theo hệ điều hành
    shared/components/icon/           app-icon: bộ icon SVG (Lucide) dùng chung, thay emoji và SVG inline
    shared/components/google-logo/    app-google-logo: logo Google nhiều màu (ngoại lệ có chủ đích theo guideline thương hiệu)
    layout/
      sidebar/                        Thanh điều hướng trái, thẻ nâng cấp/hạn mức, thẻ người dùng, đăng xuất
      topbar/                         Breadcrumb, ô tìm nhanh (Ctrl/⌘ K, chuyển về Trang chủ với ?q=), đổi giao diện, chuông, avatar
      notifications/                  Chuông: danh sách lượt cào vừa kết thúc (lấy từ API lịch sử), badge chưa xem
      theme-toggle/                   Nút đổi giao diện sáng/tối
    features/
      home/
        pages/home/                   Trang chủ: kho việc làm dạng thẻ (đọc catalog, không cào). Tải danh sách, nhãn nghề và nhóm
        services/home-filter.store.ts Bộ lọc của trang chủ: lựa chọn của người dùng, tiêu chí gửi API và phần được nhớ cho lần sau (cấp component)
        utils/home-filters.ts         Đọc/ghi bộ lọc trong localStorage, mô tả mức kinh nghiệm
      auth/
        components/
          otp-input/                  Input nhập mã OTP/MFA (ControlValueAccessor)
          totp-qr/                    Hiển thị QR thiết lập TOTP MFA
        pages/
          login/                      Đăng nhập, đăng ký, OAuth callback, MFA
          account-link/               Liên kết tài khoản Google/Email
          account-security/           Quản lý bảo mật tài khoản (đổi mật khẩu, MFA)
          user-profile/               Hồ sơ người dùng
      admin/                          Dùng khung chung (sidebar + topbar); điều hướng nội bộ là tab ngang, mỗi tab là route con của /admin
        components/
          membership/                 Tab Người dùng & gói (/admin/users): bảng người dùng, gói Pro, khóa/mở khóa; cột phải là hạn mức Pro
          catalog-settings/           Tab Thời hạn tin (/admin/settings): số ngày mặc định coi tin không nêu hạn là hết hạn (PUT /api/admin/settings/catalog)
          stat-card/                  Ô chỉ số KPI (presentational)
        pages/
          dashboard/                  Khung admin: tiêu đề, thanh tab, router-outlet; guard Admin ở route cha
          overview/                   Tab Tổng quan (/admin): KPI và biểu đồ tin mới theo ngày của toàn hệ thống (GET /api/admin/overview), cấu hình hiện tại, người dùng và lượt cào gần đây
          sources/                    Tab Nguồn dữ liệu (/admin/sources): bọc ScrapeWorkspace ở chế độ admin
        services/
          admin-users.service.ts      HTTP quản trị: số liệu tổng quan, người dùng, gói và chính sách
      jobs/
        components/
          scrape-workspace/           Container: giữ state form, dựng tiêu chí, nối các panel với JobSearchSession (dùng chung với admin)
          facebook-panel/             Danh mục nhóm Facebook, form cào nhóm (presentational)
          vieclam24h-panel/           Form tìm Vieclam24h: từ khóa, hình thức, tỉnh/quận (presentational)
          scrape-limit-controls/      Cuối form lấy tin: ô số tin cần lấy và nút tìm/lấy tin (presentational)
          job-results-section/        Thông báo, retry, phân trang, lưới tin đã lưu (presentational)
          run-results/                Khung một lượt lấy tin: tiến độ, tin tìm được, kết quả (presentational)
          job-tile/                   Thẻ gọn một tin, dùng ở Trang chủ và trang lấy tin
        utils/job-format.ts           Định dạng lương, ngày đăng và mô tả hạn nộp hồ sơ (describeExpiry)
        data/locations.ts             Dữ liệu/mapping địa danh
        models/job.model.ts           DTO của tính năng jobs. Tên trường viết camelCase, đúng như JSON của API (kể cả SearchCriteriaDto)
        pages/
          scrape-jobs/                Trang cào dữ liệu (/scrape): tìm tin đã lưu và cào
          my-scraped-jobs/            Trang việc làm đã cào của người dùng
          run-history/                Trang lịch sử các lần chạy cào
        services/
          job.service.ts              HTTP nghiệp vụ việc làm
          job-workspace.facade.ts     Facade chạy tìm/cào và polling theo mã lượt
          job-search-session.service.ts  State kết quả, danh mục nhóm, phân trang (cấp component, không dùng chung)
          facebook-url.ts             Chuẩn hóa URL nhóm Facebook và lịch sử URL
      errors/
        pages/not-found/              Trang 404
    app.config.ts                     Đăng ký providers một lần (ErrorHandler, Router, HttpClient + interceptors)
    app.routes.ts                     Điều hướng lazy và guard (authGuard, adminGuard)
    app.ts/html/scss                  Shell tài khoản, đăng xuất, thông báo toàn app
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
- GlobalErrorHandler nhận lỗi chưa được xử lý và luôn ghi ra console. Lỗi HTTP (AppError) vẫn do form/trang tự báo nên không hiện gì thêm. Lỗi khác là lỗi của chính ứng dụng (ví dụ tệp script không còn sau một bản phát hành): dải AppNotice ở đầu trang đề nghị tải lại. Cảnh báo trình duyệt báo qua sự kiện lỗi không kèm exception (như ResizeObserver) được bỏ qua.
- /me dùng HttpClient chuẩn, không bỏ qua interceptor bằng HttpBackend.
- Polling dừng khi nhận 401/403; subscription nhóm cũ bị hủy khi tải lại hoặc rời trang.

## Bảo mật và giới hạn
- environment.ts được đóng vào bundle: chỉ lưu public identifiers, không có secret/password/API key.
- Redirect hiện là localhost:4200, phục vụ môi trường kiểm thử. Trước publish, khai báo URL HTTPS thật ở Cognito/SAM và cập nhật environment; không suy ra redirect tùy ý từ query URL.
- Token trong sessionStorage vẫn có thể bị đọc nếu xảy ra XSS; đây không phải HttpOnly cookie/BFF. Không tuyên bố chống XSS tuyệt đối.
- Giữ Angular escaping/sanitization; không dùng bypassSecurityTrust cho dữ liệu bài viết. Link mở tab mới có noopener/noreferrer.
- Không dùng WebSocket: tiến độ lượt cào lấy bằng polling theo mã lượt. Nhịp 1,8 giây, giãn dần tới 5 giây khi tiến độ không đổi, và dừng khi tab bị ẩn (hỏi lại ngay khi tab hiện).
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
- Dashboard không import page người dùng: cả hai dùng component ScrapeWorkspace trong feature jobs.
- JobsPage không bật adminWorkspace; dashboard bật chế độ quản lý, và component vẫn kiểm tra quyền từ AuthService.
- Sử dụng component nghiệp vụ chung không có nghĩa dùng chung trang Admin/User.
- Dữ liệu địa danh đặt trong jobs/data. Core không import feature; data-access không import UI.
- TypeScript `strict` và `strictTemplates` đang bật. Không cần đổi toàn bộ tên file sang `*.component.ts`: tên file ngắn đang dùng là nhất quán với Angular standalone hiện tại.
- Logic state tìm kiếm/polling của `ScrapeWorkspace` đã được tách sang `ScrapeWorkspaceFacade` (`features/jobs/services/job-workspace.facade.ts`).
- ESLint (`eslint.config.mjs`) đã bật rule `architecture/boundaries` kiểm tra ranh giới import tự động (`core` không import `features`, `services`/`data-access` không import `pages`/`components`, `features` không import `aws-amplify` trực tiếp, code dùng lại không import `pages`, `admin` không import `jobs/pages`).
- Prettier (`npm run format:check`) kiểm tra định dạng; `npm run lint` kiểm tra ESLint với `--max-warnings=0`.
- Build và 27 kiểm thử đạt sau lần rà soát này. Không đổi database hoặc backend.


Service đăng nhập đặt tại core/auth/services; service nghiệp vụ jobs và facade đặt tại features/jobs/services. Tests đặt cạnh service.

Liên kết Google/email: AccountLinkService điều phối ticket ngắn hạn; backend kiểm tra hai chứng minh đăng nhập và ánh xạ về AppUser chính. ID token chỉ gửi trong body hai endpoint liên kết để chứng minh nhà cung cấp/thời điểm đăng nhập, không dùng thay access bearer.

## Ngành nghề và hạn tin
- Mỗi tin có `occupations` (tối đa 3 nhãn trong danh mục 53 nghề của Vieclam24h, `OccupationCatalog` ở backend) và `industry` (lĩnh vực công ty, chỉ Vieclam24h). Tin Facebook được Bedrock gán nhãn từ cùng danh mục; không có nhãn phù hợp thì dùng "Nghề nghiệp khác".
- `expiresAt` là hạn nộp hồ sơ. Vieclam24h trả hạn thật; bài Facebook có hạn khi bài ghi rõ. Tin không có hạn dùng ngày đăng cộng `DefaultExpiryDays` (mặc định 30, Admin sửa ở mục "Thời hạn tin") và được đánh dấu `expiryIsEstimated`. Đổi số ngày sẽ tính lại ngay các tin ước tính.
- API tìm kiếm mặc định ẩn tin đã hết hạn (`includeExpired=true` để xem cả tin hết hạn) và nhận `occupation`. `GET /api/jobs/occupations?source=` trả các nhãn phổ biến cho chip lọc ở Trang chủ. Backend giữ kết quả này trong bộ nhớ 1 phút, nên trên AWS nhãn của tin vừa cào có thể hiện chậm tối đa 1 phút.
- Tin cũ chưa có nhãn nghề cho đến khi được cào lại.