# Requirements Document

## Introduction

Tính năng này thay đổi luồng cào chủ động của GomViec để một lần bấm trả đủ N tin phù hợp, thay vì N bài đọc từ nguồn. Nó đảo quy tắc SCRAPE-05 trong `docs/SPEC.md` (hiện ghi số bài yêu cầu là số bài đọc và hệ thống không cào bù). Tính năng cũng thêm cửa sổ ngày cho nguồn Facebook và tiêu chí kinh nghiệm để user lọc kết quả.

Các quyết định đã chốt với chủ dự án:

- "Đủ N" tính N tin phù hợp, gồm tin mới, tin cập nhật và tin đã lưu mà lần đọc này gặp lại. Tin đã hết hạn không được tính.
- Chế độ bảng tin sắp xếp mới nhất nhận thêm số ngày tối đa. Apify tự lọc bài từ ngày hiện tại lùi lại đúng số ngày đó. Chế độ từ khóa không lọc ngày vì actor tìm kiếm của nhóm không hỗ trợ.
- Form cào Facebook được thiết kế lại: nhóm bắt buộc và nhận cả `/groups/<id>` lẫn `/groups/<tên>`. Để trống ngành nghề thì user chọn thứ tự bài (mới nhất, nổi bật, hoạt động gần đây). Nhập ngành nghề thì thứ tự bị khóa thành "Theo từ khóa".
- Hệ thống đọc dư một lần (mặc định 3 lần N) và dừng gọi Bedrock ngay khi đủ N. Không có vòng lặp nhiều đợt.
- Bài Bedrock kết luận không phải tin tuyển dụng được nhớ để lần cào sau không gọi lại Bedrock.
- Tin tuyển dụng thật nhưng ngoài tiêu chí của user vẫn được lưu vào kho, không liên kết với user và không tính vào N. Lần cào sau gặp lại bài đó thì không gọi lại Bedrock, và user tìm lại được chúng bằng bộ lọc khác trong kho mà không phải cào lại.
- Có hai tiêu chí lọc độc lập: mức kinh nghiệm theo năm và cấp bậc (intern, fresher, junior, middle, senior, lead). Bài nêu cả hai thì lưu cả hai, bài chỉ nêu một thì lưu một.

Các giả định chưa được chủ dự án xác nhận, cần xem lại khi review:

- Hệ số đọc dư mặc định là 3.
- Bài chưa xét khi đã đủ N không được xử lý tiếp (raw vẫn được giữ).
- Tin không nêu kinh nghiệm hoặc cấp bậc vẫn được giữ khi user lọc theo tiêu chí đó.
- Chưa thêm tiêu chí bằng cấp.
- Bài Facebook đăng quá Max_Post_Age (mặc định 90 ngày, admin chỉnh được) bị bỏ qua trước Bedrock ở cả hai chế độ, để không tốn tiền trích xuất bài quá cũ.
- Bộ lọc kinh nghiệm và cấp bậc mặc định để trống, kèm lời nhắc rằng lọc có thể bỏ sót bài.
- Bài lỗi sau khi lượt đã đủ N được bỏ qua, không có nút Xử lý lại.
- Trang lịch sử và trang sử dụng hiển thị số tin phù hợp và lý do dừng. Nhãn hạn mức "bài mỗi lượt" đổi thành "tin phù hợp mỗi lượt". Với gói Pro, tối đa 20 tin phù hợp tương ứng đọc tối đa 60 bài từ nguồn (20 nhân hệ số 3).
- Không có trần chi phí theo ngày cho mỗi user ở bản MVP. Chi phí mỗi lượt có thể tăng khoảng ba lần và cần theo dõi thực tế.
- 20 bài mỗi lượt của gói Pro nay là trần của N, không phải trần số bài đọc.
- Cửa sổ ngày mặc định 20 ngày, trong khoảng 1 đến 90 ngày.
- Tiến độ lưu thành các cột mới trên lượt cào (cần migration).

## Glossary

