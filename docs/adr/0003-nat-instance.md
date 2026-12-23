# 0003. NAT instance thay NAT Gateway

Trạng thái: đã thay thế bởi [ADR 0008](0008-ipv6-egress-and-fargate-processor.md) (2026-12-23). Trước đó đã chấp nhận (2026-12-20).

## Bối cảnh
RDS phải nằm trong private subnet, nên User API và AI Processor cũng chạy trong VPC. Hai function này cần ra internet: Bedrock, Cognito, SQS, Secrets Manager, KMS và Gmail API.

## Phương án
| Phương án | Chi phí cố định (Singapore, ước tính) | Nhận xét |
|---|---|---|
| NAT Gateway | Khoảng 40 USD mỗi tháng mỗi AZ, cộng phí mỗi GB | Do AWS quản lý, tự mở rộng |
| Interface endpoint cho từng dịch vụ | Khoảng 7–10 USD mỗi endpoint mỗi AZ | Cần 6 endpoint trở lên; Gmail vẫn cần internet |
| **NAT instance `t4g.nano` (Amazon Linux 2023, iptables)** | Khoảng 7–8 USD (instance + IPv4) | Một instance, một AZ |

## Quyết định
Một NAT instance trong public subnet, `SourceDestCheck: false`, IMDSv2, không mở cổng vào từ internet, truy cập bằng Session Manager. Alarm `StatusCheckFailed_System` gọi EC2 recover, `StatusCheckFailed_Instance` gọi reboot. S3 đi qua gateway endpoint miễn phí. Data Fetcher ở ngoài VPC nên lưu lượng Apify và ảnh không qua NAT.

## Hệ quả
- Tiết kiệm khoảng 35 USD mỗi tháng.
- Điểm lỗi đơn: khi instance hoặc AZ của nó lỗi, function trong VPC không ra internet được cho tới khi EC2 khôi phục. Instance Lambda đang chạy vẫn đọc DB được, nhưng instance mới khởi động sẽ lỗi vì không đọc được Secrets Manager và JWKS của Cognito; gửi việc vào SQS và gọi Bedrock cũng dừng. Giảm rủi ro bằng VPC interface endpoint cho Secrets Manager và SQS (khoảng 7–10 USD mỗi endpoint mỗi AZ), xem vấn đề R3 trong [Well-Architected](../architecture/well-architected.md#vấn-đề-đã-biết).
- **Xem lại khi** cần độ sẵn sàng cao hơn hoặc lưu lượng qua NAT lớn: chuyển sang NAT Gateway bằng cách thay `NatInstance` trong `infra/network.yaml`, các stack khác không đổi.
