# Đặc tả tổng quát: GomViec (JobAggregatorMVP)

| Mục | Giá trị |
| :--- | :--- |
| Phiên bản tài liệu | 1.0 |
| Cập nhật | 07/12/2026 |
| Trạng thái | Nguồn sự thật duy nhất về nghiệp vụ. Mọi tài liệu khác trong `docs/` chỉ đi sâu vào một phần của đặc tả này. |
| Bản đặc tả Word đầy đủ | [SRS toàn hệ thống v2.2](submission/JobAggregatorMVP-SRS-Toan-He-Thong-vi-v2.2.docx) |

Khi code và tài liệu mâu thuẫn, code là bằng chứng. Hãy sửa tài liệu này trong cùng pull request thay đổi hành vi.

---

## 1. Mục tiêu và phạm vi

### 1.1 Bài toán
Tin tuyển dụng tại Việt Nam phân tán trên nhiều kênh (website việc làm, nhóm Facebook), mỗi nơi một định dạng. Người tìm việc phải xem từng nơi và đọc bài tự do không có cấu trúc.

### 1.2 Giải pháp
GomViec thu thập tin từ nhiều nguồn, dùng AI chuẩn hóa thành các trường thống nhất, lưu vào một kho chung và cho người dùng tìm kiếm tức thì.

### 1.3 Trong phạm vi MVP
- Nguồn dữ liệu: **Vieclam24h** và **nhóm Facebook công khai** (qua Apify).
- Tìm kiếm trên kho tin đã lưu.
- Cào chủ động theo gói, có hạn mức.
- Hồ sơ tìm việc, lịch sử cào, danh sách tin đã cào của cá nhân.
- Quản trị người dùng, gói và hạn mức.

### 1.4 Ngoài phạm vi MVP
Xem [Lộ trình](status-and-roadmap.md): theo dõi nhóm, cào nền buổi tối, CV và gợi ý việc bằng AI, thanh toán/credit. Nguồn Chotot được nhắc trong README cũ nhưng chưa nằm trong phạm vi đã triển khai.

---

## 2. Vai trò và quyền hạn

| Vai trò | Tìm tin đã lưu | Cào chủ động | Sửa hồ sơ tìm việc | Quản trị |
| :--- | :---: | :---: | :---: | :---: |
| Free | Có | Không | Không (chỉ đọc) | Không |
| Pro còn hạn | Có | Có, theo hạn mức | Có | Không |
| Pro hết hạn | Có | Không | Không (chỉ đọc) | Không |
| Admin | Có | Có | Có | Có |

Quy tắc chung:
- Mọi API nghiệp vụ yêu cầu đăng nhập (Cognito JWT). Nhóm `/api/admin/*` yêu cầu quyền Admin.
- Tài khoản bị khóa (`Suspended`) bị chặn ở mọi API với `403 account_suspended`, kể cả khi token còn hạn.
- Người dùng chỉ thấy lịch sử cào, tin đã cào và hồ sơ của chính mình.
- Tài khoản hết Pro vẫn xem được dữ liệu cũ của mình.

---

## 3. Yêu cầu chức năng

Mã yêu cầu dùng cho tham chiếu trong test và pull request.

### 3.1 Tài khoản và bảo mật (AUTH)
| Mã | Yêu cầu |
| :--- | :--- |
| AUTH-01 | Đăng ký, đăng nhập, xác minh email và khôi phục mật khẩu qua Amazon Cognito. |
| AUTH-02 | Hỗ trợ MFA bằng TOTP trong **Tài khoản & bảo mật**. |
| AUTH-03 | Đăng nhập Google qua Cognito. Khi gọi `GET /api/me` lần đầu bằng Google mà email đã thuộc một tài khoản mật khẩu đã xác minh, API trả `409 google_link_required` và không tạo `AppUser` hay `UserProfile` mới. |
| AUTH-04 | Liên kết Google yêu cầu xác thực cả hai phương thức. Phiếu liên kết có hiệu lực 5 phút. Sau khi liên kết, `AccountIdentities` ánh xạ danh tính Google về tài khoản gốc, dùng chung gói, hồ sơ và lịch sử. |
| AUTH-05 | Không tự gộp tài khoản Google đã có dữ liệu riêng. Email chỉ dùng để phát hiện trùng, không dùng để tự liên kết. |
| AUTH-06 | Nếu Cognito chưa trả đủ dữ liệu để kiểm tra trùng, API yêu cầu thử lại thay vì tạo tài khoản nội bộ. |

