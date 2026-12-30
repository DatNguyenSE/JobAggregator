# Đặc tả tổng quát: GomViec (JobAggregatorMVP)

| Mục | Giá trị |
| :--- | :--- |
| Phiên bản tài liệu | 1.0 |
| Cập nhật | 08/12/2026 |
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
| Free | Có | Không | Có | Không |
| Pro còn hạn | Có | Có, theo hạn mức | Có | Không |
| Pro hết hạn | Có | Không | Có | Không |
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
| SCRAPE-01 | Chỉ Pro còn hạn hoặc Admin được tạo lượt cào và **Xử lý lại** (RUN-05). Free, Pro đã hết hạn và tài khoản không còn hoạt động bị từ chối (`403 scrape_access_denied`). Khi admin tạm tắt cào (ADMIN-03), cả hai việc đều bị từ chối với tài khoản không phải admin. |
| SCRAPE-02 | **Facebook:** nhóm là bắt buộc, nhận URL `https://www.facebook.com/groups/<id>`, URL `https://www.facebook.com/groups/<tên>` hoặc chỉ id số. Số yêu cầu là số tin phù hợp (xem SCRAPE-05). Có hai chế độ. **Quét bảng tin** (để trống ngành nghề): chọn thứ tự bài Mới nhất (mặc định), Nổi bật hoặc Hoạt động gần đây. Chỉ khi chọn Mới nhất mới có số ngày (mặc định 20, từ 1 đến 90), và Apify tự lọc bài theo ngày. **Tìm theo từ khóa** (có ngành nghề): tìm trong nhóm, thứ tự cố định "Theo từ khóa", không lọc ngày. Dữ liệu lấy qua Apify, AI phân loại bài tuyển dụng và trích xuất trường. |
| SCRAPE-03 | **Vieclam24h:** nhập từ khóa bắt buộc cùng tiêu chí lọc. Hệ thống đọc dữ liệu có cấu trúc từ trang nguồn, không dùng bước AI phân loại bài tự do. |
| SCRAPE-04 | Hai nguồn ghi vào cùng bảng `JobPosts`. Bài trùng được cập nhật, không nhân bản. |
| SCRAPE-05 | Số yêu cầu N là số **tin phù hợp**: tin mới, tin cập nhật hoặc tin đã lưu mà lần đọc này gặp lại, chưa hết hạn, khớp từ khóa và khớp bộ lọc kinh nghiệm, cấp bậc. Hệ thống đọc dư tối đa gấp ba lần N (hệ số `SCRAPE_READ_MULTIPLIER`, tối đa 500 bài) trong một lần gọi nguồn, xét bài tuần tự và dừng gọi Bedrock ngay khi đủ N. Không có vòng lặp nhiều đợt. Hết bài hoặc hết thời gian mà chưa đủ N thì lượt kết thúc kèm lý do dừng (`Stop_Reason`). Với Vieclam24h, hệ thống đọc tối đa 5 trang cho đến khi đủ N. Bài lỗi sau khi đã đủ N bị bỏ qua, không có nút Xử lý lại. |
| SCRAPE-06 | Gửi lại cùng `Idempotency-Key` trả về lượt đã tạo, không tạo lượt mới. |
| SCRAPE-07 | Mỗi tài khoản chỉ có một lượt đang chạy tại một thời điểm, bất kể nguồn hay nhóm. Tạo lượt mới hoặc xử lý lại trong lúc còn lượt `pending`, `scraping` hoặc `processing` bị từ chối (`409 scrape_conflict`). Khi tạo lượt mới, lượt kẹt quá 20 phút được đóng thành `failed` trước khi kiểm tra. |
| SCRAPE-08 | Logo công ty (`JobPosts.EmployerLogoUrl`, chỉ nhận URL HTTPS tối đa 500 ký tự). Vieclam24h: lấy từ `employer_info.logo` của nguồn. Facebook: chỉ dùng lại logo đã lưu của công ty có **tên trùng hoàn toàn** (không phân biệt hoa thường), không tìm kiếm hay đoán. Không có logo thì giao diện in tên công ty (bỏ các từ loại hình đứng đầu như "Công Ty TNHH") trên nền màu cố định theo tên. Logo tải lỗi cũng quay về ô tên này. |
| SCRAPE-09 | Tin tuyển dụng thật nhưng ngoài tiêu chí của lượt (hết hạn, sai từ khóa, sai kinh nghiệm hoặc cấp bậc) vẫn được lưu vào `JobPosts`, không liên kết `UserScrapedJobs` với người yêu cầu và không tính vào N. Lần cào sau gặp lại bài đó thì không gọi lại Bedrock, chỉ so lại tiêu chí. Khi lượt kết thúc, giao diện cho biết số tin này và gợi ý tìm trong kho. |
| SCRAPE-10 | Bài Facebook mà Bedrock xử lý thành công và kết luận không phải tin tuyển dụng được ghi vào `NonJobVerdicts` (khóa theo nền tảng, mã bài, mã băm nội dung) trong 30 ngày. Lần cào sau gặp lại bài cùng nội dung thì bỏ qua Bedrock. Bài lỗi Bedrock, lỗi đọc ảnh hoặc bài là tin tuyển dụng ngoài tiêu chí không được ghi. Đổi phiên bản trích xuất làm các kết luận cũ hết hiệu lực. |
| SCRAPE-11 | Tuổi tối đa của bài (`Max_Post_Age`) do admin đặt (ADMIN-07, mặc định 90 ngày). Bài Facebook đăng trước mốc này bị bỏ qua trước Bedrock ở cả hai chế độ, không được lưu và không tính vào N. Mốc được cố định lúc tiếp nhận lượt và dùng lại khi xử lý lại. |
| SCRAPE-12 | Bộ lọc **kinh nghiệm theo năm** (`NoExperience`, `UnderOneYear`, `OneToTwoYears`, `ThreeToFiveYears`, `OverFiveYears`) và **cấp bậc** (`Intern`, `Fresher`, `Junior`, `Middle`, `Senior`, `Lead`) độc lập nhau, lưu ở `JobPosts.ExperienceLevel` và `SeniorityLevel`. Mặc định để trống (không lọc). Hai cách áp dụng khác nhau: **khi cào**, tin không ghi mức đó vẫn được giữ để không bỏ sót bài chưa nêu rõ; **khi duyệt kho** (trang chủ), chỉ hiện tin biết chắc thuộc mức đã chọn, nên tin không ghi mức bị ẩn và trang chủ nói rõ điều đó khi kết quả trống. Tin Vieclam24h lưu trước tính năng này không có `ExperienceLevel` nên khi duyệt kho được đọc mức từ chữ trong `Experience` ("Chưa có kinh nghiệm", "Dưới 1 năm", "1 năm" đến "5 năm"); Facebook thì không, vì chữ tự do. Tin lưu trước tính năng này có hai trường rỗng. |

