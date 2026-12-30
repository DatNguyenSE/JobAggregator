# Mục tiêu dịch vụ (SLO)

Ba chỉ số người dùng cảm nhận được, mỗi chỉ số có alarm hoặc truy vấn đi kèm. Đo theo cửa sổ 30 ngày. Đây là mục tiêu cho một MVP chạy một region, một database Single-AZ, nên không đặt mức "bốn số 9".

| SLO | Mục tiêu | Đo bằng | Cảnh báo sớm |
|---|---|---|---|
| Độ trễ API | 95% request dưới 1 giây | `Latency` p95 của API Gateway (dashboard) | `api-5xx`, `user-api-errors` |
| Lượt cào kết thúc | 99% lượt có trạng thái cuối (`complete`, `partial` hoặc `failed`) trong 20 phút kể từ lúc bắt đầu | Lượt bị sweep đóng: truy vấn `<stack>/errors` và log `Stale run sweep closed` | `*-errors`, `*-throttles`, `stale-run-sweep-errors` |
| Không mất việc | Không message nào nằm trong DLQ quá 24 giờ | `ApproximateNumberOfMessagesVisible` của hai DLQ | `*-dlq-not-empty` (bật ngay khi có message) |

Ngân sách lỗi: 5% request được chậm hơn 1 giây và 1% lượt được kết thúc muộn. Khi một tháng vượt ngân sách, ưu tiên sửa độ ổn định trước khi thêm tính năng.

Mỗi lượt kết thúc ghi một dòng log `Run <id> closed as <status>` có các trường `Status`, `StopReason` và `Platform`. Dòng này có trên CloudWatch, nên tỷ lệ lượt thành công đếm được bằng Logs Insights trên log group của AI Processor: `filter message like " closed as " | stats count_distinct(RunId) by Status`.

Khi bật gửi trace và log sang Grafana ([ADR 0009](../adr/0009-observability-otlp.md)), hai chỉ số đầu xem được chi tiết hơn: độ trễ của từng route từ span của request, và kết quả của từng lượt từ span `scrape.process`. Alarm vẫn dựa vào CloudWatch, nên bảng trên đúng cả khi tắt phần này.

## Khôi phục dữ liệu
| | Mục tiêu | Cơ chế |
|---|---|---|
| RPO (mất tối đa) | 5 phút | Backup tự động của RDS với point-in-time restore, giữ 7 ngày |
| RTO (dừng tối đa) | 2 giờ | Khôi phục ra instance mới rồi đổi `host` trong secret ([runbook mục 6](runbooks.md#6-khôi-phục-rds)) |

Hai con số này là mục tiêu. Cần diễn tập khôi phục (kế hoạch CloudOps, tác vụ 4.4) để thay bằng thời gian đo thật.