- **Scrape_System**: Phần mềm GomViec gồm giao diện Angular, API, DataFetcher và AIProcessor, thực hiện lượt cào chủ động.
- **Sort_Order**: Thứ tự đọc bài của chế độ bảng tin: `CHRONOLOGICAL` (mới nhất), `TOP_POSTS` (nổi bật) hoặc `RECENT_ACTIVITY` (hoạt động gần đây). Giá trị `CHRONOLOGICAL_LISTINGS` mà API đang nhận không được hiển thị trên form.
- **Group_Reference**: Giá trị user nhập để chỉ nhóm Facebook: URL dạng `https://www.facebook.com/groups/<id số>` hoặc `https://www.facebook.com/groups/<tên>`, hoặc chỉ một id số.
- **Scrape_Run**: Một lượt cào chủ động (`ScrapeRun`) từ lúc tiếp nhận đến khi chốt trạng thái.
- **Target_Count**: Số tin phù hợp user yêu cầu cho một Scrape_Run (ký hiệu N).
- **Matching_Job**: Tin thỏa đồng thời: chưa hết hạn, nằm trong Freshness_Window (với Facebook), khớp từ khóa, khớp Experience_Filter nếu có và khớp Seniority_Filter nếu có.
- **Freshness_Window**: Số ngày tối đa, tính lùi từ ngày hiện tại, mà một bài Facebook được phép cũ. Chỉ áp dụng cho Feed_Mode có Sort_Order `CHRONOLOGICAL`.
- **Read_Multiplier**: Hệ số nhân với Target_Count để ra Read_Cap. Mặc định 3.
- **Read_Cap**: Số bài tối đa Scrape_System được đọc từ nguồn Facebook trong một Scrape_Run, bằng Target_Count nhân Read_Multiplier, không vượt trần 500 bài của hệ thống.
- **Examined_Post**: Bài Facebook đã được đưa qua bước phân loại và trích xuất của Bedrock hoặc đã được xác định bằng Non_Job_Verdict.
- **Non_Job_Verdict**: Kết luận đã lưu rằng một bài Facebook không phải tin tuyển dụng, khóa theo nền tảng, mã bài và mã băm nội dung.
- **Extra_Job**: Tin tuyển dụng thật do Bedrock trích xuất từ một bài Facebook nhưng không phải Matching_Job của một lượt. Nó được lưu vào kho tin như mọi tin khác, nhưng không liên kết với user của lượt và không tính vào Target_Count.
- **Experience_Level**: Trường có cấu trúc của tin, nhận một trong các giá trị `NoExperience`, `UnderOneYear`, `OneToTwoYears`, `ThreeToFiveYears`, `OverFiveYears`, hoặc rỗng khi không xác định.
- **Experience_Filter**: Tập một hay nhiều Experience_Level user chọn khi tạo Scrape_Run hoặc tìm tin.
- **Seniority_Level**: Trường có cấu trúc của tin về cấp bậc, nhận một trong các giá trị `Intern`, `Fresher`, `Junior`, `Middle`, `Senior`, `Lead`, hoặc rỗng khi không xác định. Độc lập với Experience_Level.
- **Seniority_Filter**: Tập một hay nhiều Seniority_Level user chọn khi tạo Scrape_Run hoặc tìm tin.
- **Feed_Mode**: Chế độ cào Facebook không có từ khóa, quét bảng tin của nhóm theo thứ tự mới nhất trước.
- **Keyword_Mode**: Chế độ cào Facebook có từ khóa, tìm bài trong nhóm bằng ô tìm kiếm của Facebook.
- **Freshness_Cutoff**: Thời điểm bằng ngày tạo Scrape_Run trừ Freshness_Window. Bài đăng trước thời điểm này nằm ngoài cửa sổ.
- **Time_Budget**: Thời gian tối đa Scrape_System được dùng để xét bài của một Scrape_Run, nhỏ hơn thời gian tối đa của hàm AIProcessor.
- **Max_Post_Age**: Số ngày tối đa mà một bài Facebook được phép cũ để được xử lý, là cài đặt của admin, mặc định 90 ngày, từ 1 đến 365. Áp dụng cho cả Feed_Mode và Keyword_Mode.
- **Max_Age_Cutoff**: Thời điểm bằng lúc Scrape_Run được tiếp nhận trừ Max_Post_Age. Bài đăng trước thời điểm này bị bỏ qua.
- **Read_Count**: Số mục được đọc từ nguồn. Với Facebook là số bài dùng được sau khi bỏ trùng. Với Vieclam24h là số mục kết quả tìm kiếm đã đọc trước khi lọc.
- **Stop_Reason**: Lý do Scrape_Run kết thúc: `target_reached`, `source_exhausted`, `read_cap_reached`, `time_limit_reached` hoặc `failed`.
- **Raw_Data**: Dữ liệu bài gốc của một Scrape_Run, lưu ở S3 hoặc `temp-storage`.
- **Pro_Policy**: Chính sách gói Pro (`PlanPolicy`), gồm số bài mỗi lượt và số nhóm Facebook mỗi ngày.
- **Project_Docs**: Tài liệu `docs/SPEC.md` và `docs/architecture/facebook-scrape-flow.md`.