### 3.2 Tìm kiếm tin đã lưu (SEARCH)
| Mã | Yêu cầu |
| :--- | :--- |
| SEARCH-01 | Người dùng đăng nhập tìm tin Vieclam24h theo từ khóa, hình thức làm việc, tỉnh/thành, quận/huyện. |
| SEARCH-02 | Người dùng chọn một nhóm Facebook đã lưu và tìm theo chức danh trong nhóm đó. |
| SEARCH-03 | Tìm kiếm chỉ đọc `JobPosts` trong PostgreSQL. Nó không tạo lượt cào, không gửi queue và không trừ hạn mức. |
| SEARCH-04 | Kết quả có phân trang. Có thể mở rộng hoặc thu gọn từng tin. |
| SEARCH-05 | Bấm một thẻ việc làm ở trang chủ mở trang chi tiết `/jobs/{id}` trong ứng dụng, không chuyển thẳng sang bài gốc. Trang này hiển thị đầy đủ thông tin, tách mô tả, yêu cầu và quyền lợi thành danh sách gạch đầu dòng, và có nút mở bài gốc. Dữ liệu lấy từ `GET /api/jobs/{id}`. |

### 3.3 Cào chủ động (SCRAPE)
| Mã | Yêu cầu |
| :--- | :--- |
| SCRAPE-01 | Chỉ Pro còn hạn hoặc Admin được tạo lượt cào. Free bị từ chối ở bước tạo lượt. |
| SCRAPE-02 | **Facebook:** nhập URL nhóm công khai và số bài tối đa. Có hai chế độ: quét bảng tin (để trống từ khóa) hoặc tìm theo từ khóa trong nhóm. Dữ liệu lấy qua Apify, AI phân loại bài tuyển dụng và trích xuất trường. |
| SCRAPE-03 | **Vieclam24h:** nhập từ khóa bắt buộc cùng tiêu chí lọc. Hệ thống đọc dữ liệu có cấu trúc từ trang nguồn, không dùng bước AI phân loại bài tự do. |
| SCRAPE-04 | Hai nguồn ghi vào cùng bảng `JobPosts`. Bài trùng được cập nhật, không nhân bản. |
| SCRAPE-05 | Số bài yêu cầu là số bài lấy từ nguồn, không phải số tin mới. Hệ thống không cào bù theo số tin đã có. Số tin mới có thể ít hơn do trùng, không phải tin tuyển dụng, hoặc lỗi xử lý. |
| SCRAPE-06 | Gửi lại cùng `Idempotency-Key` trả về lượt đã tạo, không tạo lượt mới. |
| SCRAPE-07 | Không cho tạo lượt mới trong khi cùng người dùng và cùng đích còn lượt đang chạy. |
| SCRAPE-08 | Logo công ty (`JobPosts.EmployerLogoUrl`, chỉ nhận URL HTTPS tối đa 500 ký tự). Vieclam24h: lấy từ `employer_info.logo` của nguồn. Facebook: chỉ dùng lại logo đã lưu của công ty có **tên trùng hoàn toàn** (không phân biệt hoa thường), không tìm kiếm hay đoán. Không có logo thì giao diện in tên công ty (bỏ các từ loại hình đứng đầu như "Công Ty TNHH") trên nền màu cố định theo tên. Logo tải lỗi cũng quay về ô tên này. |

### 3.4 Hạn mức (QUOTA)
Giá trị mặc định lấy từ `PlanPolicy` của gói Pro. Admin sửa được.

