# Đặc tả yêu cầu phần mềm JobAggregatorMVP

**Ngày rà soát:** 20/11/2026 · **Mốc nguồn:** `ca28cd9` và các thay đổi đang có trong cây làm việc · **Trạng thái:** bản đề xuất nghiệm thu.

## 1. Tóm tắt và phạm vi

JobAggregatorMVP giúp người dùng tìm tin việc làm đã lưu từ Vieclam24h và các nhóm Facebook trên một ứng dụng. Người dùng đủ quyền có thể yêu cầu thu thập dữ liệu mới, theo dõi kết quả và xử lý lại dữ liệu gốc khi đủ điều kiện. Phạm vi quản trị gồm gói Free/Pro, chính sách thu thập và trạng thái tài khoản.

**Kết luận đối chiếu:** nghiệp vụ cốt lõi vẫn nhất quán với mục tiêu MVP. Hai chênh lệch có tác động lớn nhất nằm ở cấu hình phát hành. Angular đang trỏ vào API localhost và bật chế độ xác thực thử nghiệm, còn cấu hình build production trong repo chưa thay cấu hình này. Angular cũng đã gọi bốn tuyến API theo nguồn mà ASP.NET có nhưng SAM chưa khai báo. Nếu phát hành từ repo mà thiếu cấu hình bổ sung, UI có thể không đăng nhập, tìm kiếm hoặc tạo lượt được. Luồng khóa/mở còn thiếu khả năng phục hồi khi Cognito đồng bộ một phần. Bộ kiểm thử catalog, quota và lịch sử hiện bị chặn ở bước biên dịch.

**Ba quyết định cần chốt:** dùng polling làm kênh theo dõi chính của MVP hay yêu cầu WebSocket đã phân quyền, đưa trường hợp Google đã có Pro/lịch sử vào đợt nghiệm thu nào, và dùng sơ đồ AWS gốc làm thiết kế mục tiêu dài hạn hay cập nhật sơ đồ theo bản triển khai MVP.

| Phạm vi | Nội dung |
| --- | --- |
| Trong MVP | Đăng ký, đăng nhập và bảo mật tài khoản. Tìm dữ liệu đã lưu theo nguồn. Thu thập có chủ đích theo quyền. Theo dõi và retry có điều kiện. Quản trị gói, quota và khóa/mở. |
| Đã hoãn | Thanh toán, credit, cơ chế hoàn suất/quota bổ sung, outbox và phục hồi worker nâng cao, hợp nhất slug/ID nhóm, vector search/RAG. |
| Cần chốt | Phạm vi liên kết Google đã có dữ liệu, vai trò của WebSocket, nhu cầu cào theo lịch và OCR, quyền nghiệp vụ của Admin với lượt chạy của người khác. |

Nguồn nghiệp vụ gồm [README](../../README.md), [SRS tiếng Anh](JobAggregatorMVP.md) và [tài liệu tiến độ](../project-status.md). Nguồn thiết kế gồm [sơ đồ AWS gốc](JobAggregatorMVP.drawio.xml), [hợp đồng khóa/mở](../architecture/admin-status-contract.md), [luồng Facebook](../architecture/facebook-flow.md), [thiết lập Google OAuth](../architecture/google-oauth-setup.md) và [kiến trúc frontend](../../job-aggregator-ui/ARCHITECTURE.md). Tài liệu tiến độ là ghi nhận ngày 30/09/2026. Khi có khác biệt, phần hiện trạng trong đặc tả này dựa trên các điểm vào và code đang được đọc tại mốc trên. Kết quả thực thi local nêu ở mục 9.

**Thuật ngữ.** *Catalog* là tập tin việc làm đã chuẩn hóa và lưu để tìm kiếm. *Lượt thu thập* là một tác vụ có mã định danh, nguồn, tiêu chí, chủ sở hữu và trạng thái. *Retry xử lý* là đưa dữ liệu gốc của lượt cũ vào bước xử lý một lần nữa. *Quota nhóm* là số nhóm Facebook khác nhau được tính cho một tài khoản theo ngày Việt Nam. *Audit* là bản ghi thao tác quản trị, gồm tác nhân, đối tượng, lý do và thay đổi.

## 2. Vai trò và quyền

Bảng dưới mô tả cách các điểm vào đang thực thi quyền. Các ô cần quyết định nghiệp vụ được dẫn đến mục 8.

| Hành động | Khách | Free đang hoạt động | Pro còn hạn | Admin đang hoạt động | Tài khoản bị khóa |
| --- | --- | --- | --- | --- | --- |
| Đăng ký hoặc đăng nhập | Có | Có | Có | Có | Trạng thái Cognito phụ thuộc kết quả đồng bộ, API ứng dụng chặn hồ sơ bị khóa |
| Xem hồ sơ, tìm catalog và xem danh mục nhóm | Yêu cầu đăng nhập | Có | Có | Có | Bị chặn |
| Bắt đầu lượt mới | Yêu cầu đăng nhập | Bị chặn | Theo nguồn, policy, quota và lượt đang chạy | Bỏ qua kiểm tra gói/quota nhóm, vẫn áp dụng trần kỹ thuật và giới hạn lượt đang chạy | Bị chặn |
| Xem lịch sử | Yêu cầu đăng nhập | Lịch sử của mình | Lịch sử của mình | Lịch sử của mình | Bị chặn |
| Xem trạng thái và retry lượt đủ điều kiện | Yêu cầu đăng nhập | Lượt của mình, thiếu kiểm tra Pro ở retry | Lượt của mình | API cho phép theo ID, kể cả lượt của người khác | Bị chặn |
| Quản lý người dùng, gói và chính sách | Yêu cầu đăng nhập | Bị chặn | Bị chặn | Có, với kiểm tra theo thao tác | Bị chặn |