## Requirements

### Requirement 1: Đủ N tin phù hợp trong một lượt

**User Story:** Là người dùng Pro, tôi muốn yêu cầu N tin và nhận đủ N tin phù hợp trong một lần bấm, để không phải cào đi cào lại nhiều lần.

#### Acceptance Criteria

1. WHEN a Scrape_Run starts, THE Scrape_System SHALL interpret Target_Count as the number of Matching_Jobs to return and not as the number of items read from the source.
2. THE Scrape_System SHALL count inserted, updated and unchanged Matching_Jobs toward Target_Count.
3. WHEN a stored job appears in the source items read during a Scrape_Run, THE Scrape_System SHALL count that job toward Target_Count only if the job is a Matching_Job.
4. IF a job has an expiry time earlier than the current time, THEN THE Scrape_System SHALL exclude that job from the count toward Target_Count.
5. WHEN the number of Matching_Jobs equals Target_Count, THE Scrape_System SHALL stop examining further items and finish the Scrape_Run.
6. WHEN the Scrape_Run finishes with Stop_Reason `target_reached`, THE Scrape_System SHALL set the Scrape_Run status to `complete`.
7. WHEN the number of Matching_Jobs reaches Target_Count, THE Scrape_System SHALL ignore posts of that Scrape_Run whose extraction failed and SHALL NOT offer a retry for them.

### Requirement 2: Cửa sổ ngày cho Facebook

**User Story:** Là người dùng Pro, tôi muốn giới hạn bài Facebook trong N ngày gần đây, để chỉ nhận tin còn mới.

#### Acceptance Criteria

1. WHERE a Facebook scrape request is in Feed_Mode with Sort_Order `CHRONOLOGICAL`, THE Scrape_System SHALL accept a Freshness_Window in days as an input.
2. IF the Freshness_Window is absent from such a request, THEN THE Scrape_System SHALL use 20 days.
3. IF the Freshness_Window is not a whole number from 1 to 90, THEN THE Scrape_System SHALL reject the request with a validation message.
4. WHEN a Facebook Scrape_Run in Feed_Mode with Sort_Order `CHRONOLOGICAL` starts, THE Scrape_System SHALL ask the source to return only posts newer than the Freshness_Cutoff.
5. IF a post returned by the source has a posted date before the Freshness_Cutoff, THEN THE Scrape_System SHALL exclude that post from the count toward Target_Count and SHALL NOT send it to Bedrock.
6. THE Scrape_System SHALL fix the Freshness_Cutoff when it accepts the Scrape_Run and SHALL reuse the same Freshness_Cutoff when the Scrape_Run is retried.
7. WHEN a Facebook Scrape_Run is in Keyword_Mode or in Feed_Mode with a Sort_Order other than `CHRONOLOGICAL`, THE Scrape_System SHALL NOT apply a Freshness_Window and SHALL NOT set a Freshness_Cutoff.

### Requirement 3: Đọc dư một lần có trần chi phí

**User Story:** Là chủ dự án, tôi muốn hệ thống đọc dư bài từ nguồn một lần và dừng khi đủ N, để đủ tin mà chi phí Apify và Bedrock có trần rõ ràng.

#### Acceptance Criteria

1. WHEN a Facebook Scrape_Run starts, THE Scrape_System SHALL request from the source no more than the Read_Cap posts.
2. THE Scrape_System SHALL use a Read_Multiplier of 3 by default.
3. THE Scrape_System SHALL examine posts of a Scrape_Run one after another in the order returned by the source.
4. WHEN a Scrape_Run stops with Stop_Reason `target_reached`, THE Scrape_System SHALL leave the remaining posts unexamined and SHALL NOT call Bedrock for them.
5. THE Scrape_System SHALL keep the complete Raw_Data of a Scrape_Run, including posts left unexamined.
6. WHEN a Scrape_Run stops with Stop_Reason `target_reached`, THE Scrape_System SHALL mark the unexamined posts as not needed so that they are not treated as failed.
7. WHEN the source returns fewer Matching_Jobs than Target_Count after all posts up to the Read_Cap are examined, THE Scrape_System SHALL finish the Scrape_Run with Stop_Reason `source_exhausted` or `read_cap_reached` and status `complete`.
8. WHEN a Vieclam24h Scrape_Run starts, THE Scrape_System SHALL keep reading search result pages until it has Target_Count Matching_Jobs or the existing limit of 5 pages is reached.
9. WHEN a Vieclam24h Scrape_Run reads a job already stored, THE Scrape_System SHALL count that job toward Target_Count if it is a Matching_Job.
10. IF the Time_Budget is exhausted before the number of Matching_Jobs reaches Target_Count, THEN THE Scrape_System SHALL stop examining posts, finish the Scrape_Run with Stop_Reason `time_limit_reached` and set its status to `partial`.