### 3.4 Hạn mức (QUOTA)
Giá trị mặc định lấy từ `PlanPolicy` của gói Pro. Admin sửa được.

| Mã | Yêu cầu |
| :--- | :--- |
| QUOTA-01 | Pro: tối đa **4 nhóm Facebook khác nhau mỗi ngày**, tối đa **20 tin phù hợp mỗi lượt** (giới hạn này áp cho N, không phải số bài đọc; hệ thống đọc tối đa khoảng 60 bài nguồn cho một lượt 20 tin), và tối đa **100 tin Facebook, 300 tin Vieclam24h mỗi ngày** (QUOTA-07). Admin: giới hạn tin phù hợp mỗi lượt cao hơn (500 trên giao diện), không có hạn mức ngày. |
| QUOTA-02 | Ngày tính theo giờ Việt Nam. Hạn mức đặt lại lúc 00:00 (UTC+7). |
| QUOTA-03 | Cào lại nhóm đã tính trong ngày dùng chung suất nhóm, không trừ thêm. |
| QUOTA-04 | Vieclam24h chịu trần tin phù hợp mỗi lượt và trần tin mỗi ngày (QUOTA-07), và không chiếm suất nhóm Facebook. |
| QUOTA-05 | Suất nhóm được ghi khi tiếp nhận lượt, trước khi gọi Apify. Lượt lỗi trước khi đọc được gì từ nguồn (chưa lưu dữ liệu gốc, chưa đọc bài nào) được trả lại suất: khi bắt đầu lượt tiếp theo, suất của nhóm mà mọi lượt trong ngày đều như vậy được giải phóng. Lượt lỗi sau khi đã đọc dữ liệu vẫn giữ suất. |
| QUOTA-07 | Mỗi ngày, tổng N của các lượt một tài khoản tạo cho từng nguồn không vượt hạn mức của gói (`PlanPolicy.FacebookJobsPerDay`, `Vieclam24hJobsPerDay`; Pro mặc định 100 và 300). Lượt đang chạy được tính; lượt lỗi trước khi đọc được gì không tính (như QUOTA-05); xử lý lại không tính vì không tạo lượt mới. Lượt làm vượt hạn mức bị từ chối với `403` và thông báo số tin còn lại. Admin sửa hai hạn mức ở trang quản trị; trang cào hiện số tin còn lại hôm nay của nguồn đang chọn (`limits` trong `GET /api/me`). |
| QUOTA-06 | Trang `/account/usage` cho biết số nhóm còn lại hôm nay, thời điểm làm mới và các giới hạn của gói. Trang `/account/usage/history` liệt kê các lượt cào của chính người dùng theo ngày giờ Việt Nam (7, 30 hoặc 90 ngày): lúc nào, nhóm hoặc từ khóa nào, số tin phù hợp trên số yêu cầu (ví dụ 7/10), lý do dừng, bao nhiêu tin mới và cập nhật, trạng thái, và lượt đó có dùng một suất nhóm hay không. Dữ liệu từ `GET /api/jobs/usage?days=`. |

