# 0001. Hai queue SQS: cào và xử lý tách riêng

Trạng thái: đã chấp nhận (2026-12-20).

## Bối cảnh
Một lượt cào gồm hai bước có yêu cầu khác nhau. Bước cào gọi Apify, Vieclam24h và tải ảnh Facebook: cần internet, không cần database, tối đa vài phút. Bước xử lý gọi Bedrock và ghi PostgreSQL: cần database, có thể chạy gần 15 phút (giới hạn của Lambda). Người dùng cần **Xử lý lại** một lượt lỗi mà không trả tiền Apify lần nữa.

## Phương án
| Phương án | Ưu | Nhược |
|---|---|---|
| Một queue, một Lambda làm cả hai bước | Ít tài nguyên | Chung 15 phút; Lambda vừa cần internet vừa cần DB; xử lý lại phải cào lại |
| Data Fetcher gọi thẳng AI Processor | Bớt một queue | Mất visibility timeout, retry, DLQ và giới hạn chạy song song giữa hai bước |
| Step Functions điều phối | Thấy từng bước của lượt | Viết lại phần điều phối, nhiều thay đổi so với lợi ích ở MVP |
| **Hai queue (`ScrapingQueue`, `AIProcessingQueue`), mỗi queue một DLQ** | Mỗi bước có 15 phút, mạng và bộ nhớ riêng; xử lý lại chỉ gửi vào queue thứ hai | Thêm một queue và một DLQ |

## Quyết định
Giữ hai queue. Visibility timeout bằng 6 lần timeout của Lambda nhận (1800 và 5400 giây). Mỗi queue thử 3 lần rồi đưa vào DLQ. `MaximumConcurrency` 3 cho bước cào và 2 cho bước xử lý.

## Hệ quả
- Data Fetcher chạy ngoài VPC, không cần NAT cho lưu lượng Apify và ảnh.
- Xử lý lại và xử lý tiếp khi hết thời gian ([ScrapeContinuation](../../src/JobAggregator.Application/Scraping/Processing/ScrapeContinuation.cs)) chỉ gửi vào `AIProcessingQueue`, đọc lại dữ liệu gốc trong S3.
- Hai DLQ có alarm riêng nên biết lỗi nằm ở bước nào. SQS gần như miễn phí ở quy mô này.
