---
name: angular-architecture
description: Cấu trúc và quy ước kiến trúc Angular 20 standalone cho dự án job-aggregator-ui. Sử dụng khi tạo feature, page, component, service, guard, interceptor mới hoặc kiểm tra ranh giới phụ thuộc (dependency boundaries) trong Angular frontend.
---

# Angular Architecture (`job-aggregator-ui`)

Dự án sử dụng **Angular 20** (standalone components, không dùng `NgModule`), tổ chức theo **feature-based architecture** với lazy-loaded routes và ESLint boundary enforcement.

Tài liệu chi tiết của repo: `job-aggregator-ui/ARCHITECTURE.md`.

## Cấu trúc thư mục (`job-aggregator-ui/src/`)

```text
src/
  assets/locations.json               Dữ liệu địa danh tĩnh
  environments/environment.ts         Cấu hình public (API URL, Cognito, redirect) — KHÔNG chứa secret
  app/
    core/                             Hạ tầng dùng chung toàn app (singleton, SDK adapter, HTTP, errors)
      config/                         DI tokens & cấu hình (api.config.ts, auth.config.ts)
      auth/                           Guards (auth.guard.ts, admin.guard.ts), models, auth-error.ts
        services/                     CognitoClientService, AuthService, SessionStateService, AccountLinkService
      http/                           Interceptors (api-error.interceptor.ts, auth.interceptor.ts), request-context.ts
      errors/                         AppError, AppNoticeService, GlobalErrorHandler
    features/                         Các tính năng độc lập, chia theo domain
      <feature>/
        components/                   Component tái sử dụng trong feature (không phải route page)
        pages/                        Route pages (lazy-loaded từ app.routes.ts)
        services/                     HTTP services & Facades quản lý state/polling
        models/                       DTO / interfaces của feature
        data/                         Dữ liệu tĩnh riêng của feature (nếu có)
    app.config.ts                     Providers toàn cục (Router, HttpClient + interceptors, ErrorHandler)
    app.routes.ts                     Lazy routes + guards
    app.ts / .html / .scss            App shell
```

### Quy tắc đặt file
- **Tests**: Đặt `*.spec.ts` ngay cạnh file được kiểm thử.
- **Naming**: Dùng tên file ngắn gọn theo quy ước Angular standalone hiện tại (ví dụ `login.ts`, `job.service.ts`, `auth.guard.ts`), mỗi file 1 class/service/component chính.
- **Shared**: Chỉ tạo `shared/components` hoặc `shared/pipes` khi có thành phần dùng chung giữa nhiều feature; không tạo thư mục rỗng làm khung trước.

## Ranh giới phụ thuộc (ESLint `architecture/boundaries`)

Các quy tắc sau được kiểm tra tự động qua `npm run lint` (`eslint.config.mjs`):

1. **`core` không phụ thuộc `features`**: Không import từ `features/` bên trong `core/`.
2. **`services` / `data-access` không phụ thuộc UI**: Không import từ `pages/` hoặc `components/` bên trong `services/` hay `data-access/`.
3. **Cô lập SDK AWS Amplify**: Code trong `features/` (trừ `*.spec.ts`) không import `aws-amplify` trực tiếp — phải đi qua `core/auth/services/cognito-client.service.ts` và `AuthService`.
4. **Code dùng lại không import `pages/`**: Các file ngoài `pages/` trong `features/` không được import route page.
5. **Cô lập `admin` và `jobs`**: `features/admin/` không được import `features/jobs/pages/` (dùng component dùng chung như `JobWorkspace` ở `features/jobs/components/`).

## Quy ước phát triển

- **Forms**: Giữ nhất quán `FormsModule` (template-driven) hoặc chuyển trọn vẹn cả form sang typed reactive forms; không trộn lẫn hai kiểu trong cùng một form.
- **HTTP & Lỗi**: Chuỗi `apiErrorInterceptor -> authInterceptor -> API`; lỗi trả về dưới dạng `AppError`. Không bypass interceptor bằng `HttpBackend` cho `/me`.
- **TypeScript**: Bật `strict` và `strictTemplates`; tránh dùng `any` (`@typescript-eslint/no-explicit-any: error`), lifecycle hooks phải implement interface (ví dụ `implements OnInit`).

## Lệnh kiểm tra bắt buộc sau khi sửa

Chạy trong `job-aggregator-ui/`:
```powershell
npm run format      # Format code với Prettier
npm run lint        # ESLint + kiểm tra architecture/boundaries (--max-warnings=0)
npm run build       # Production build
```