### 3.5 Tiến độ, lịch sử và xử lý lại (RUN)
| Mã | Yêu cầu |
| :--- | :--- |
| RUN-01 | Mỗi lượt có một mã (`ScrapeRun.Id`, cũng là `RunId` trong queue và `requestId` trong API). |
| RUN-02 | Trạng thái lượt: `pending` → `scraping` → `processing` → `complete`, `partial` hoặc `failed`. Lý do dừng (`Stop_Reason`) ghi ở `ScrapeRuns.StopReason`. Hết thời gian xử lý (`SCRAPE_PROCESS_BUDGET_SECONDS`) khi chưa đủ N thì dừng với `time_limit_reached` và trạng thái `partial`, xử lý lại sẽ tiếp tục từ bài chưa xét. |
| RUN-03 | Angular hỏi trạng thái theo mã lượt qua `GET /api/jobs/search/{requestId}` (polling HTTP). |
| RUN-04 | Trang `/history` liệt kê lượt của chính người dùng, mới nhất trước, kèm số tin phù hợp trên số yêu cầu, số bài đã đọc, số tin mới, số tin cập nhật và lý do dừng: `target_reached` (đủ N), `source_exhausted` (hết bài), `read_cap_reached` (chạm trần đọc), `time_limit_reached` (hết thời gian xử lý), `failed`. Trong lúc xử lý, `GET /api/jobs/search/{requestId}` trả tiến độ và phân loại bài bị loại. |
| RUN-05 | Lượt `failed` hoặc `partial` còn dữ liệu gốc (`RawDataKey`), tạo chưa quá 30 ngày và chưa được xử lý lại quá 3 lần (`ScrapeRuns.RetryCount`) được **Xử lý lại**, với cùng điều kiện gói như tạo lượt (SCRAPE-01). Việc này đọc lại dữ liệu gốc đã lưu, không gọi Apify lần nữa, nhưng gọi lại Bedrock cho các bài chưa có kết quả cuối. Lần xử lý lại mà queue không nhận thì không bị tính. Việc tự xử lý tiếp khi hết thời gian (RUN-02) không tính vào 3 lần này. Dữ liệu gốc tự xóa sau 30 ngày (lifecycle của `RawDataBucket`), nên lượt cũ hơn, lượt `complete` và lượt đã xử lý lại 3 lần không có nút này. |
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
| PROFILE-01 | Mỗi tài khoản có tối đa một `UserProfile`: nhiều nghề mong muốn (chọn từ danh mục ngành, lưu vào `DesiredJobTitle` nối bằng "; "), kỹ năng, tỉnh/thành (quận/huyện là tùy chọn), ca làm, khoảng lương. Không còn trường kinh nghiệm và không có trường bắt buộc. |
| PROFILE-02 | `GET /api/account/profile` đọc hồ sơ của chính mình. `PUT` lưu hồ sơ cho mọi tài khoản đang hoạt động (Free và Pro). "Lọc theo hồ sơ" ở trang chủ dùng cho mọi tài khoản: người dùng bật/tắt từng tham số (nghề: khớp bất kỳ; kỹ năng: khớp bất kỳ cụm; khu vực; ca làm: chỉ loại tin ghi rõ giờ/ngày không hợp; lương: so khoảng cùng kỳ, không đọc được thì giữ tin). Việc cào nền theo hồ sơ dành riêng cho Pro (chưa làm, xem `.kiro/specs/profile-background-scrape/tasks.md`). |
| PROFILE-03 | Backend khởi tạo hồ sơ rỗng khi `GET /api/me` nếu chưa có. |
| PROFILE-04 | Dữ liệu không hợp lệ bị chặn ở API. |
| PROFILE-05 | Hồ sơ có thêm `FullName` (họ tên khi ứng tuyển, tối đa 100 ký tự, một dòng, không có `{ } < >`), nhập ở tab "Ứng tuyển qua email" và lưu bằng `PUT /api/account/profile/full-name`. Trống thì dùng tên hiển thị của tài khoản. `PUT /api/account/profile` không gửi `fullName` thì giữ tên đã lưu; chuỗi rỗng là xóa. |