| Mã | Yêu cầu |
| :--- | :--- |
| QUOTA-01 | Pro: tối đa **4 nhóm Facebook khác nhau mỗi ngày** và tối đa **20 bài nguồn mỗi lượt**. Admin: giới hạn bài mỗi lượt cao hơn (500 trên giao diện). |
| QUOTA-02 | Ngày tính theo giờ Việt Nam. Hạn mức đặt lại lúc 00:00 (UTC+7). |
| QUOTA-03 | Cào lại nhóm đã tính trong ngày dùng chung suất nhóm, không trừ thêm. |
| QUOTA-04 | Vieclam24h chỉ chịu trần bài mỗi lượt và không chiếm suất nhóm Facebook. |
| QUOTA-05 | Suất nhóm được ghi khi tiếp nhận lượt, trước khi gọi Apify. Lượt lỗi về sau vẫn giữ suất đã ghi. |
| QUOTA-06 | Trang `/account/usage` cho biết số nhóm còn lại hôm nay, thời điểm làm mới và các giới hạn của gói. Trang `/account/usage/history` liệt kê các lượt cào của chính người dùng theo ngày giờ Việt Nam (7, 30 hoặc 90 ngày): lúc nào, nhóm hoặc từ khóa nào, đọc bao nhiêu bài, bao nhiêu tin mới và cập nhật, trạng thái, và lượt đó có dùng một suất nhóm hay không. Dữ liệu từ `GET /api/jobs/usage?days=`. |

### 3.5 Tiến độ, lịch sử và xử lý lại (RUN)
| Mã | Yêu cầu |
| :--- | :--- |
| RUN-01 | Mỗi lượt có một mã (`ScrapeRun.Id`, cũng là `RunId` trong queue và `requestId` trong API). |
| RUN-02 | Trạng thái lượt: `pending` → `scraping` → `processing` → `complete`, `partial` hoặc `failed`. |
| RUN-03 | Angular hỏi trạng thái theo mã lượt qua `GET /api/jobs/search/{requestId}` (polling HTTP). |
| RUN-04 | Trang `/history` liệt kê lượt của chính người dùng, mới nhất trước, kèm số bài lấy, số tin mới, số tin cập nhật. |
| RUN-05 | Lượt `failed` hoặc `partial` còn dữ liệu gốc (`RawDataKey`) được **Xử lý lại**. Việc này đọc lại dữ liệu gốc đã lưu, không gọi Apify lần nữa. Lượt `complete` không có nút này. |
| RUN-06 | Gọi xem hoặc xử lý lại lượt của người khác bị từ chối (403/404). |

### 3.6 Tin tôi đã cào (MINE)
| Mã | Yêu cầu |
| :--- | :--- |
| MINE-01 | `UserScrapedJobs` nối tài khoản với tin hợp lệ của lượt cào chủ động. Nhiều tài khoản có thể cùng trỏ tới một `JobPost`. |
| MINE-02 | Trang cá nhân hiển thị nguồn, thời điểm cào đầu và gần nhất, hỗ trợ lọc theo nền tảng và từ khóa, phân trang, mở tin gốc. |
| MINE-03 | Tài khoản hết Pro vẫn xem được danh sách này. |

### 3.7 Hồ sơ tìm việc (PROFILE)
| Mã | Yêu cầu |
| :--- | :--- |
| PROFILE-01 | Mỗi tài khoản có tối đa một `UserProfile`: nghề mong muốn, kỹ năng, kinh nghiệm, khu vực, ca làm, khoảng lương. |
| PROFILE-02 | `GET /api/account/profile` đọc hồ sơ của chính mình. `PUT` yêu cầu Pro còn hạn. |
| PROFILE-03 | Backend khởi tạo hồ sơ rỗng khi `GET /api/me` nếu chưa có. |
| PROFILE-04 | Dữ liệu không hợp lệ bị chặn ở API. |