### Requirement 4: Nhớ bài không phải tin tuyển dụng

**User Story:** Là chủ dự án, tôi muốn hệ thống nhớ bài đã được xác định không phải tin tuyển dụng, để không trả tiền Bedrock cho cùng bài đó ở lần cào sau.

#### Acceptance Criteria

1. WHEN Bedrock completes successfully and returns no job listing for a post, THE Scrape_System SHALL store a Non_Job_Verdict for that post with an expiry of 30 days.
2. WHEN the Scrape_System reads a post that has an unexpired Non_Job_Verdict with the same content hash, THE Scrape_System SHALL skip Bedrock for that post and record it as rejected.
3. IF Bedrock fails or an image of the post cannot be read, THEN THE Scrape_System SHALL NOT store a Non_Job_Verdict for that post.
4. IF Bedrock extracts a recruitment post that does not satisfy the keyword, the Freshness_Window, the Experience_Filter or the Seniority_Filter, THEN THE Scrape_System SHALL NOT store a Non_Job_Verdict for that post.
5. IF the extraction version changes, THEN THE Scrape_System SHALL NOT apply Non_Job_Verdicts stored under the previous version.

### Requirement 5: Tin ngoài tiêu chí được lưu vào kho nhưng không tính vào lượt

**User Story:** Là người dùng Pro, tôi muốn tin tuyển dụng thật nhưng ngoài tiêu chí lần này vẫn được lưu vào kho, để lúc khác tôi tìm lại bằng bộ lọc khác mà không phải cào lại.

#### Acceptance Criteria

1. IF a recruitment post extracted by Bedrock is not a Matching_Job, THEN THE Scrape_System SHALL save that post as a job in the job catalog.
2. IF a recruitment post extracted by Bedrock is not a Matching_Job, THEN THE Scrape_System SHALL NOT link that post to the account that requested the Scrape_Run.
3. IF a recruitment post extracted by Bedrock is not a Matching_Job, THEN THE Scrape_System SHALL NOT count that post toward Target_Count.
4. WHEN the Scrape_System reads a post whose stored job has the same content hash, THE Scrape_System SHALL skip Bedrock for that post and SHALL evaluate the stored job against the criteria of the current Scrape_Run.
5. WHEN the stored job of a post is a Matching_Job under the criteria of the current Scrape_Run, THE Scrape_System SHALL link it to the requesting account and count it toward Target_Count.
6. WHEN a Scrape_Run finishes having read posts that are recruitment posts but not Matching_Jobs, THE Scrape_System SHALL report how many such jobs are in the catalog and SHALL tell the user that a search of saved jobs can show them.
7. IF extraction fails for a post, THEN THE Scrape_System SHALL NOT save that post as a job.

### Requirement 6: Tiêu chí kinh nghiệm và cấp bậc

**User Story:** Là người dùng, tôi muốn lọc tin theo số năm kinh nghiệm và theo cấp bậc (intern, junior, senior...), để chỉ nhận tin phù hợp với trình độ của tôi.

#### Acceptance Criteria