### 3.7b Trạng thái ứng tuyển và ứng tuyển qua email (APPLY)
| Mã | Yêu cầu |
| :--- | :--- |
| APPLY-01 | Mỗi tài khoản tự đánh dấu một tin là **đã ứng tuyển** (`applied`) hoặc **đã từ chối** (`rejected`), bấm lại để bỏ. Dấu là riêng tư (`UserJobStatuses`). `PUT /api/jobs/{id}/status` với `{ "status": "applied" \| "rejected" \| null }`. Nút ở thẻ tin (trang cào) và trang chi tiết; thẻ ở trang chủ hiện nhãn. |
| APPLY-02 | Mọi API đọc tin (`/jobs/search*`, `/jobs/{id}`, `/jobs/search/{requestId}`) trả `userStatus` của chính người gọi. Bộ lọc `userStatuses` (`none`, `applied`, `rejected`) chạy trong SQL trước khi phân trang. Trang chủ có bộ lọc "Trạng thái" (Ẩn tin đã từ chối, Chưa đánh dấu, Đã ứng tuyển, Đã từ chối). Tin đã từ chối vẫn hiện nhưng làm mờ. |
| APPLY-03 | Bài Facebook được trích thêm `ContactEmail`, `ApplySubject` và `ApplyNote`. Email chỉ được lưu khi có trong chữ của bài (hoặc đọc từ ảnh khi chữ không có email); email AI tự nghĩ ra bị bỏ. Tiêu đề lưu chỗ trống dạng `{{ho_ten}}` và `{{vi_tri}}`, ví dụ `[D&J - Họ và tên]` thành `[D&J - {{ho_ten}}]`. Số Zalo là số điện thoại (`ContactPhone`); giao diện có nút gọi và nút Zalo (`https://zalo.me/<số>`). Dữ liệu cũ chỉ được bổ sung khi chính bài đó được cào lại (`ExtractionVersion` = `facebook-v5-apply-contact`). |
| APPLY-04 | Tab "Ứng tuyển qua email" của trang hồ sơ (`/profile?tab=apply`, `/apply-settings` chuyển hướng về đây): thanh "Sẵn sàng ứng tuyển" (họ tên, CV, thư giới thiệu, Gmail), họ tên khi ứng tuyển (`PUT /api/account/profile/full-name`, chỉ đổi tên), một CV PDF tối đa 5 MB (tải thẳng lên S3 bằng URL ký sẵn 10 phút, server kiểm tra kích thước và chữ ký `%PDF-`, tệp hỏng bị xóa), một mẫu thư (tối đa 5000 ký tự, chỗ trống `{{ho_ten}}`, `{{ten_cong_ty}}`, `{{vi_tri}}`) và kết nối Gmail. |
| APPLY-05 | Kết nối Gmail dùng OAuth của Google với quyền `openid email gmail.send` (chỉ gửi, không đọc thư), PKCE và `state` dùng một lần trong 10 phút. Người dùng cấp quyền một lần; server giữ refresh token đã mã hóa bằng KMS (encryption context theo tài khoản). Google từ chối token thì kết nối chuyển sang "cần kết nối lại". Ngắt kết nối thu hồi token tại Google. |
| APPLY-06 | Tin có `ContactEmail` có nút "Ứng tuyển bằng email". Cửa sổ soạn thư giống Gmail (Từ, Đến, Tiêu đề, nội dung, CV đính kèm) mở sẵn nội dung từ bài và mẫu thư; mọi ô sửa được. Chỉ gửi khi người dùng bấm Gửi (hoặc Ctrl+Enter). Server kiểm tra lại: một người nhận, tiêu đề một dòng tối đa 300 ký tự, không còn chỗ trống chưa điền, tối đa 20 thư mỗi ngày (giờ Việt Nam). Gửi xong ghi `ApplicationEmails` và đánh dấu tin `applied`. |
| APPLY-07 | Không ghi nội dung thư, token hay địa chỉ người nhận vào log. Refresh token không bao giờ trả về trình duyệt. |