### 3.8 Quản trị (ADMIN)
| Mã | Yêu cầu |
| :--- | :--- |
| ADMIN-01 | Xem danh sách người dùng có phân trang. |
| ADMIN-02 | Cấp hoặc thu hồi Pro, đặt ngày hết hạn (`PUT /api/admin/users/{id}/subscription`). |
| ADMIN-03 | Sửa chính sách gói Pro: số nhóm mỗi ngày, bài mỗi lượt, bật/tắt cào (`PUT /api/admin/policies/pro`). |
| ADMIN-04 | Khóa và mở khóa tài khoản kèm lý do, đồng bộ với Cognito (`AdminDisableUser`, `AdminEnableUser`). Có thử lại đồng bộ khi lỗi. |
| ADMIN-05 | Admin không tự khóa chính mình (`self_account`) và không khóa Admin khác (`protected_admin`). |
| ADMIN-06 | Mọi thao tác thay đổi tài khoản ghi vào `AdminAudit`. |
| ADMIN-07 | Cấu hình danh mục: số ngày hết hạn mặc định của tin, từ 1 đến 365, mặc định 30 (`/api/admin/settings/catalog`). |

Chi tiết hợp đồng khóa/mở khóa: [Admin account status API](architecture/admin-account-status-api.md).

---

## 4. Mô hình dữ liệu

| Bảng | Vai trò |
| :--- | :--- |
| `AppUsers` | Người dùng nội bộ, vai trò, trạng thái `Active`/`Suspended`. |
| `AccountIdentities`, `AccountLinkRequests` | Ánh xạ danh tính đăng nhập (Cognito, Google) về một tài khoản. Phiếu liên kết. |
| `IdentitySyncStates` | Trạng thái đồng bộ khóa/mở khóa với Cognito. |
| `UserSubscriptions` | Gói và ngày hết hạn của người dùng. |
| `PlanPolicies` | Chính sách theo gói: số nhóm mỗi ngày, bài mỗi lượt, bật/tắt cào. |
| `CatalogSettings` | Cấu hình danh mục (một dòng duy nhất). |
| `FacebookGroups` | Nhóm Facebook đã biết, URL chuẩn hóa, lần cào thành công gần nhất. |
| `FacebookGroupDailyUsages` | Số nhóm khác nhau mỗi người dùng đã dùng trong ngày. |
| `ScrapeRuns` | Một lượt cào: nguồn, nhóm, người yêu cầu, giới hạn, trạng thái, bộ đếm, `RawDataKey`. |
| `JobPosts` | Kho tin chung của mọi nguồn. |
| `UserScrapedJobs` | Liên kết người dùng với tin họ đã cào. |
| `UserProfiles` | Hồ sơ tìm việc, tối đa một dòng cho mỗi tài khoản. |
| `JobLocations`, `SearchKeywords` | Danh mục địa điểm và từ khóa phục vụ tìm kiếm. |
| `AdminAudits` | Nhật ký thao tác quản trị. |
| `WebSocketConnections` | Kết nối WebSocket của hạ tầng thông báo worker (UI hiện dùng polling). |

Ràng buộc chính: mỗi tài khoản có tối đa một `UserProfile`. `ScrapeRuns` duy nhất theo cặp (chủ lượt, `IdempotencyKey`). `AccountIdentities` duy nhất theo cặp (tài khoản, nhà cung cấp).

---

## 5. Giao diện lập trình (REST)

Tiền tố `/api`. JSON camelCase, thời gian ISO 8601 UTC. Có Swagger ở môi trường Development.

