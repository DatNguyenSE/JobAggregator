# 0009. Trace và log qua OTLP sang Grafana (Tempo, Loki); không thêm Serilog

Trạng thái: đã chấp nhận (2026-12-30).

## Bối cảnh
Trước quyết định này, hệ thống quan sát bằng CloudWatch: log JSON có `RunId`, alarm, một dashboard và ba truy vấn Logs Insights. Hai chỗ còn thiếu (vấn đề O12 trong [`well-architected.md`](../architecture/well-architected.md)):

- Một lượt cào đi qua ba tiến trình (User API, Data Fetcher, AI Processor trên Lambda hoặc Fargate) nối bằng hai queue. Muốn biết lượt chậm ở bước nào phải ghép log của ba log group theo `RunId`.
- Log của User API không có mã nào nối các dòng của cùng một request, và không cho biết request đó chạy những lệnh SQL nào.

Ràng buộc:

- Lambda đóng băng tiến trình ngay khi trả kết quả. Dữ liệu còn nằm trong bộ đệm lúc đó chỉ được gửi ở lần gọi sau, hoặc mất.
- Function trong VPC chỉ ra ngoài bằng IPv6 ([ADR 0008](0008-ipv6-egress-and-fargate-processor.md)).
- Một người vận hành, chi phí cố định phải gần bằng 0.
- Alarm và runbook hiện có dựa vào định dạng log trên CloudWatch, nên không được đổi định dạng đó.

## Phương án
| Phương án | Nhận xét |
|---|---|
| OpenTelemetry SDK trong code, gửi OTLP qua HTTP thẳng tới Grafana | Không thêm hạ tầng. Mỗi lần gọi phải chờ gửi xong trước khi function trả kết quả |
| Collector chạy dạng Lambda layer (ADOT) | Gửi sau khi function trả kết quả nên không cộng độ trễ. Thêm một layer cho mỗi function phải nâng cấp, và task Fargate cần thêm một container riêng |
| AWS X-Ray | Có sẵn trong AWS. Không phải Grafana, Loki, Tempo; chỉ có trace, không có log |
| Tự chạy Grafana, Loki, Tempo trên AWS | Dữ liệu không rời tài khoản. Cần máy chạy suốt ngày và nơi lưu trữ: có chi phí cố định và việc vận hành |
| Serilog cho phần log | Xem mục 6 của phần Quyết định |