### 3.8 Quản trị (ADMIN)
| Mã | Yêu cầu |
| :--- | :--- |
| ADMIN-01 | Xem danh sách người dùng có phân trang. |
| ADMIN-02 | Cấp hoặc thu hồi Pro, đặt ngày hết hạn (`PUT /api/admin/users/{id}/subscription`). |
| ADMIN-03 | Sửa chính sách gói Pro: số nhóm mỗi ngày, bài mỗi lượt, bật/tắt cào (`PUT /api/admin/policies/pro`, trường `scrapingEnabled`; không gửi trường này thì giữ nguyên). Khi tắt cào, tài khoản Pro không tạo được lượt mới (`403 scrape_access_denied`) và `GET /api/me` trả `canScrape: false`; Admin vẫn cào được, tin đã lưu vẫn tìm được. |
| ADMIN-04 | Khóa và mở khóa tài khoản kèm lý do, đồng bộ với Cognito (`AdminDisableUser`, `AdminEnableUser`). Có thử lại đồng bộ khi lỗi. |
| ADMIN-05 | Admin không tự khóa chính mình (`self_account`) và không khóa Admin khác (`protected_admin`). |
| ADMIN-06 | Mọi thao tác thay đổi tài khoản ghi vào `AdminAudit`. |
| ADMIN-07 | Cấu hình danh mục: số ngày hết hạn mặc định của tin, từ 1 đến 365, mặc định 30, và tuổi tối đa của bài Facebook (`MaxPostAgeDays`, SCRAPE-11) từ 1 đến 365, mặc định 90, đặt cạnh số ngày hết hạn, kèm nhãn giải thích (đặt thấp có thể bỏ sót tin còn hạn, đặt cao tốn chi phí cho bài cũ). Đổi số ngày hết hạn mặc định thì hạn của các tin đang dùng hạn ước tính (`ExpiryIsEstimated`) được tính lại ngay, và phản hồi trả số tin đã tính lại (`recalculatedJobs`); tin có hạn do nguồn nêu rõ giữ nguyên. Đổi `MaxPostAgeDays` chỉ áp dụng cho các lượt cào bắt đầu sau đó (`/api/admin/settings/catalog`). |
| ADMIN-08 | Tab Tổng quan hiện số liệu toàn hệ thống từ `GET /api/admin/overview?days=N` (1 đến 90, mặc định 7): số tài khoản, số tài khoản có Pro còn hạn, số tài khoản bị khóa, kết quả các lượt cào bắt đầu trong kỳ (hoàn tất, một phần, lỗi, đang chạy) số tin lần đầu vào kho mỗi ngày theo nguồn, và chi phí của các lượt trong kỳ: tiền Apify (USD, theo `usageTotalUsd` Apify trả về) và số token Bedrock vào, ra (`ScrapeRuns.ApifyCostUsd`, `ModelInputTokens`, `ModelOutputTokens`; token cộng dồn qua mọi lần xử lý, kể cả xử lý lại). Ngày tính theo giờ Việt Nam. Đăng nhập Google đã liên kết không được tính là một tài khoản riêng, giống danh sách người dùng. |

Chi tiết hợp đồng khóa/mở khóa: [Admin account status API](architecture/admin-account-status-api.md).

---

## 4. Mô hình dữ liệu