| Nhóm | Điểm cuối | Quyền |
| :--- | :--- | :--- |
| Tài khoản | `GET /me` | Đăng nhập |
| | `GET /account/security`, `POST /account/link/start`, `POST /account/link/complete` | Đăng nhập |
| | `GET`, `PUT /account/profile` | Đăng nhập (`PUT` cần Pro còn hạn) |
| Cào | `POST /jobs/scrape/vieclam24h`, `POST /jobs/scrape/facebook` | Pro còn hạn |
| | `POST /jobs/scrape` (chọn nguồn qua `Sources`), `POST /jobs/scrape/{id}/retry` | Pro còn hạn (kiểm tra ở tầng dịch vụ) |
| Tìm kiếm | `POST /jobs/search/vieclam24h`, `POST /jobs/search/facebook`, `POST /jobs/search` | Đăng nhập |
| | `GET /jobs/facebook-groups` | Đăng nhập |
| | `GET /jobs/occupations` | Đăng nhập |
| | `GET /jobs/{id}` (chi tiết một tin) | Đăng nhập |
| Theo dõi | `GET /jobs/search/{requestId}` (trạng thái lượt) | Chủ lượt |
| | `GET /jobs/runs` (lịch sử) | Chủ lượt |
| | `GET /jobs/usage` (lượt cào theo ngày, suất nhóm đã dùng) | Chủ lượt |
| | `GET /jobs/my-scraped-jobs` | Chủ tài khoản |
| Quản trị | `GET /admin/users`, `PUT /admin/users/{id}/status`, `POST /admin/users/{id}/status/retry-sync` | Admin |
| | `PUT /admin/users/{id}/subscription` | Admin |
| | `GET /admin/policies`, `PUT /admin/policies/pro` | Admin |
| | `GET`, `PUT /admin/settings/catalog` | Admin |

Mã lỗi nghiệp vụ thường gặp: `google_link_required` (409), `account_suspended` (403), `self_account`, `protected_admin`.

---

## 6. Kiến trúc

### 6.1 Thành phần
| Lớp | Công nghệ | Thư mục |
| :--- | :--- | :--- |
| Giao diện | Angular 20 (standalone, signals) | `job-aggregator-ui/` |
| API | .NET 8 Minimal API, chạy trên Lambda hoặc Kestrel | `JobAggregator.Presentation/` |
| Nghiệp vụ | Dịch vụ, workflow cào, trích xuất AI | `JobAggregator.BusinessLogic/` |
| Dữ liệu | EF Core 8, PostgreSQL | `JobAggregator.DataAccess/` |
| Hạ tầng | AWS SAM: Cognito, API Gateway, SQS, Lambda, S3, RDS | `template.yaml` |
| Kiểm thử | Test tích hợp .NET, unit test Angular | `tests/`, `job-aggregator-ui/src/**/*.spec.ts` |

### 6.2 Luồng cào (tóm tắt)
```text
Người dùng → API (kiểm tra quyền, quota) → ScrapeRun `pending`
  → ScrapingQueue → DataFetcher (Apify / scraper) → lưu dữ liệu gốc (S3 hoặc đĩa)
  → AIProcessingQueue → AIProcessor (Bedrock Claude 3 Haiku) → JobPosts + UserScrapedJobs
  → Angular đọc tiến độ theo requestId
```
Tìm kiếm và cào là hai thao tác riêng: tìm kiếm chỉ đọc PostgreSQL. Chi tiết từng bước: [Luồng cào Facebook](architecture/facebook-scrape-flow.md).

### 6.3 Hai chế độ vận hành
| Thành phần | Local (Development) | AWS (Production) |
| :--- | :--- | :--- |
| Xác thực | Cognito. Có thể bật token thử `Auth__EnableLocalDevTokens` cho kiểm thử API | Cognito JWT |
| Điều phối cào | `Task.Run` trực tiếp khi `SCRAPING_QUEUE_URL` rỗng | SQS và Lambda |
| Dữ liệu gốc | Thư mục `temp-storage/` nếu không có S3 | S3 `RawDataBucket` |
| Cơ sở dữ liệu | PostgreSQL local | Amazon RDS for PostgreSQL |
| Giao diện | `ng serve` cổng 4200 | AWS Amplify Hosting |

Xem [Chạy local](operations/local-development.md) và [Hướng dẫn phát hành](operations/release-guide.md).

---

## 7. Yêu cầu phi chức năng