## Quyết định
1. **Trace và log được gửi bằng OpenTelemetry SDK qua OTLP trên HTTP, và tắt theo mặc định.** Chỉ khi có `OTEL_EXPORTER_OTLP_ENDPOINT` (tham số `OtlpEndpoint` của `template.yaml`) thì mới đăng ký. Dù bật hay tắt, log vẫn ghi ra CloudWatch đúng định dạng cũ; alarm, dashboard và truy vấn đã lưu không đổi.
2. **Nơi nhận.** Ở local là một container `grafana/otel-lgtm` (`docker/observability.compose.yaml`). Trên AWS là cổng OTLP của Grafana Cloud. Host `otlp-gateway-prod-ap-southeast-1.grafana.net` có bản ghi AAAA (kiểm tra DNS ngày 2026-12-30), nên function trong VPC gọi được qua IPv6; `otlp-gateway-prod-ap-southeast-0` thì không có. Header xác thực nằm trong một secret (tham số `OtlpSecretName`) và được đọc lúc khởi động như mọi secret khác ([ADR 0006](0006-runtime-secrets.md)).
3. **Những gì được ghi thành span:** request của API, lời gọi HTTP ra ngoài (Apify, Facebook, Google và các dịch vụ AWS), lệnh SQL, và ba bước riêng của luồng cào: `scrape.fetch`, `scrape.process`, `scrape.sweep`. Span `scrape.process` mang kết quả của lượt (`scrape.status`, `scrape.stop_reason`, số tin khớp và số tin lỗi). Lớp nghiệp vụ chỉ dùng `System.Diagnostics` (`ScrapeTelemetry`), không phụ thuộc OpenTelemetry.
4. **Một lượt cào là một trace.** Bên gửi ghi `traceparent` (chuẩn W3C) vào message attribute của SQS (`QueueTrace`). Bên nhận đọc lại và nối tiếp: Lambda đọc từ `MessageAttributes`, task Fargate đọc từ pipe event.
5. **Gửi trước khi tiến trình dừng.** Function xử lý queue gửi hết sau mỗi message, chờ tối đa 5 giây. User API trên Lambda gửi khi span của request kết thúc, chờ tối đa 1 giây; sau một lần hết giờ thì 30 giây tiếp theo không chờ nữa. Task Fargate gửi hết trước khi thoát.
6. **Không thêm Serilog.** Toàn bộ code đã ghi log qua `ILogger` với message template. Trên Lambda các dòng đó thành JSON mà alarm và truy vấn `<stack>/errors` đang dùng, và provider log của OpenTelemetry gửi chính các bản ghi đó sang Loki kèm mã trace. Serilog sẽ là đường ghi log thứ hai cho cùng dữ liệu: thêm thư viện, thêm thời gian khởi động lạnh, thêm một định dạng phải giữ khớp với alarm, mà không thêm được khả năng nào.
7. **Không gửi metric.** Mỗi tiến trình ở đây đều sống ngắn: một instance Lambda, hoặc một task Fargate cho một lượt. Bộ đếm do tiến trình như vậy báo lên bắt đầu ngay ở giá trị cuối, và phép tính `rate` kiểu Prometheus không thấy được mức tăng đó. Số liệu được đọc từ span và từ dòng log `Run <id> closed as <status>` (có các trường `Status`, `StopReason`, `Platform`). Alarm vẫn ở CloudWatch.
8. **Hai thư viện không dùng.** `OpenTelemetry.Instrumentation.AWS` cần AWS SDK bản 4, dự án đang dùng bản 3.7; lời gọi AWS vẫn hiện là span HTTP. Instrumentation cho EF Core mới có bản beta, và span của Npgsql đã có câu SQL.

## Hệ quả
- Khi bật, mỗi request tới User API trên Lambda chờ thêm một lượt gửi tới Grafana (trace và log gửi song song), tối đa 1 giây. Độ trễ thật trên AWS chưa được đo. Muốn bỏ hẳn độ trễ này thì chuyển sang phương án collector dạng layer.
- Mỗi lần khởi động lạnh đọc thêm một secret và khởi tạo SDK.
- Nội dung log, câu SQL (không gồm giá trị tham số) và URL gọi ra ngoài (giá trị trên query string bị che) rời AWS sang Grafana Cloud. Một vài dòng cảnh báo có mã tài khoản Cognito (`sub`). Khi thêm log mới, không đưa email hay dữ liệu cá nhân khác vào message.
- SQS giao lại message của một lượt lỗi, nên một lượt có thể có hơn một dòng `closed as failed`. Khi đếm lượt lỗi, đếm theo `RunId` khác nhau.
- Nếu đặt `OTEL_TRACES_SAMPLER` để chỉ lấy mẫu một phần request, log của request không được lấy mẫu sẽ đi cùng lần gửi của request được lấy mẫu kế tiếp.
- Nếu cổng nhận không có IPv6, function trong VPC không gửi được: cứ 30 giây có một request chờ đủ 1 giây, và dữ liệu không tới nơi. Kiểm tra bản ghi AAAA trước khi đặt `OtlpEndpoint`.
- Đã kiểm bằng một bộ nhận OTLP chạy tại máy. Chưa chạy với Grafana Cloud, và chưa deploy lên AWS.
- Vấn đề O12 được xử lý ở phần trace. Alarm theo SLO (O10) vẫn chưa có.