| Bảng | Vai trò |
| :--- | :--- |
| `AppUsers` | Người dùng nội bộ, vai trò, trạng thái `Active`/`Suspended`. |
| `AccountIdentities`, `AccountLinkRequests` | Ánh xạ danh tính đăng nhập (Cognito, Google) về một tài khoản. Phiếu liên kết. |
| `IdentitySyncStates` | Trạng thái đồng bộ khóa/mở khóa với Cognito. |
| `UserSubscriptions` | Gói và ngày hết hạn của người dùng. |
| `PlanPolicies` | Chính sách theo gói: số nhóm mỗi ngày, tin phù hợp mỗi lượt, bật/tắt cào. |
| `CatalogSettings` | Cấu hình danh mục (một dòng duy nhất): số ngày hết hạn mặc định, `MaxPostAgeDays` (tuổi tối đa của bài Facebook). |
| `FacebookGroups` | Nhóm Facebook đã biết, URL chuẩn hóa, lần cào thành công gần nhất. |
| `FacebookGroupDailyUsages` | Số nhóm khác nhau mỗi người dùng đã dùng trong ngày. |
| `ScrapeRuns` | Một lượt cào: nguồn, nhóm, người yêu cầu, giới hạn (N), trạng thái, bộ đếm, `StopReason`, `ReadStatsJson` (thống kê đọc của Vieclam24h), `RawDataKey`. |
| `JobPosts` | Kho tin chung của mọi nguồn, gồm `ExperienceLevel` và `SeniorityLevel` (có thể rỗng) và cả tin ngoài tiêu chí (SCRAPE-09). |
| `NonJobVerdicts` | Bài Facebook đã được xác định không phải tin tuyển dụng, hạn 30 ngày (SCRAPE-10). |
| `UserScrapedJobs` | Liên kết người dùng với tin họ đã cào. |
| `UserProfiles` | Hồ sơ tìm việc, tối đa một dòng cho mỗi tài khoản. Có `FullName` dùng khi ứng tuyển. |
| `UserJobStatuses` | Dấu riêng của mỗi tài khoản trên một tin: `applied` hoặc `rejected` (APPLY-01). Xóa tin thì xóa dấu (CASCADE). |
| `UserCvs`, `UserApplyTemplates` | Một CV (khóa S3 `cvs/{tài khoản}/…`) và một mẫu thư cho mỗi tài khoản (APPLY-04). |
| `UserGmailConnections`, `GmailOAuthStates` | Quyền gửi Gmail (refresh token đã mã hóa, `NeedsReconnect`) và phiên kết nối đang chờ (APPLY-05). |
| `ApplicationEmails` | Thư ứng tuyển đã gửi (người nhận, tiêu đề, mã thư Gmail, trạng thái), dùng cho hạn 20 thư mỗi ngày. Xóa tin thì giữ bản ghi, `JobPostId` thành null. |
| `JobLocations`, `SearchKeywords` | Danh mục địa điểm và từ khóa phục vụ tìm kiếm. |
| `AdminAudits` | Nhật ký thao tác quản trị. |

Ràng buộc chính: mỗi tài khoản có tối đa một `UserProfile`. `ScrapeRuns` duy nhất theo cặp (chủ lượt, `IdempotencyKey`). `AccountIdentities` duy nhất theo cặp (tài khoản, nhà cung cấp).

---

## 5. Giao diện lập trình (REST)

Tiền tố `/api`. JSON camelCase, thời gian ISO 8601 UTC. Có Swagger ở môi trường Development.

| Nhóm | Điểm cuối | Quyền |
| :--- | :--- | :--- |
| Tài khoản | `GET /me` | Đăng nhập |
| | `GET /account/security`, `POST /account/link/start`, `POST /account/link/complete` | Đăng nhập |
| | `GET`, `PUT /account/profile`, `PUT /account/profile/full-name` | Đăng nhập |
| Cào | `POST /jobs/scrape/vieclam24h`, `POST /jobs/scrape/facebook` | Pro còn hạn |
| | `POST /jobs/scrape` (chọn nguồn qua `Sources`), `POST /jobs/scrape/{id}/retry` | Pro còn hạn (kiểm tra ở tầng dịch vụ) |
| Tìm kiếm | `POST /jobs/search/vieclam24h`, `POST /jobs/search/facebook`, `POST /jobs/search` | Đăng nhập |
| | `GET /jobs/facebook-groups` | Đăng nhập |
| | `GET /jobs/occupations` | Đăng nhập |
| | `GET /jobs/{id}` (chi tiết một tin) | Đăng nhập |
| Ứng tuyển | `PUT /jobs/{id}/status` | Đăng nhập (dấu của chính mình) |
| | `POST /jobs/{id}/apply/preview`, `POST /jobs/{id}/apply` | Đăng nhập |
| | `GET`, `PUT /account/apply-template` | Đăng nhập |
| | `GET /account/cv`, `POST /account/cv/upload-url`, `POST /account/cv` | Đăng nhập |
| | `GET /account/gmail`, `POST /account/gmail/connect`, `POST /account/gmail/disconnect` | Đăng nhập |
| | `GET /account/gmail/callback` (Google chuyển về, xác định tài khoản bằng `state`) | Công khai |
| Theo dõi | `GET /jobs/search/{requestId}` (trạng thái lượt) | Chủ lượt |
| | `GET /jobs/runs` (lịch sử) | Chủ lượt |
| | `GET /jobs/runs/stats` (thống kê lượt cào của tài khoản) | Chủ lượt |
| | `GET /jobs/usage` (lượt cào theo ngày, suất nhóm đã dùng) | Chủ lượt |
| | `GET /jobs/my-scraped-jobs` | Chủ tài khoản |
| Quản trị | `GET /admin/overview` (số liệu toàn hệ thống, ADMIN-08) | Admin |
| | `GET /admin/users`, `PUT /admin/users/{id}/status`, `POST /admin/users/{id}/status/retry-sync` | Admin |
| | `PUT /admin/users/{id}/subscription` | Admin |
| | `GET /admin/policies`, `PUT /admin/policies/pro` | Admin |
| | `GET`, `PUT /admin/settings/catalog` | Admin |