| Mã | Yêu cầu |
| :--- | :--- |
| NFR-01 | Tìm kiếm trên dữ liệu đã lưu trả kết quả trong khoảng vài trăm mili-giây, tách khỏi luồng cào. |
| NFR-02 | Cào chạy bất đồng bộ. Người dùng không giữ request HTTP trong lúc chờ nguồn. |
| NFR-03 | Worker xử lý lặp an toàn: nhận việc bằng chuyển trạng thái có điều kiện (`pending` → `scraping`) để hai lần giao cùng message không cùng chạy. |
| NFR-04 | Bí mật (khóa Apify, thông tin OAuth Google, chuỗi kết nối) nằm trong Secrets Manager hoặc cấu hình ngoài Git, không đặt trong mã nguồn hay Angular. |
| NFR-05 | Truy cập dữ liệu cá nhân luôn lọc theo chủ tài khoản ở phía server. |
| NFR-06 | Giao diện có bố cục co giãn theo màn hình, có chế độ sáng/tối và tôn trọng thiết lập giảm chuyển động của hệ điều hành. |
| NFR-07 | Mọi thay đổi lược đồ đi qua migration EF Core. Sao lưu trước khi áp dụng lên môi trường đích. |

---

## 8. Giao diện người dùng

| Đường dẫn | Màn hình | Quyền truy cập |
| :--- | :--- | :--- |
| `/` | Trang chủ: tin đã lưu | Đăng nhập |
| `/jobs/{id}` | Chi tiết một tin việc làm | Đăng nhập |
| `/scrape/facebook`, `/scrape/vieclam24h` (`/scrape` và `/jobs` chuyển hướng về Vieclam24h) | Tìm kiếm và cào, mỗi đường dẫn chỉ hiện một nguồn. Mục "Cào dữ liệu" ở thanh bên mở hai lựa chọn Facebook và Vieclam24h | Đăng nhập (cào cần Pro) |
| `/my-scraped-jobs` | Tin tôi đã cào | Đăng nhập |
| `/history` | Lịch sử cào và xử lý lại | Đăng nhập |
| `/account/profile`, `/account/usage`, `/account/usage/history`, `/account` | Hồ sơ tìm việc, lượt còn lại, lịch sử sử dụng, cài đặt (bảo mật, liên kết Google). Dùng chung một thanh tab và bố cục phẳng không card | Đăng nhập |
| `/account/link` | Hoàn tất liên kết Google | Đăng nhập |
| `/admin` (`users`, `sources`, `settings`) | Quản trị | Admin |
| `/login`, `/register`, `/auth/callback` | Xác thực | Công khai |

Thanh bên: nút ba gạch cạnh logo thu gọn thanh bên về chỉ còn icon (lựa chọn được nhớ). Menu tài khoản: bấm vào thẻ người dùng ở cuối thanh điều hướng (vẫn hiện tên và gói Free/Pro/Admin) mở menu gồm Lượt còn lại (số nhóm Facebook còn trong ngày, bấm để mở `/account/usage`), Hồ sơ (`/account/profile`), Cài đặt (`/account`), Trợ giúp và Đăng xuất. Hạn mức không còn hiện thường trực ở trang hay thanh bên.

Quy ước giao diện: hệ token màu và bo góc nằm trong `job-aggregator-ui/src/styles.scss`. Icon dùng bộ SVG nội bộ `shared/components/icon`. Hành động tìm và cào dùng icon kính lúp có tia lấp lánh. Cấu trúc code Angular xem [ARCHITECTURE.md](../job-aggregator-ui/ARCHITECTURE.md).

---

## 9. Tiêu chí nghiệm thu MVP

Danh sách kiểm tra còn mở nằm ở [Hiện trạng và lộ trình](status-and-roadmap.md). Một bản phát hành đạt khi toàn bộ mục trong phần "Trước khi phát hành MVP" của tài liệu đó được đánh dấu xong trên môi trường đích.

---

## 10. Thuật ngữ

| Thuật ngữ | Nghĩa |
| :--- | :--- |
| Lượt cào (`ScrapeRun`) | Một yêu cầu cào từ lúc tiếp nhận đến khi chốt trạng thái. |
| Dữ liệu gốc (raw) | Bài lấy về từ nguồn trước khi AI xử lý, lưu ở S3 hoặc đĩa. |
| Suất nhóm | Một trong số nhóm Facebook khác nhau mà gói cho phép dùng mỗi ngày. |
| Pro còn hạn | Người dùng có gói Pro và ngày hết hạn chưa qua. |
| Nguồn | Nền tảng cung cấp tin: `vieclam24h` hoặc `facebook`. |