1. THE Scrape_System SHALL store an Experience_Level and a Seniority_Level on each job in addition to the existing free-text experience field.
2. WHEN the Scrape_System processes a Vieclam24h job, THE Scrape_System SHALL derive the Experience_Level from the source experience code and SHALL leave it empty for a code it does not recognize.
3. WHEN the Scrape_System processes a Vieclam24h job whose work method is internship, THE Scrape_System SHALL set the Seniority_Level to `Intern`, and otherwise SHALL leave it empty.
4. WHEN the Scrape_System extracts a Facebook post that states a number of years of experience, THE Scrape_System SHALL set the Experience_Level.
5. WHEN the Scrape_System extracts a Facebook post that states a seniority word, THE Scrape_System SHALL set the Seniority_Level.
6. WHEN a Facebook post states both a number of years and a seniority word, THE Scrape_System SHALL set both the Experience_Level and the Seniority_Level.
7. IF a Facebook post does not state a number of years or does not state a seniority word, THEN THE Scrape_System SHALL leave the corresponding level empty and SHALL NOT infer it from the other level or from the job title.
8. THE Scrape_System SHALL accept an optional Experience_Filter and an optional Seniority_Filter in a scrape request and in a search of stored jobs.
9. WHERE an Experience_Filter is specified, THE Scrape_System SHALL treat a job as a Matching_Job only if its Experience_Level is in the Experience_Filter or is empty.
10. WHERE a Seniority_Filter is specified, THE Scrape_System SHALL treat a job as a Matching_Job only if its Seniority_Level is in the Seniority_Filter or is empty.
11. WHERE an Experience_Filter or a Seniority_Filter is specified for a search of stored jobs, THE Scrape_System SHALL return only jobs that satisfy every specified filter by the same rules.
12. THE Scrape_System SHALL leave the Experience_Level and the Seniority_Level of jobs stored before this feature empty.
13. THE Scrape_System SHALL leave the Experience_Filter and the Seniority_Filter empty by default.
14. WHILE the Experience_Filter or the Seniority_Filter is displayed, THE Scrape_System SHALL show next to it the notice "Lọc theo kinh nghiệm có thể bỏ sót những bài có kinh nghiệm thấp hoặc cao hơn."

### Requirement 7: Hạn mức

**User Story:** Là chủ dự án, tôi muốn hạn mức gói Pro phản ánh cách tính N mới, để chi phí vẫn được kiểm soát.

#### Acceptance Criteria

1. IF the Target_Count of a Scrape_Run requested by a Pro account exceeds the posts per run of the Pro_Policy, THEN THE Scrape_System SHALL reject the request with the existing quota message.
2. THE Scrape_System SHALL apply the posts per run of the Pro_Policy to Target_Count and not to the number of items read.
3. WHEN a Facebook Scrape_Run reads more posts than Target_Count, THE Scrape_System SHALL NOT consume an additional Facebook group slot.
4. THE Scrape_System SHALL record the Facebook group slot only when it accepts the Scrape_Run, as it does today.
5. THE Scrape_System SHALL label the posts per run limit of the Pro_Policy as the number of Matching_Jobs per run in every screen that shows or edits it.

### Requirement 8: Tiến độ và báo cáo kết quả

**User Story:** Là người dùng, tôi muốn thấy tiến độ và lý do khi không đủ tin, để biết nên đổi điều kiện nào thay vì cào lại.

#### Acceptance Criteria

1. WHILE a Scrape_Run is processing, THE Scrape_System SHALL report the Target_Count, the number of Matching_Jobs found, the number of posts examined and the number of posts read.
2. WHEN a Scrape_Run finishes, THE Scrape_System SHALL report its Stop_Reason.
3. WHEN a Scrape_Run finishes with fewer Matching_Jobs than Target_Count, THE Scrape_System SHALL report the number of posts excluded for each cause: not a recruitment post, outside keyword, outside Freshness_Window, older than Max_Post_Age, outside Experience_Filter or Seniority_Filter, expired and failed.
4. WHEN a Scrape_Run finishes with Target_Count Matching_Jobs, THE Scrape_System SHALL report how many are new, updated and unchanged.
5. IF an examined post fails extraction, THEN THE Scrape_System SHALL finish the Scrape_Run with status `partial` when Target_Count has not been reached.
6. THE Scrape_System SHALL expose these values through the existing status endpoint `GET /api/jobs/search/{requestId}`.
7. THE Scrape_System SHALL report the Read_Count of the Scrape_Run.

### Requirement 9: Giữ nguyên các hành vi hiện có

**User Story:** Là người dùng, tôi muốn các cơ chế an toàn hiện có vẫn hoạt động, để thay đổi này không làm hỏng lịch sử và xử lý lại.

#### Acceptance Criteria

1. WHEN a user retries a `partial` or `failed` Scrape_Run, THE Scrape_System SHALL read the stored Raw_Data and SHALL NOT call the source again.
2. WHEN a user retries a Scrape_Run, THE Scrape_System SHALL examine only posts without a recorded outcome, until Target_Count is reached.
3. WHEN the same idempotency key is sent again, THE Scrape_System SHALL return the existing Scrape_Run and SHALL NOT create a new one.
4. WHILE a Scrape_Run of an account is pending, scraping or processing, THE Scrape_System SHALL reject a new Scrape_Run of the same account.

### Requirement 10: Cập nhật tài liệu

**User Story:** Là lập trình viên, tôi muốn tài liệu phản ánh quy tắc mới, để code và tài liệu không mâu thuẫn.