Lỗi nghiệp vụ có nội dung dùng chung một dạng: `{ "code": "...", "message": "..." }` (vài mã kèm thêm trường, ví dụ `missing`). `code` ổn định để client phân nhánh; `message` viết cho người dùng. Giao diện chỉ hiện `message` của các mã nó biết (`core/errors/app-error.ts`), mã khác dùng câu chung theo mã HTTP. Lỗi của từng trường trong form dùng dạng validation problem của ASP.NET (đối tượng `errors` theo tên trường). 401, 404 và 403 do thiếu quyền không có nội dung.

Mã lỗi nghiệp vụ thường gặp: `google_link_required` (409), `account_check_unavailable` (503), `account_suspended` (403), `self_account` (403), `protected_admin` (403), `linked_account` (409). Cào: `scrape_invalid` (400, tiêu chí sai), `scrape_access_denied` (403, gói hoặc hạn mức không cho phép), `scrape_conflict` (409, đang có lượt khác hoặc lượt không xử lý lại được). Quản trị: `validation_error` (400), `version_conflict` (409, dữ liệu đã đổi từ lúc đọc). Lỗi chưa lường trước: `internal_error` (500), không kèm chi tiết. Ứng tuyển qua email: `apply_not_ready` (409, kèm `missing`), `gmail_reconnect` (409), `apply_daily_limit` (429), `gmail_send_failed` (502), `apply_not_configured` (503).

---

## 6. Kiến trúc

### 6.1 Thành phần
| Lớp | Công nghệ | Thư mục |
| :--- | :--- | :--- |
| Giao diện | Angular 20 (standalone, signals) | `job-aggregator-ui/` |
| API | .NET 10 Minimal API, chạy trên Lambda hoặc Kestrel | `src/JobAggregator.Presentation/` |
| Nghiệp vụ | Dịch vụ, workflow cào, trích xuất AI | `src/JobAggregator.Application/` |
| Dữ liệu | EF Core 10, PostgreSQL | `src/JobAggregator.Infrastructure/` |
| Hạ tầng | AWS SAM: Cognito, API Gateway, SQS, Lambda, S3, RDS | `template.yaml` |
| Kiểm thử | Test tích hợp .NET, unit test Angular | `tests/`, `job-aggregator-ui/src/**/*.spec.ts` |

### 6.2 Luồng cào (tóm tắt)
```text
Người dùng → API (kiểm tra quyền, quota) → ScrapeRun `pending`
  → ScrapingQueue → DataFetcher (Apify / scraper) → lưu dữ liệu gốc (S3 hoặc đĩa)
  → AIProcessingQueue → AIProcessor (Bedrock Amazon Nova Lite, `apac.amazon.nova-lite-v1:0`) → JobPosts + UserScrapedJobs
  → Angular đọc tiến độ theo requestId
```
Biến môi trường điều khiển chi phí và thời gian của một lượt:

| Biến | Mặc định | Ý nghĩa |
| :--- | :--- | :--- |
| `SCRAPE_READ_MULTIPLIER` | 3 (từ 1 đến 5) | Hệ số nhân với N để ra số bài Facebook đọc tối đa, trần 500 bài. |
| `SCRAPE_PROCESS_BUDGET_SECONDS` | 780 (từ 30 đến 840) | Thời gian tối đa xét bài của một lượt, nhỏ hơn timeout 900 giây của AIProcessor. Hết giờ thì lượt dừng với `time_limit_reached`. |

Tìm kiếm và cào là hai thao tác riêng: tìm kiếm chỉ đọc PostgreSQL. Chi tiết từng bước: [Luồng cào Facebook](architecture/facebook-scrape-flow.md).