Bằng chứng quyền ở [Program.cs](../../JobAggregator.Presentation/Program.cs#L131), [middleware danh tính](../../JobAggregator.Presentation/Auth/AccountIdentityMiddleware.cs), [các kiểm tra lượt chạy](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L213) và [điểm vào Admin](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L19).

## 3. Yêu cầu chức năng

### Tài khoản và phiên

**FR-AUTH-01 · Đăng ký, đăng nhập và khôi phục mật khẩu.** Khách có thể đăng ký bằng email/mật khẩu, xác minh mã, đăng nhập hoặc khôi phục mật khẩu. Khi Google OAuth đã được cấu hình, khách có thể đăng nhập Google qua Cognito và quay về ứng dụng. UI hiển thị bước xác minh hoặc thử thách tương ứng, giữ người dùng ở phiên hợp lệ và thông báo khi mã sai, hết hạn hoặc callback thất bại. Dữ liệu xác thực thuộc Cognito. Bằng chứng ở [trang đăng nhập](../../job-aggregator-ui/src/app/features/auth/pages/login/login.ts), [Cognito SAM](../../template.yaml#L48) và [cấu hình Google](../architecture/google-oauth-setup.md).

- **Given** khách đã nhận mã xác minh, **When** nhập mã hợp lệ rồi đăng nhập, **Then** vào được khu vực có bảo vệ và đọc được hồ sơ ứng dụng. **When** mã sai hoặc hết hạn, **Then** UI hiển thị lỗi và chưa tạo phiên đăng nhập.

**FR-AUTH-02 · Khôi phục phiên, hồ sơ và MFA.** Với người dùng đã đăng nhập, frontend khôi phục phiên qua Amplify, gửi access token và đọc `/api/me` để hiển thị hồ sơ, quyền và thông tin gói. Người dùng đủ điều kiện có thể thiết lập TOTP, quét QR và xác nhận bằng mã. Backend xác thực access token và áp dụng quyền phía máy chủ. Phiên thiếu, hết hạn hoặc không hợp lệ phải quay về luồng đăng nhập khi cần. Hồ sơ bị khóa phải nhận lỗi có mã `account_suspended` qua các API được bảo vệ. Cấu hình xác thực mô phỏng chỉ dùng để phát triển local, theo chênh lệch D-14. Bằng chứng ở [dịch vụ xác thực](../../job-aggregator-ui/src/app/core/auth/services/auth.service.ts), [trang bảo mật](../../job-aggregator-ui/src/app/features/auth/pages/account-security/account-security.ts), [API hồ sơ](../../JobAggregator.Presentation/Auth/CurrentUserEndpoints.cs) và [JWT](../../JobAggregator.Presentation/Auth/CognitoAuthentication.cs).

- **Given** một phiên hợp lệ và MFA chưa bật, **When** người dùng tải lại và xác nhận QR bằng mã đúng, **Then** hồ sơ được khôi phục và cấu hình MFA được xác nhận. **Given** hồ sơ đã bị khóa, **When** gọi API được bảo vệ bằng token còn hạn, **Then** nhận lỗi `403 account_suspended`.

**FR-AUTH-03 · Liên kết Google với tài khoản email.** Luồng hiện hỗ trợ tài khoản email chính liên kết một danh tính Google đủ điều kiện. Người dùng xác thực lại bằng email/mật khẩu, bắt đầu yêu cầu, đăng nhập Google mới để chứng minh quyền sở hữu và hoàn tất trong hạn. Hệ thống lưu yêu cầu và ánh xạ danh tính. Đăng nhập sau đó qua Google đã liên kết sử dụng hồ sơ chính và giữ quyền theo hồ sơ, còn vai trò quản trị bị gỡ khi qua danh tính xã hội đã liên kết. Yêu cầu hết hạn, danh tính không phù hợp hoặc Google đã có Pro/dữ liệu riêng bị từ chối theo luồng hiện tại. Phạm vi mở rộng ở mục 8. Bằng chứng ở [bắt đầu và hoàn tất liên kết](../../JobAggregator.Presentation/Auth/AccountSecurityEndpoints.cs#L37) và [ánh xạ danh tính](../../JobAggregator.Presentation/Auth/AccountIdentityMiddleware.cs).

- **Given** email và Google đủ điều kiện, **When** hoàn thành xác thực cả hai phía, **Then** đăng nhập bằng từng cách cùng dẫn đến hồ sơ chính. **When** yêu cầu hết hạn hoặc Google có dữ liệu riêng theo điều kiện từ chối hiện tại, **Then** dữ liệu hai bên giữ nguyên và UI báo nguyên nhân. Kịch bản gửi lại xác nhận sau khi mất phản hồi thuộc mục 7.

### Tìm kiếm và thu thập

**FR-JOB-01 · Tìm Vieclam24h đã lưu.** Người dùng đã đăng nhập chọn nguồn Vieclam24h, nhập bộ lọc từ khóa, địa điểm hoặc loại công việc rồi xem kết quả theo trang. Truy vấn hiện dùng tiêu đề, vai trò và từ khóa từng lưu cùng tin. Lọc địa điểm hỗ trợ dữ liệu cũ và dùng cùng bản ghi địa chỉ khi có cả tỉnh lẫn quận trong dữ liệu có cấu trúc. Kết quả sắp theo ngày đăng giảm dần, tiếp theo là ID. Trang mặc định có 20 tin, backend giới hạn kích thước trang từ 1 đến 50. Kết quả có thể rỗng. Tìm kiếm chỉ đọc catalog. Bằng chứng ở [ReadAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L52) và [bộ lọc](../../JobAggregator.DataAccess/Repositories/JobSearchQuery.cs#L17).

- **Given** catalog có dữ liệu hai nguồn và người dùng Free, **When** tìm Vieclam24h với bộ lọc và chuyển trang, **Then** chỉ trả tin từ nguồn đã chọn theo bộ lọc, có `hasMore` phù hợp và giữ nguyên số lượt/quota.

**FR-JOB-02 · Tìm dữ liệu nhóm Facebook đã lưu.** Người dùng đã đăng nhập mở danh mục nhóm, chọn một nhóm và có thể nhập từ khóa. API tìm theo ID nhóm và bộ lọc chung đang có, trả kết quả phân trang. Danh mục nhóm có tên, URL, số tin và thông tin lần thu thập thành công nếu có. UI yêu cầu chọn nhóm khi tìm. Tìm theo trường nội dung bài hoặc công ty cần yêu cầu riêng nếu được kỳ vọng, vì DTO và truy vấn hiện mô tả khác nhau. Bằng chứng ở [danh mục và truy vấn](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L39), [FacebookSearchDto](../../JobAggregator.BusinessLogic/DTOs/FacebookSearchDto.cs) và [workspace](../../job-aggregator-ui/src/app/features/jobs/components/job-workspace/job-workspace.ts#L282).

- **Given** hai nhóm có tin tương tự, **When** chọn nhóm A và tìm một từ khóa khớp trường được hỗ trợ, **Then** chỉ thấy kết quả nhóm A và giữ nguyên quota. **When** chưa chọn nhóm, **Then** UI hướng dẫn chọn nhóm trước khi tìm.

**FR-COL-01 · Tiếp nhận lượt mới.** Người dùng Pro còn hạn, hoặc Admin theo cơ chế hiện tại, gửi đúng một nguồn và tiêu chí hợp lệ. Hệ thống tạo mã lượt và gắn chủ sở hữu, lưu tiêu chí, sau đó gửi tác vụ nền. Client dùng UUID `Idempotency-Key` ổn định khi gửi lại cùng yêu cầu sau lỗi mạng. Backend tìm lại lượt theo chủ sở hữu và khóa đó. Tuyến mới tự sinh UUID khi thiếu header, nên client muốn chống gửi lặp qua nhiều request phải tự cung cấp khóa ổn định. Một tài khoản có tối đa một lượt đang hoạt động. API trả `400` nếu tiêu chí sai, `403` nếu không đủ quyền, `409` nếu xung đột với lượt đang chạy, và hiện trả `200` cùng trạng thái khi tiếp nhận. Bằng chứng ở [các endpoint](../../JobAggregator.Presentation/Program.cs#L220), [StartAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L79) và [facade](../../job-aggregator-ui/src/app/features/jobs/services/job-workspace.facade.ts#L32).

- **Given** Pro hợp lệ và chưa có lượt đang chạy, **When** gửi yêu cầu hợp lệ rồi gửi lại với cùng khóa, **Then** cả hai phản hồi tham chiếu cùng một lượt và không phát sinh lượt thứ hai. **Given** Free, **When** gửi yêu cầu hợp lệ, **Then** bị từ chối và chưa tạo lượt mới.

**FR-COL-02 · Thu thập Vieclam24h.** Người dùng đủ quyền nhập từ khóa bắt buộc, có thể chọn tỉnh/quận, loại công việc và giới hạn tin. DataFetcher chọn scraper riêng. Dữ liệu JSON đã ở dạng `JobPostDto` được xử lý trực tiếp. Lượt Vieclam24h vẫn chịu giới hạn số tin mỗi lượt của Pro và giữ nguyên quota nhóm Facebook. Lỗi nguồn phải phản ánh trong trạng thái và thông báo của lượt. Bằng chứng ở [DTO thu thập](../../JobAggregator.BusinessLogic/DTOs/Vieclam24hScrapeDto.cs), [scraper](../../JobAggregator.BusinessLogic/Services/Scrapers/ViecLam24hScraper.cs), [DataFetcher](../../JobAggregator.BusinessLogic/Services/DataFetcherService.cs#L80) và [AI Processor](../../JobAggregator.BusinessLogic/Services/AiJobProcessorService.cs#L56).

- **Given** Pro hợp lệ và nguồn trả dữ liệu mẫu, **When** thu thập theo từ khóa và khu vực, **Then** tin đã xử lý có thể được tìm trong catalog và quota nhóm Facebook giữ nguyên. **When** thiếu từ khóa, **Then** API trả `400`.

**FR-COL-03 · Thu thập Facebook và áp dụng quota.** Người dùng chọn ID nhóm hoặc nhập URL nhóm hợp lệ, giới hạn số bài và tùy chọn nguồn được hỗ trợ. Backend chuẩn hóa URL, gắn nhóm, gọi Apify và lưu dữ liệu đầu vào. Mặc định dữ liệu seed đặt 4 nhóm khác nhau mỗi ngày Việt Nam và 20 bài mỗi lượt Pro. Nhóm đã dùng trong ngày không tốn thêm một suất nhóm. Nếu cấu hình khác, dùng policy hiện hành và trần kỹ thuật. `MaxJobs` là giới hạn đầu vào, số tin tuyển dụng hợp lệ có thể thấp hơn. `FacebookSearchYear` có trong DTO nhưng `StartAsync` gán `null` trước khi gọi scraper. Cần chốt có cung cấp lọc theo năm cho người dùng hay không. URL hoặc ngày sai định dạng báo lỗi, nguồn không truy cập được hoặc lỗi giữa chừng thể hiện qua trạng thái lượt. Bằng chứng ở [hạn mức seed](../../JobAggregator.DataAccess/Data/AppDbContext.cs#L57), [quy tắc tiếp nhận](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L125), [múi giờ quota](../../JobAggregator.BusinessLogic/Services/ProAccess.cs) và [đầu vào Apify](../../JobAggregator.BusinessLogic/Services/Scrapers/FacebookGroupScraper.cs#L80).

- **Given** Pro đã sử dụng bốn nhóm khác nhau hôm nay theo policy mặc định và không có lượt đang chạy, **When** yêu cầu nhóm thứ năm, **Then** API từ chối. **When** xử lý một nhóm đã dùng, **Then** không cộng thêm suất; sau 00:00 giờ Việt Nam tính theo ngày mới.

**FR-COL-04 · Chuẩn hóa và chống trùng.** Khi có dữ liệu gốc, worker nạp đối tượng từ kho lưu trữ, phân loại tin, chuẩn hóa trường dữ liệu rồi thêm mới hoặc cập nhật theo nguồn và ID ngoài. Với Facebook, Bedrock hỗ trợ trích xuất nội dung và ảnh phù hợp, worker theo dõi kết quả từng bài và dấu vết nội dung để tránh xử lý lặp. Tin bị loại vì không tuyển dụng được phân biệt với lỗi xử lý. Kết quả ghi số đã lấy, thêm mới, cập nhật, không đổi, bị loại và lỗi. Bằng chứng ở [AI Processor](../../JobAggregator.BusinessLogic/Services/AiJobProcessorService.cs#L197), [hàm kết thúc lượt](../../JobAggregator.BusinessLogic/Services/JobSearchService.cs) và [chỉ mục tin](../../JobAggregator.DataAccess/Data/AppDbContext.cs#L132).

- **Given** cùng một tin nguồn được trả lại nhiều lần, **When** worker xử lý các bản sao và một phiên bản mới hơn, **Then** catalog có một bản ghi theo định danh nguồn và hiển thị nội dung cập nhật theo quy tắc xử lý. **Given** một bài không phải tin tuyển dụng, **Then** tính vào số bị loại thay vì số lỗi.

### Theo dõi và phục hồi

**FR-RUN-01 · Xem trạng thái và lịch sử.** Người dùng đã đăng nhập truy vấn trạng thái theo mã lượt, xem lịch sử của mình theo trang 20 lượt và mở lại kết quả. Trạng thái chứa số liệu của lượt và danh sách tin theo tiêu chí từ catalog, danh sách này có thể gồm tin có từ trước. Angular dùng polling qua HTTP có xác thực, dừng khi lượt kết thúc hoặc khi không thể tiếp tục theo dõi. Admin có ngoại lệ xem trạng thái theo ID, còn danh sách lịch sử vẫn chỉ gồm lượt tự sở hữu. Bằng chứng ở [HistoryAsync và StatusAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs), [tracking API](../../JobAggregator.Presentation/Program.cs#L292) và [polling](../../job-aggregator-ui/src/app/features/jobs/services/job-workspace.facade.ts#L76).

- **Given** A có một lượt đang chạy, **When** A mở trạng thái và B là người dùng thường truy vấn cùng lượt, **Then** A thấy tiến độ còn B nhận `404`. **When** lượt kết thúc, **Then** UI dừng polling và lịch sử của A hiển thị kết quả.

**FR-RUN-02 · Retry xử lý dữ liệu đã lưu.** Chủ lượt hoặc Admin theo quyền hiện hành có thể retry lượt `partial` hoặc `failed` có `RawDataKey`, khi chủ lượt không có lượt khác đang chạy. Hệ thống giữ cùng mã lượt, chuyển về `processing` và tái sử dụng dữ liệu gốc, giữ nguyên quota và lượt thu thập nguồn. Với SQS, API gửi thẳng vào hàng đợi xử lý. Nhánh local gọi DataFetcher, nơi lượt đã có `RawDataKey` được chuyển sang xử lý lại dữ liệu đã lưu. Thiếu khóa dữ liệu gốc hay sai trạng thái báo xung đột. Quyền retry sau khi hạ gói cần chốt. Bằng chứng ở [RetryAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L213) và [nhánh dùng dữ liệu đã lưu](../../JobAggregator.BusinessLogic/Services/DataFetcherService.cs#L55).

- **Given** lượt lỗi có dữ liệu gốc và không có lượt khác, **When** chủ lượt retry, **Then** xử lý đúng dữ liệu đã lưu, giữ mã lượt, không gọi lại nguồn và cập nhật kết quả. **Given** lượt chưa có dữ liệu gốc, **When** yêu cầu retry, **Then** API báo xung đột và giữ trạng thái hiện tại.

### Quản trị

**FR-ADM-01 · Quản trị gói và policy.** Admin có thể xem danh sách người dùng và policy, cấp Pro có hạn, thu hồi về Free và thay đổi số nhóm Facebook/ngày hoặc số bài/lượt. Yêu cầu cập nhật phải có lý do và phiên bản hiện hành. Pro cần thời điểm hết hạn UTC trong tương lai. Giá trị không hợp lệ trả `400`. Phiên bản cũ trả `409` để tải lại trước khi sửa. Cập nhật thành công ghi audit. Bản SRS tiếng Anh có đề cập xem lại thao tác quản trị; repo đã có ghi audit cho mutation nhưng chưa thấy API/UI đọc audit trong phần Admin đã rà soát. Bằng chứng ở [PlanAdminEndpoints](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L111) và [giao diện Admin](../../job-aggregator-ui/src/app/features/admin/components/membership/membership.ts).

- **Given** Admin có phiên bản hiện tại, **When** cấp Pro với hạn hợp lệ, **Then** hồ sơ phản ánh gói đã cấp và audit chứa lý do. **When** gửi phiên bản cũ, **Then** trả `409` và giữ giá trị mới nhất. Người dùng thường gọi cùng API nhận `403`.

**FR-ADM-02 · Khóa, mở và phục hồi đồng bộ.** Admin được phép sửa trạng thái đối tượng đủ điều kiện, phải nhập lý do và giữ nguyên gói/lịch sử. Theo hướng MVP trong tài liệu tiến độ, khóa có hiệu lực trong DB trước khi đồng bộ Cognito, mở chỉ có hiệu lực sau khi đồng bộ đủ danh tính. Thao tác thất bại hoặc chưa rõ kết quả phải được ghi nhận, có đường thử lại và không báo đồng bộ thành công sai thực tế. UI phải phản ánh thao tác khả dụng. Hợp đồng v1 mô tả giao thức đầy đủ hơn hướng MVP gọn, vì vậy trường và mã HTTP cụ thể cần chốt trước khi sửa. Hiện trạng chưa đạt yêu cầu theo mục 7. Nguồn ở [tiến độ](../project-status.md), [hợp đồng khóa/mở](../architecture/admin-status-contract.md) và [triển khai hiện tại](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L42).

- **Given** người dùng có hai danh tính và một token còn hạn, **When** Admin khóa rồi mô phỏng Cognito chỉ đồng bộ thành công một danh tính, **Then** API đã chặn hồ sơ, UI thông báo chưa đồng bộ xong, có thể thử đồng bộ lại và gói/lịch sử giữ nguyên. **When** mở khóa trong tình trạng đồng bộ chưa đủ, **Then** tài khoản chưa được mở. Thao tác tự khóa hoặc khóa Admin được bảo vệ phải bị từ chối.

## 4. Kiến trúc và luồng xử lý

### 4.1 Thiết kế AWS gốc

Sơ đồ rút gọn bên dưới thể hiện hai đường chính trong bản vẽ gốc. Bản gốc đặt User API, AI Processor và PostgreSQL trong subnet riêng, có đường qua VPC endpoint tới khu vực lưu trữ/trích xuất và một vùng giám sát. [Sơ đồ draw.io](JobAggregatorMVP.drawio.xml) · [Mô tả thiết kế](JobAggregatorMVP.md#51-flow-in-the-supplied-aws-architecture)

```mermaid
flowchart LR
    U[Người dùng] --> A[Amplify Hosting và Angular]
    A --> G[API Gateway REST]
    C[Cognito] --> G
    G --> API[User API Lambda]
    API --> DB[(RDS PostgreSQL)]
    E[EventBridge] --> F[DataFetcher Lambda]
    F --> P[Apify]
    F --> S[(S3 dữ liệu gốc)]
    F --> Q[Hàng đợi xử lý SQS]
    Q --> W[AI Processor Lambda]
    Q --> D[DLQ]
    S --> W
    W --> X[Textract và Bedrock]
    W --> DB
```

### 4.2 Thiết kế xác minh từ code và SAM

Mũi tên nét đứt thể hiện đường gửi thông báo có trong backend. Angular đang theo dõi qua REST. Sơ đồ dùng PostgreSQL theo cấu hình để phản ánh những gì repo xác minh được. Hệ thống chạy local có nhánh gọi trực tiếp trong tiến trình nếu thiếu URL hàng đợi, và lớp lưu trữ có fallback sang file local. [SAM](../../template.yaml) · [Local development](../local-development.md) · [Kho dữ liệu gốc](../../JobAggregator.BusinessLogic/Services/S3StorageService.cs)

```mermaid
flowchart LR
    U[Người dùng] --> A[Angular và Amplify SDK]
    A --> C[Cognito]
    A --> G[API Gateway REST]
    G --> API[User API Lambda]
    API --> DB[(PostgreSQL theo cấu hình)]
    API --> Q1[Hàng đợi thu thập SQS]
    Q1 --> F[DataFetcher Lambda]
    Q1 --> D1[DLQ thu thập]
    F --> V[Vieclam24h]
    F --> P[Apify cho Facebook]
    F --> S[(S3 dữ liệu gốc)]
    F --> Q2[Hàng đợi xử lý SQS]
    Q2 --> W[AI Processor Lambda]
    Q2 --> D2[DLQ xử lý]
    S --> W
    W --> B[Bedrock khi cần]
    W --> DB
    W -.-> WS[API Gateway WebSocket]
```

### 4.3 Trình tự thu thập qua hàng đợi

```mermaid
sequenceDiagram
    actor U as Người dùng
    participant A as Angular
    participant API as User API
    participant DB as PostgreSQL
    participant Q as SQS thu thập
    participant F as DataFetcher
    participant S as Kho dữ liệu gốc
    participant W as SQS xử lý và AI Processor
    U->>A: Chọn nguồn và yêu cầu thu thập
    A->>API: Gửi tiêu chí và Idempotency-Key
    API->>DB: Kiểm tra quyền, quota và lưu lượt
    alt Yêu cầu hợp lệ và tạo lượt mới
        API->>Q: Gửi tác vụ theo mã lượt
        API-->>A: Trả mã lượt và trạng thái
        Q->>F: Giao tác vụ
        F->>DB: Nhận lượt đang pending
        F->>F: Lấy dữ liệu Vieclam24h hoặc Facebook qua Apify
        F->>S: Lưu đầu vào thu thập
        F->>DB: Ghi tham chiếu dữ liệu gốc
        F->>W: Gửi tham chiếu dữ liệu và mã lượt
        W->>S: Đọc lại dữ liệu gốc
        W->>DB: Chuẩn hóa, ghi catalog và kết quả lượt
        loop Khi còn theo dõi và lượt chưa kết thúc
            A->>API: Đọc trạng thái theo mã lượt
            API->>DB: Kiểm tra chủ lượt và đọc dữ liệu
            API-->>A: Trả trạng thái và catalog theo tiêu chí
        end
    else Lặp lại khóa đã tiếp nhận
        API-->>A: Trả thông tin lượt đã có
    else Sai tiêu chí, không đủ quyền hoặc xung đột
        API-->>A: Trả lỗi tương ứng
    end
```

Sơ đồ trình tự thể hiện đường giao tác vụ thành công. Lỗi đưa yêu cầu mới vào hàng đợi được ghi trạng thái `failed` sau khi đã lưu lượt. Hệ thống hiện lưu lượt/quota và gửi SQS ở hai bước riêng, nên cần kịch bản nghiệm thu khi giao hàng đợi thất bại. [Luồng tiếp nhận](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L154) · [Luồng xử lý](../../JobAggregator.Presentation/Functions.cs#L68)

### 4.4 Vòng đời lượt

```mermaid
stateDiagram-v2
    [*] --> pending
    pending --> scraping: DataFetcher nhận lượt
    pending --> failed: Lỗi gửi tác vụ hoặc hết hạn
    scraping --> processing: Lưu được dữ liệu gốc
    scraping --> failed: Lỗi nguồn hoặc hết hạn
    processing --> complete: Kết thúc không có lỗi xử lý
    processing --> partial: Có xử lý được và có lỗi
    processing --> failed: Lỗi toàn bộ hoặc hết hạn
    partial --> processing: Retry đủ điều kiện
    failed --> processing: Retry có dữ liệu gốc hoặc worker nhận lại tác vụ
```

`complete` có thể có 0 tin tuyển dụng. `partial` có kết quả xử lý từng phần theo bộ đếm, kể cả bài đã được phân loại là không tuyển dụng. Giới hạn 30 phút được kiểm tra khi có yêu cầu tạo lượt mới phù hợp, nên thời điểm chuyển trạng thái có thể muộn hơn. UI không nên diễn giải `complete` thành “có tin mới”. [FinishAsync](../../JobAggregator.BusinessLogic/Services/JobSearchService.cs) · [Kiểm tra lượt cũ](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L118)

## 5. Dữ liệu và hợp đồng giao tiếp

| Nhóm | Thực thể | Ràng buộc và ý nghĩa |
| --- | --- | --- |
| Tài khoản | `AppUser`, `AccountIdentity`, `AccountLinkRequest` | Hồ sơ có `CognitoSub` duy nhất. Ánh xạ danh tính trỏ về `AppUser`, có ràng buộc duy nhất theo hồ sơ và nhà cung cấp. Yêu cầu liên kết có hạn. |
| Gói, giới hạn và kiểm toán | `UserSubscription`, `PlanPolicy`, `UserFacebookGroup`, `AdminAudit` | Mỗi hồ sơ tối đa một subscription. Policy và subscription có version. Ghi nhận nhóm dùng theo tài khoản, nhóm và ngày. Audit có tác nhân, đối tượng, lý do và dữ liệu trước/sau. |
| Catalog | `JobPost`, `JobLocation`, `SearchKeyword`, `FacebookGroup` | Tin có khóa duy nhất theo nguồn và ID ngoài, có thể có nhiều địa chỉ. Nhóm được nhận diện qua URL chuẩn hóa và ID ngoài khi có. |
| Lượt thu thập | `JobSearchRequest` | Lưu nguồn, chủ lượt, tiêu chí, `IdempotencyKey`, trạng thái, tham chiếu raw, thời điểm và các bộ đếm. Chủ lượt và khóa chống lặp là một cặp duy nhất. |
| Kết nối | `WebSocketConnection` | Lưu ID kết nối để gửi thông báo. Luồng hiện tại chưa ánh xạ ID kết nối với chủ lượt. |

Bằng chứng ở [mô hình EF Core](../../JobAggregator.DataAccess/Data/AppDbContext.cs), [mô hình lượt](../../JobAggregator.DataAccess/Entities/JobSearchRequest.cs), [migration liên kết](../../JobAggregator.DataAccess/Migrations/20260920093000_AddAccountIdentityLinks.cs) và [xử lý kết nối](../../JobAggregator.Presentation/WebSocketFunctions.cs).

| API | Đầu vào chính | Kết quả và quyền |
| --- | --- | --- |
| `POST /api/jobs/search/vieclam24h` | Từ khóa, địa điểm, loại công việc và phân trang | Catalog Vieclam24h. Phiên hợp lệ. Tuyến ASP.NET có, SAM thiếu. |
| `POST /api/jobs/search/facebook` | ID nhóm, từ khóa và phân trang | Catalog theo nhóm. Phiên hợp lệ. Tuyến ASP.NET có, SAM thiếu. |
| `POST /api/jobs/scrape/vieclam24h` · `POST /api/jobs/scrape/facebook` | Tiêu chí theo nguồn, giới hạn, `Idempotency-Key` từ UI | Tạo lượt theo FR-COL-01 đến 03. Tuyến ASP.NET có, SAM thiếu. |
| `POST /api/jobs/search` · `POST /api/jobs/scrape` | DTO chung có đúng một nguồn | Các tuyến chung còn trong ASP.NET và SAM. Áp dụng cùng nghiệp vụ đọc hoặc tạo lượt tương ứng. |
| `GET /api/jobs/facebook-groups` · `GET /api/jobs/runs` | `page` | Danh mục nhóm hoặc lịch sử cá nhân theo trang. Phiên hợp lệ. |
| `GET /api/jobs/search/{requestId}` · `POST /api/jobs/scrape/{id}/retry` | Mã lượt | Trạng thái hoặc kết quả yêu cầu retry. Kiểm tra chủ lượt, có ngoại lệ Admin. |
| `GET /api/me` · `GET /api/account/security` | Access token | Hồ sơ, quyền, trạng thái gói và thông tin phục vụ luồng bảo mật. |
| `POST /api/account/link/start` · `POST /api/account/link/complete` | Bằng chứng xác thực, mã/yêu cầu liên kết theo bước | Bắt đầu hoặc hoàn tất liên kết danh tính. |
| `GET /api/admin/users` · `GET /api/admin/policies` | Trang danh sách người dùng khi cần | Danh sách và chính sách theo quyền Admin. |
| `PUT /api/admin/users/{id}/subscription` · `PUT /api/admin/policies/pro` · `PUT /api/admin/users/{id}/status` | Gói, chính sách hoặc trạng thái, lý do và phiên bản khi áp dụng | Chỉ Admin. Phiên bản dùng thực tế ở policy và subscription. Phục hồi đồng bộ trạng thái còn thiếu. |

Đối chiếu các điểm vào trong [REST API](../../JobAggregator.Presentation/Program.cs#L220), [account API](../../JobAggregator.Presentation/Auth/AccountSecurityEndpoints.cs), [Admin API](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs), [Angular JobService](../../job-aggregator-ui/src/app/features/jobs/services/job.service.ts#L35) và [các REST event trong SAM](../../template.yaml#L245).

## 6. Yêu cầu phi chức năng

| ID | Yêu cầu | Tiêu chí kiểm tra và phần cần chốt |
| --- | --- | --- |
| NFR-SEC-01 | REST xác thực access token, vai trò và chủ sở hữu ở máy chủ. Tài khoản bị khóa bị chặn kể cả khi token còn hạn. | Kiểm tra token sai loại/hết hạn, Free gọi Admin, B xem hoặc retry A. Kiểm tra CORS theo origin cấu hình cả ở nhánh lỗi khóa tài khoản. |
| NFR-SEC-02 | Khi bật kênh thông báo, xác minh danh tính kết nối và chỉ gửi sự kiện của lượt theo quyền. Bí mật OAuth và nguồn thu thập được cấp qua cấu hình an toàn. | Đối chiếu `$connect`, phạm vi người nhận và cấu hình thật trước khi nghiệm thu WebSocket. Cần chốt kênh chính của MVP. |
| NFR-REL-01 | Lặp thao tác do mất phản hồi hoặc giao lại thông điệp cần giữ nhất quán quota, trạng thái, dữ liệu và nhật ký. | Kiểm thử khóa gửi lặp, phát lại message, worker lỗi từng phần và retry từ raw. Cần chốt cách xử lý quota khi giao tác vụ thất bại. |
| NFR-REL-02 | Lỗi nguồn hoặc worker có thể tra bằng mã lượt. Phân biệt lỗi nghiệp vụ đã được worker ghi nhận với lỗi được SQS chuyển sang DLQ. | SAM đặt `maxReceiveCount: 3` cho hai hàng đợi. Kiểm thử riêng từng loại lỗi, xác định thời hạn lưu dữ liệu gốc và chính sách phục hồi DLQ. |
| NFR-PERF-01 | Tìm kiếm đọc catalog có phân trang. Thu thập và xử lý chạy nền để người dùng tiếp tục theo dõi mà không phải giữ một yêu cầu HTTP trong suốt lượt. | Đo riêng độ trễ tìm kiếm, tiếp nhận và xử lý mỗi nguồn với dữ liệu đại diện. Ngưỡng p95, khối lượng dữ liệu chuẩn và thời gian chờ mục tiêu cần chốt. |
| NFR-OBS-01 | Có thể lần từ thao tác UI sang trạng thái lượt và log worker. Thao tác quản trị tạo audit gắn với tác nhân và đối tượng. | Kiểm tra mã lượt, log lỗi nguồn, bộ đếm và audit. Ngưỡng cảnh báo DLQ, trạng thái treo và lưu giữ log cần chốt. |
| NFR-DATA-01 | Lưu tin nhất quán theo nguồn và định danh nguồn. Chỉ trả lỗi phù hợp cho người dùng, giới hạn dữ liệu vận hành lộ ra qua API. | Kiểm tra lặp tin, bản ghi cũ và lỗi Cognito. Cần chốt thời hạn lưu dữ liệu gốc, audit và quyền đọc dữ liệu vận hành. |

Nguồn kiểm tra ở [xác thực REST](../../JobAggregator.Presentation/Program.cs#L131), [SAM cho hàng đợi](../../template.yaml#L181), [SAM WebSocket](../../template.yaml#L413), [bộ xử lý lượt](../../JobAggregator.Presentation/Functions.cs#L68) và [audit quản trị](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L154).

## 7. Ma trận đối chiếu nghiệp vụ, thiết kế và hiện trạng

**P0** chặn một luồng chính khi phát hành theo cấu hình đã đọc. **P1** cần xử lý hoặc quyết định trước khi nghiệm thu tính năng liên quan. **P2** cần cập nhật đặc tả hoặc xác minh khi triển khai. Đây là mức ưu tiên đề xuất dựa trên tác động.

| ID và mức | Nghiệp vụ hoặc thiết kế dự kiến | Hiện trạng | Bằng chứng | Chênh lệch và tác động | Hướng xử lý |
| --- | --- | --- | --- | --- | --- |
| D-01 · P0 · FR-JOB-01/02, FR-COL-01 | UI gọi được tìm kiếm và thu thập cả hai nguồn qua API Gateway. | Angular chọn bốn tuyến theo nguồn. ASP.NET có đủ. SAM chỉ đăng ký tuyến chung cho hai thao tác. | [Angular JobService](../../job-aggregator-ui/src/app/features/jobs/services/job.service.ts#L35) · [REST](../../JobAggregator.Presentation/Program.cs#L220) · [SAM REST events](../../template.yaml#L245) | **Lệch tích hợp.** Build local vẫn đạt dù bản triển khai từ SAM có thể thiếu tuyến UI đang gọi. | Đồng bộ hợp đồng UI, REST và SAM. Ưu tiên bổ sung bốn route nếu giữ hợp đồng theo nguồn. Smoke test từ đúng origin UI, gồm preflight. |
| D-02 · P1 · FR-ADM-02 | Khóa có hiệu lực phía ứng dụng trước. Mở sau khi đồng bộ đủ. Lỗi từng phần có thể phục hồi. | Mutation cập nhật trong transaction, gọi Cognito cho từng danh tính rồi mới commit. Phản hồi thành công và danh sách dùng `Synced`/version cố định, chưa thấy luồng retry riêng. | [Mutation](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L42) · [Tiến độ](../project-status.md) · [Hợp đồng v1](../architecture/admin-status-contract.md) | **Lệch nghiệp vụ.** Một lần gọi Cognito thành công trước lỗi ở lần tiếp theo có thể làm Cognito khác DB. Admin thiếu trạng thái đáng tin cậy để phục hồi. | Chốt hợp đồng gọn, lưu trạng thái đồng bộ và audit thất bại. Kiểm thử hai danh tính, token còn hạn, UI action và tình huống kết quả Cognito chưa rõ. |
| D-03 · P1 khi mở công khai · FR-RUN-01, NFR-SEC-02 | Người dùng theo dõi lượt cá nhân; nếu bật push, chỉ người đủ quyền nhận thông báo. | UI polling REST. `$connect` khai báo `NONE`, handler ghi ID kết nối, nhánh broadcast hiện có lấy mọi ID. Nhánh Facebook trong AI Processor trả về trước đoạn broadcast này. | [Angular workspace](../../job-aggregator-ui/src/app/features/jobs/components/job-workspace/job-workspace.ts#L130) · [SAM ConnectRoute](../../template.yaml#L420) · [Handler](../../JobAggregator.Presentation/WebSocketFunctions.cs) · [Processor](../../JobAggregator.BusinessLogic/Services/AiJobProcessorService.cs#L162) | **Khác cách triển khai và thiếu kiểm soát kênh push.** Polling có thể đáp ứng theo dõi MVP. Khi đường gửi hoạt động, ID lượt có thể được phát ngoài phạm vi chủ lượt. | Chốt polling là kênh MVP hoặc triển khai xác thực và định tuyến thông báo theo chủ lượt rồi mới nghiệm thu WebSocket. |
| D-04 · P1 · FR-RUN-01/02 | SRS cũ xếp trạng thái/lịch sử/retry cho Pro và mô tả kiểm tra chủ sở hữu. | Lịch sử chỉ theo chủ lượt ở mọi vai trò. Retry kiểm tra phiên, chủ lượt và trạng thái nhưng không kiểm tra gói. Admin được đọc trạng thái và retry lượt của người khác theo ID. | [SRS cũ](JobAggregatorMVP.md#2-actors-and-functional-requirements) · [Catalog service](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L213) · [API tracking](../../JobAggregator.Presentation/Program.cs#L292) | **Cần chốt nghiệp vụ.** Người dùng hạ gói vẫn có thể gọi retry cho lượt của mình. Quyền hỗ trợ của Admin vượt phạm vi lịch sử cá nhân. | Quyết định riêng cho quyền đọc lịch sử, đọc trạng thái và retry. Sau đó đồng bộ guard, API, SRS và test. |
| D-05 · P1 · FR-AUTH-03 | Tiến độ ghi nhu cầu liên kết dựa trên Google đã có Pro/lịch sử, có bảo toàn dữ liệu. | Hỗ trợ Google đủ điều kiện đi vào hồ sơ email chính. Code từ chối trường hợp dữ liệu/gói theo điều kiện xung đột hiện hành. | [Tiến độ](../project-status.md) · [CompleteLink](../../JobAggregator.Presentation/Auth/AccountSecurityEndpoints.cs#L64) | **Phạm vi mở rộng chưa hoàn tất.** Người dùng đang dùng Google có thể chưa chuyển sang luồng mong muốn. | Chốt ưu tiên và cách xác định hồ sơ chính khi một hoặc cả hai bên có dữ liệu/gói. |
| D-06 · P1 · FR-AUTH-03, NFR-REL-01 | Gửi lại xác nhận sau khi mất phản hồi phải cho kết quả nhất quán, không gộp dữ liệu lần hai. | Một số kiểm tra xung đột chạy trước nhánh `CompletedBySub`. Khóa hồ sơ nguồn được lấy sau khi đọc điều kiện liên quan. | [CompleteLink](../../JobAggregator.Presentation/Auth/AccountSecurityEndpoints.cs#L64) | **Khoảng trống phục hồi.** Có nguy cơ báo xung đột dù thao tác đã hoàn tất, hoặc dùng kết quả kiểm tra cũ khi dữ liệu thay đổi đồng thời. | Kiểm thử gửi lại, hết hạn và cập nhật gói đồng thời. Đưa xác nhận thao tác cũ và kiểm tra nhất quán vào đúng phạm vi khóa. |
| D-07 · P1 · FR-COL-01/03, NFR-REL-01 | Quota và trạng thái lượt có hành vi rõ khi dịch vụ tiếp nhận gặp sự cố. | Commit DB và quota trước khi gửi SQS. Khi gửi báo lỗi, code ghi `failed`. Chưa thấy hoàn quota hoặc outbox trong luồng này. | [StartAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L154) · [Phần đã hoãn](../project-status.md) | **Cần chốt cách xử lý lỗi.** Một nhóm mới có thể đã dùng suất trong ngày dù lượt không xử lý được. Outbox và cơ chế hoàn suất đang hoãn. | Chốt quota tính tại tiếp nhận hay khi công việc thực sự được giao. Nghiệm thu và tài liệu hóa xử lý khi gặp lỗi. |
| D-08 · P1 · FR-JOB-01/02, FR-COL-03 | Bộ lọc UI/API phản ánh các trường và cách lọc thật. | DTO mô tả Facebook tìm trong nội dung và Vieclam24h theo chức danh/công ty. Truy vấn hiện lọc tiêu đề, vai trò hoặc từ khóa đã lưu. `FacebookSearchYear` bị xóa trong `StartAsync`. | [FacebookSearchDto](../../JobAggregator.BusinessLogic/DTOs/FacebookSearchDto.cs) · [Vieclam24hSearchDto](../../JobAggregator.BusinessLogic/DTOs/Vieclam24hSearchDto.cs) · [Truy vấn](../../JobAggregator.DataAccess/Repositories/JobSearchQuery.cs#L17) · [StartAsync](../../JobAggregator.BusinessLogic/Services/JobCatalogService.cs#L125) | **Lệch hợp đồng.** Người dùng có thể kỳ vọng tìm thấy tin qua trường hiện chưa được lọc hoặc tưởng lượt có áp dụng năm đã gửi. | Chốt trường cần tìm và tùy chọn năm. Sửa hành vi hoặc thu hẹp mô tả Swagger/API theo quyết định. |
| D-09 · P1 · FR-ADM-01 | Theo SRS tiếng Anh, Admin có thể xem lại thay đổi quản trị. | Có ghi audit cho các mutation đã đọc. Chưa thấy điểm vào UI/API để đọc audit. | [SRS cũ](JobAggregatorMVP.md#2-actors-and-functional-requirements) · [Admin endpoints](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs) | **Cần chốt phạm vi.** Có dấu vết trong DB, chưa chứng minh Admin xem được qua ứng dụng. | Xác nhận chỉ lưu audit cho vận hành hay cần màn hình truy vấn audit trong MVP. |
| D-10 · P2 · FR-COL-01/04 | Sơ đồ gốc biểu diễn EventBridge khởi chạy, một hàng đợi xử lý và vùng Textract/Bedrock. | SAM khai báo hai hàng đợi và hai DLQ. Luồng có chủ đích bắt đầu từ User API. Có Bedrock và nhánh Vieclam24h JSON trực tiếp. Chưa thấy EventBridge/Textract trong template này. | [Sơ đồ gốc](JobAggregatorMVP.drawio.xml) · [SAM](../../template.yaml#L181) · [Processor](../../JobAggregator.BusinessLogic/Services/AiJobProcessorService.cs#L56) | **Khác kiến trúc.** Hai hàng đợi vẫn đáp ứng thu thập do người dùng kích hoạt và cách ly các bước. Thu thập theo lịch hoặc OCR sẽ là yêu cầu riêng nếu nằm trong MVP. | Cập nhật sơ đồ triển khai MVP, giữ sơ đồ mục tiêu riêng nếu cần. Xác nhận có yêu cầu định kỳ/OCR trước khi đưa vào nghiệm thu. |
| D-11 · P2 · NFR-OBS-01 | Bản vẽ minh họa Amplify Hosting, RDS, subnet riêng, VPC endpoint và giám sát. | Angular dùng Amplify SDK. Template đang đọc chưa chứng minh phần hosting, VPC/endpoint, DB và alarm thực tế. Repo có chuỗi kết nối theo cấu hình và hướng dẫn triển khai. | [SAM](../../template.yaml) · [Hướng dẫn triển khai](../dev-to-prod.md) · [Sơ đồ gốc](JobAggregatorMVP.drawio.xml) | **Chưa đủ bằng chứng môi trường thật.** Build và kiểm tra repo không xác nhận topology, migration hay vùng giám sát đang chạy. | Đối chiếu stack, DB/migration, origin, hosting và giám sát khi có thông tin môi trường nghiệm thu. |
| D-12 · P1 · FR-JOB-01/02, FR-COL-01/03, FR-RUN-01/02 | Các luồng chính có bộ kiểm tra chạy được trên revision đang bàn giao. | `FacebookFlow.Checks` có bốn lỗi `CS7036` vì test dùng constructor cũ của `JobCatalogService`. | [CatalogChecks](../../tests/FacebookFlow.Checks/CatalogChecks.cs#L21) · [HistoryChecks](../../tests/FacebookFlow.Checks/HistoryChecks.cs#L37) · [ProChecks](../../tests/FacebookFlow.Checks/ProChecks.cs#L27) | **Khoảng trống nghiệm thu.** Chưa có kết quả chạy bộ kiểm tra Facebook, catalog, lịch sử và quota cho cây làm việc đã đọc. | Đồng bộ cách khởi tạo service trong test rồi chạy lại nhóm kiểm tra cần thiết. |
| D-13 · P1 · NFR-SEC-01, NFR-DATA-01 | Lỗi áp dụng CORS theo cấu hình, hiển thị thông điệp phù hợp cho người dùng. | Nhánh khóa tài khoản trong xử lý danh tính và kiểm tra trạng thái ghi `Access-Control-Allow-Origin` từ request. Mutation khóa/mở ghép chi tiết ngoại lệ Cognito vào phản hồi lỗi. | [Program.cs](../../JobAggregator.Presentation/Program.cs#L178) · [Middleware](../../JobAggregator.Presentation/Auth/AccountIdentityMiddleware.cs) · [Mutation](../../JobAggregator.Presentation/Auth/PlanAdminEndpoints.cs#L90) | **Lệch kiểm soát lỗi.** CORS ở nhánh khóa có thể khác chính sách chung, còn phản hồi đồng bộ có thể chứa chi tiết nội bộ. | Dùng chính sách CORS chung cho các nhánh lỗi, lưu chi tiết vào log có kiểm soát, kiểm tra riêng các ca tài khoản bị khóa. |
| D-14 · P0 · FR-AUTH-01/02, NFR-SEC-01 | Bản phát hành dùng API đúng môi trường và phiên Cognito thật. Xác thực mô phỏng chỉ dùng local. | `environment.ts` có API localhost và `devBypassAuth: true`. Cấu hình `production` không có `fileReplacements`. Backend có nhánh phát triển gán danh tính thử nghiệm và có thể mặc định vai trò Admin nếu thiếu xác thực. | [Môi trường Angular](../../job-aggregator-ui/src/environments/environment.ts#L1) · [Angular build](../../job-aggregator-ui/angular.json#L37) · [Backend Development](../../JobAggregator.Presentation/Program.cs#L78) | **Lệch cấu hình phát hành.** Build thành công vẫn có thể đóng gói endpoint và chế độ xác thực local. Kiểm thử không token ở backend Development cũng không đại diện cho production. | Tách và xác minh cấu hình build theo môi trường. Trong bản phát hành, kiểm tra API base URL, callback/logout, phiên Cognito và xác nhận phía backend đang chạy chế độ phù hợp. |

## 8. Thứ tự nghiệm thu và quyết định phạm vi

1. **Khôi phục đường chạy chính.** Xác minh cấu hình phát hành Angular/backend, đồng bộ tuyến theo nguồn và chạy lại bộ kiểm tra bị lỗi biên dịch. Nghiệm thu đăng nhập, tìm từ catalog và tạo lượt cho cả hai nguồn trước khi kết luận về hướng thiết kế. Liên quan D-01, D-12 và D-14.
2. **Chốt quyền và khả năng phục hồi.** Quyết định quyền retry khi Pro hết hạn, quyền Admin với lượt người khác, cách tính quota khi gửi hàng đợi thất bại, và bản hợp đồng khóa/mở gọn. Liên quan D-02, D-04 và D-07.
3. **Chốt phần mở rộng.** Xác nhận khi nào hỗ trợ Google đã có Pro/lịch sử, Admin có cần màn hình audit, trường tìm kiếm nào phải có và có cần lọc Facebook theo năm. Liên quan D-05, D-06, D-08 và D-09.
4. **Chốt kênh tiến độ và cập nhật sơ đồ.** Đề xuất dùng polling có xác thực để nghiệm thu MVP theo hành vi UI hiện tại, sau đó quyết định có đưa push vào phạm vi phát hành. Nếu EventBridge và Textract là định hướng tương lai, ghi rõ trong sơ đồ để người xem phân biệt với cấu hình đang triển khai. Liên quan D-03, D-10 và D-11.

## 9. Kịch bản nghiệm thu và kết quả kiểm tra

### Kịch bản ưu tiên

| ID | Yêu cầu | Given và When | Then |
| --- | --- | --- | --- |
| AT-01 | FR-JOB-01/02, FR-COL-01 | Với bản triển khai tạo từ SAM, dùng Angular tìm và tạo lượt cho từng nguồn từ origin đã cấu hình. | Bốn tuyến đến đúng API, preflight hoạt động, tìm trả catalog và thu thập hợp lệ trả mã lượt. |
| AT-02 | FR-AUTH-01/02, NFR-SEC-01 | Đăng ký, xác minh và đăng nhập. Tải lại phiên, bật TOTP. Thử token sai loại và người thường gọi Admin. | Luồng xác thực hợp lệ thành công. Token sai bị chặn. Admin API không cho người dùng thường thao tác. |
| AT-03 | FR-COL-01/03, NFR-REL-01 | Pro tạo lượt, gửi lại cùng khóa. Chạy hết hạn mức nhóm, thử nhóm đã dùng, nhóm thứ năm và thời điểm qua ngày Việt Nam. | Một mã lượt cho cùng khóa. Quota đúng theo nhóm và ngày. Free bị từ chối tạo lượt. |
| AT-04 | FR-COL-02/04, FR-RUN-01 | Chạy hai nguồn với fixture có tin trùng, bài bị loại và bài lỗi. Chuyển trang tìm kiếm sau khi worker hoàn tất. | Catalog không thêm bản sao, dữ liệu và bộ đếm phản ánh đúng từng loại kết quả, không kéo dữ liệu nguồn khi chỉ tìm. |
| AT-05 | FR-RUN-01/02, NFR-REL-02 | B thử xem và retry lượt của A. A thử retry lượt lỗi có raw, rồi lượt lỗi thiếu raw. Mô phỏng lỗi worker và kiểm tra redrive theo loại lỗi. | B bị từ chối. A tái sử dụng raw ở lượt đủ điều kiện. Lượt thiếu raw báo xung đột. Lỗi nghiệp vụ và lỗi chuyển DLQ có chẩn đoán tương ứng. |
| AT-06 | FR-ADM-01/02, NFR-SEC-01 | Admin cập nhật với version cũ. Sau đó khóa tài khoản có email và Google, giả lập Cognito lỗi một phần, thử API với token còn hạn rồi phục hồi. | Cập nhật cũ trả `409`. Lệnh khóa chặn tài khoản theo hợp đồng đã chốt, hiển thị trạng thái đồng bộ thật, phục hồi được và giữ gói/lịch sử. |
| AT-07 | FR-AUTH-03 | Hoàn tất liên kết hai danh tính đủ điều kiện. Thử xác nhận lại sau mất phản hồi, yêu cầu hết hạn và Google có dữ liệu riêng. | Danh tính hợp lệ dùng chung hồ sơ chính. Gửi lại có kết quả nhất quán. Yêu cầu hết hạn bị từ chối. Trường hợp có dữ liệu riêng theo quy tắc được chốt. |
| AT-08 | FR-RUN-01, NFR-SEC-02 | Mở UI khi lượt đang chạy. Nếu phát hành WebSocket, kiểm tra kết nối và quyền nhận thông báo với hai người dùng độc lập. | Polling dừng khi lượt kết thúc. Nếu có push, chỉ kết nối hợp lệ và được phép mới nhận sự kiện của lượt. |
| AT-09 | FR-AUTH-01/02, NFR-SEC-01 | Mở bản frontend phát hành, đăng nhập Cognito và đối chiếu API URL, callback/logout cùng môi trường backend. | Trình duyệt gọi API đúng môi trường và nhận hồ sơ từ phiên Cognito hợp lệ. API được bảo vệ từ chối yêu cầu ẩn danh trên cấu hình phát hành. |

### Kết quả kiểm tra tại thời điểm viết

| Kiểm tra | Kết quả quan sát |
| --- | --- |
| `dotnet build tests/Auth.Checks --no-restore -v normal -m:1 -nodeReuse:false` và `dotnet run --project tests/Auth.Checks --no-build` | Build thành công và **14 ca JWT, phân quyền và CORS đạt** trong chương trình kiểm tra local. Có cảnh báo `NU1603`, phiên bản `AWSSDK.CognitoIdentityProvider` được giải thành `3.7.401`. Bộ check dùng ứng dụng thử nghiệm và không gọi AWS hoặc DB. Kết quả này chưa bao phủ nhánh `account_suspended` của ứng dụng thật. |
| `dotnet build tests/FacebookFlow.Checks --no-restore -v minimal -m:1 -nodeReuse:false` | **Chưa biên dịch được.** Bốn lỗi `CS7036` tại `CatalogChecks.cs:21`, `HistoryChecks.cs:37`, `ProChecks.cs:27` và `ProChecks.cs:52`. Các test còn thiếu đối số `serviceProvider` khi tạo `JobCatalogService`. Vì chưa build được, không có kết quả chạy suite này. |
| `node node_modules/@angular/cli/bin/ng.js build --configuration development` trong `job-aggregator-ui` | **Build thành công.** Chưa chạy kiểm thử hành vi Angular trên trình duyệt. |
| `node node_modules/@angular/cli/bin/ng.js build --configuration production` và kiểm tra JavaScript đã đóng gói | **Build thành công.** Xác nhận gói production vẫn chứa `http://localhost:5233/api/` và `devBypassAuth:!0` (giá trị `true` sau khi rút gọn). Build cảnh báo vượt ngân sách kích thước ở bundle ban đầu và stylesheet workspace, cùng cảnh báo `qrcode` dùng CommonJS. |
| Kiểm tra AWS, DB đang chạy và nguồn thật | Chưa xác minh. Không thực hiện deploy, migration, đối chiếu stack hoặc chạy lượt Apify/nguồn thật. Các kịch bản ở bảng trên là tiêu chí nghiệm thu. |