#### Acceptance Criteria

1. THE Project_Docs SHALL replace requirement SCRAPE-05 with the rule that Target_Count is the number of Matching_Jobs.
2. THE Project_Docs SHALL state that the posts per run of the Pro_Policy limits Target_Count.
3. THE Project_Docs SHALL describe the Freshness_Window, the Read_Cap, the Non_Job_Verdict, the Experience_Level, the Seniority_Level, the Extra_Job, the Max_Post_Age, the Sort_Order, the Group_Reference and the matching-job count and Stop_Reason in the run history.
4. THE Project_Docs SHALL replace the statement that the Scrape_System does not top up missing jobs.

### Requirement 11: Form cào Facebook mới

**User Story:** Là người dùng Pro, tôi muốn form cào Facebook nhập nhóm bằng URL dạng id hoặc tên, và tự đổi cách chọn thứ tự theo việc có nhập ngành nghề hay không, để cào đúng kiểu mình cần.

#### Acceptance Criteria

1. THE Scrape_System SHALL require a Group_Reference in every Facebook scrape request and SHALL accept a group URL whose path is `/groups/<id số>` or `/groups/<tên>`.
2. WHEN the user enters only a numeric id as the Group_Reference, THE Scrape_System SHALL build the group URL `https://www.facebook.com/groups/<id>/` from it.
3. IF the Group_Reference is neither a valid group URL nor a numeric id, THEN THE Scrape_System SHALL reject the request with a message that shows both URL forms.
4. WHILE the keyword field is empty, THE Scrape_System SHALL let the user choose a Sort_Order and SHALL select `CHRONOLOGICAL` by default.
5. WHILE the keyword field is empty and the Sort_Order is `CHRONOLOGICAL`, THE Scrape_System SHALL show the Freshness_Window field.
6. WHILE the keyword field is not empty, THE Scrape_System SHALL show the Sort_Order fixed as "Theo từ khóa" and SHALL NOT show the Freshness_Window field.
7. WHEN a Facebook scrape request in Keyword_Mode includes a Sort_Order, THE Scrape_System SHALL ignore it.
8. IF a Facebook scrape request in Feed_Mode includes a Sort_Order that the Scrape_System does not allow, THEN THE Scrape_System SHALL reject the request with a validation message.

### Requirement 12: Tuổi tối đa của bài Facebook

**User Story:** Là admin, tôi muốn đặt tuổi tối đa của bài Facebook được xử lý, để hệ thống không tốn tiền Bedrock cho bài quá cũ.

#### Acceptance Criteria

1. THE Scrape_System SHALL store the Max_Post_Age in the catalog settings with a default of 90 days and an allowed range of 1 to 365 days.
2. WHERE the user is an administrator, THE Scrape_System SHALL let the administrator change the Max_Post_Age on the catalog settings screen.
3. WHILE the catalog settings screen shows the Max_Post_Age field, THE Scrape_System SHALL show next to it a label that explains that older posts are skipped before Bedrock, that a low value may skip jobs still open and that a high value costs more for old posts.
4. IF an update of the catalog settings contains a Max_Post_Age outside 1 to 365, THEN THE Scrape_System SHALL reject the update with a validation message.
5. WHEN the Scrape_System accepts a Facebook Scrape_Run, THE Scrape_System SHALL fix the Max_Age_Cutoff and SHALL reuse the same Max_Age_Cutoff when the Scrape_Run is retried.
6. IF a post returned by the source has a posted date before the Max_Age_Cutoff, THEN THE Scrape_System SHALL exclude that post from the count toward Target_Count, SHALL NOT send it to Bedrock and SHALL NOT save it as a job.
7. THE Scrape_System SHALL apply the Max_Post_Age in Feed_Mode and in Keyword_Mode.

### Requirement 13: Lịch sử và trang sử dụng

**User Story:** Là người dùng, tôi muốn trang lịch sử và trang sử dụng cho biết lượt cào lấy được bao nhiêu tin phù hợp và vì sao dừng, để hiểu kết quả mỗi lượt.

#### Acceptance Criteria

1. THE Scrape_System SHALL include in each item of the run history the Target_Count, the number of Matching_Jobs and the Stop_Reason.
2. THE Scrape_System SHALL include in each item of the usage history the Target_Count, the number of Matching_Jobs and the Stop_Reason.
3. THE Scrape_System SHALL compute the number of Matching_Jobs of a Scrape_Run as the sum of its inserted, updated and unchanged jobs.