### 6.3 Hai chế độ vận hành
| Thành phần | Local (Development) | AWS (Production) |
| :--- | :--- | :--- |
| Xác thực | Cognito. Có thể bật token thử `Auth__EnableLocalDevTokens` cho kiểm thử API | Cognito JWT |
| Điều phối cào | `Task.Run` trực tiếp khi `SCRAPING_QUEUE_URL` rỗng | SQS và Lambda |
| Dữ liệu gốc | Thư mục `temp-storage/` khi `RAW_DATA_BUCKET` rỗng | S3 `RawDataBucket`; lỗi S3 làm lượt lỗi, không ghi tạm ra đĩa |
| Cơ sở dữ liệu | PostgreSQL local | Amazon RDS for PostgreSQL |
| Giao diện | `ng serve` cổng 4200 | S3 riêng tư + Amazon CloudFront |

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
| `/profile` | Hồ sơ tìm việc: trang riêng, có vòng tiến độ, thẻ nhóm theo mục (công việc, khu vực và ca làm, mức lương) và cột tóm tắt. Mọi tài khoản đều nhập và lưu được; nút "Lọc theo hồ sơ của tôi" mở trang chủ với bộ lọc hồ sơ cho mọi tài khoản. `/account/profile` chuyển hướng về đây | Đăng nhập |
| `/usage`, `/usage/history` | Lượt còn lại và lịch sử sử dụng. Hai trang dùng chung một khung (tiêu đề, huy hiệu gói và thanh chuyển tab). `/account/usage` và `/account/usage/history` chuyển hướng về đây | Đăng nhập |
| `/account` | Cài đặt (bảo mật, liên kết Google). Trang riêng, không còn thanh tab | Đăng nhập |
| `/account/link` | Hoàn tất liên kết Google | Đăng nhập |
| `/profile?tab=apply` | Tab "Ứng tuyển qua email" của hồ sơ: họ tên, CV, thư giới thiệu, Gmail (APPLY-04, APPLY-05). `/apply-settings` chuyển hướng về đây | Đăng nhập |
| `/admin` (tổng quan), `/admin/users`, `/admin/sources`, `/admin/settings` | Quản trị. Tab tổng quan hiện số liệu toàn hệ thống (ADMIN-08) | Admin |
| `/login`, `/register`, `/auth/callback` | Xác thực | Công khai |

Form cào Facebook (`/scrape/facebook`), theo thứ tự: **Nhóm** (bắt buộc, URL `/groups/<id>`, URL `/groups/<tên>` hoặc id số), **Ngành nghề** (từ khóa, tùy chọn), **Sắp xếp**, **Đăng trong vòng (ngày)**, số tin phù hợp cần lấy, và hai nhóm chip **kinh nghiệm** và **cấp bậc** (mặc định không chọn, kèm lời nhắc lọc có thể bỏ sót tin). Khi ô ngành nghề trống, Sắp xếp có ba giá trị (Mới nhất mặc định, Nổi bật, Hoạt động gần đây) và ô số ngày (mặc định 20, 1 đến 90) chỉ hiện khi chọn Mới nhất. Khi có ngành nghề, Sắp xếp khóa ở "Theo từ khóa" và ô số ngày ẩn. Vieclam24h dùng lại hai nhóm chip kinh nghiệm và cấp bậc, và bộ lọc trang chủ cũng có chúng. Trong lúc xử lý, khu vực kết quả hiện tiến độ ("Đã tìm 6/10 tin phù hợp, đã xét 14/24 bài"). Khi kết thúc thiếu, nó hiện lý do dừng, phân loại bài bị loại và số tin ngoài tiêu chí đã lưu trong kho. Mọi nhãn hạn mức "bài mỗi lượt" đổi thành "tin phù hợp mỗi lượt" (tổng quan, gói thành viên, trang sử dụng, thanh bên, ô giới hạn của admin). `/history` và `/account/usage/history` hiện "số tin phù hợp/số yêu cầu" và lý do dừng. Trang admin `settings` có thêm ô "Tuổi tối đa của bài Facebook (ngày)" cạnh số ngày hết hạn mặc định.

Thanh bên: nút ba gạch cạnh logo thu gọn thanh bên về chỉ còn icon (lựa chọn được nhớ). Ảnh đại diện (ảnh Google nếu có, không thì chữ cái đầu) dùng chung ở thanh bên, thanh trên và trang hồ sơ; tài khoản Pro còn hạn có vòng xanh phát sáng quanh ảnh, tài khoản thường thì không. Menu tài khoản: bấm vào thẻ người dùng ở cuối thanh điều hướng (vẫn hiện tên và gói Free/Pro/Admin) mở menu gồm Lượt còn lại (số nhóm Facebook còn trong ngày, bấm để mở `/usage`), Hồ sơ (`/profile`), Cài đặt (`/account`), Trợ giúp và Đăng xuất. Hạn mức không còn hiện thường trực ở trang hay thanh bên.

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
