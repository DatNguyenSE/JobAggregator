# 0004. Giữ Lambda cho worker, không chuyển sang ECS Fargate

Trạng thái: đã chấp nhận (2026-12-20). Phần AI Processor ở prod đã thay bởi [ADR 0008](0008-ipv6-egress-and-fargate-processor.md) (2026-12-23): lý do là mạng (Bedrock chưa có IPv6), không phải giới hạn 15 phút.

## Bối cảnh
Đã cân nhắc chuyển Data Fetcher, hoặc cả hai bước cào và xử lý, sang task ECS Fargate (khởi chạy qua EventBridge Pipes hoặc Step Functions `RunTask.sync`). Giới hạn thật của Lambda nằm ở AI Processor: thời gian xử lý tối đa 780 giây trong 900 giây cho phép.

## Phương án
| Phương án | Ưu | Nhược |
|---|---|---|
| Chỉ chuyển Data Fetcher sang Fargate | Có container trong portfolio | Data Fetcher chỉ dùng tối đa 300 giây; khởi động chậm 30–60 giây; Pipes không giới hạn số task và xóa message khi task vừa khởi động |
| Gộp hai bước thành một task Fargate | Không còn giới hạn 15 phút | Nhiều hạ tầng hơn (ECR, cluster, task definition), mất cơ chế retry và DLQ của SQS nếu dùng Pipes |
| **Giữ Lambda, xử lý tiếp tự động khi hết thời gian** | Giữ SQS, DLQ, scale về 0; thay đổi nhỏ | Một lượt rất lớn chạy qua nhiều lần gọi Lambda |

## Quyết định
Giữ Lambda. Khi AI Processor dừng vì hết thời gian, nó tự gửi lại lượt vào `AIProcessingQueue` (tối đa `SCRAPE_MAX_CONTINUATIONS`, mặc định 3 lần). Mỗi lần chỉ xét các bài chưa có kết quả cuối, không gọi Apify và không tính quota.

## Hệ quả
- Không cần thêm hạ tầng; chi phí ở mức thấp gần như bằng 0 nhờ gói miễn phí của Lambda.
- Sweep (1 giờ sau lượt mới nhất) đóng lượt kẹt quá 20 phút; mỗi lần xử lý tiếp đặt lại `StartedAt` nên lượt đang chạy tiếp không bị đóng.
- **Xem lại khi** một lượt thường cần nhiều hơn 4 lần 15 phút, hoặc cần thư viện không chạy được trên Lambda.
