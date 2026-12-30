# 0008. Bỏ NAT: Lambda trong VPC ra ngoài bằng IPv6, AI Processor chạy trên Fargate

Trạng thái: đã chấp nhận (2026-12-23). Thay thế [ADR 0003](0003-nat-instance.md); thay phần AI Processor ở prod của [ADR 0004](0004-lambda-not-fargate.md).

## Bối cảnh
NAT instance của ADR 0003 tốn khoảng 8,5 USD mỗi tháng (EC2, IPv4 public, ổ đĩa, alarm), là điểm lỗi đơn trên đường khởi động của mọi Lambda trong VPC (vấn đề R3) và là một máy EC2 phải vá. Lambda không bao giờ được cấp IPv4 public, kể cả khi đặt ở public subnet, nên không có NAT thì Lambda trong VPC chỉ còn đường IPv6.

Kiểm tra DNS ngày 2026-12-23 (bản ghi AAAA ở `ap-southeast-1`): Secrets Manager, Cognito và Google có IPv6 trên tên miền thường; SQS và KMS có IPv6 trên endpoint dual-stack (`*.api.aws`); `bedrock-runtime` không có IPv6.

## Phương án
| Phương án | Chi phí cố định | Nhận xét |
|---|---|---|
| Giữ NAT instance | Khoảng 8,5 USD | Gọi được mọi dịch vụ; điểm lỗi đơn; EC2 phải vá |
| NAT Gateway | Khoảng 43 USD mỗi AZ, cộng phí mỗi GB | AWS vận hành; quá đắt cho dự án nhỏ |
| Interface endpoint cho từng dịch vụ | Khoảng 7–10 USD mỗi endpoint mỗi AZ | Cần 5 endpoint trở lên; Gmail vẫn cần Internet |
| Cách ly VPC hoàn toàn (IAM auth cho DB, authorizer ở API Gateway, S3 event thay SQS) | 0 USD | An toàn nhất nhưng phải sửa nhiều chỗ và bỏ Gmail |
| **IPv6 qua egress-only internet gateway, AI Processor trên Fargate** | **0 USD, cộng tiền chạy task** | Chỉ gọi được dịch vụ có IPv6 |

## Quyết định
- **Mạng** ([`infra/network.yaml`](../../infra/network.yaml)): VPC nhận dải IPv6 `/56` của Amazon; hai app subnet thành dual-stack. Route `::/0` của app subnet tới egress-only internet gateway; không còn route IPv4 ra ngoài VPC, S3 vẫn đi qua gateway endpoint. Security group của Lambda chỉ mở 5432 tới VPC và 443. Bỏ NAT instance và các alarm của nó.
- **Lambda trong VPC** (User API, Sweep, Migration): bật `Ipv6AllowedForDualStack`. Biến `USE_IPV6_EGRESS=true` bật [`Ipv6Egress`](../../src/JobAggregator.Infrastructure/Networking/Ipv6Egress.cs): client SQS và KMS dùng endpoint dual-stack, và mọi kết nối HTTP thử địa chỉ IPv6 trước, mỗi địa chỉ tối đa 5 giây, vì một địa chỉ IPv4 công khai chỉ treo tới khi hết giờ.
- **AI Processor ở prod**: task Fargate (Graviton, 0,5 vCPU, 1 GB) trong public subnet, có IPv4 public trong lúc chạy, security group không có cổng vào nào. Luồng: `AIProcessingQueue` → EventBridge Pipe → Step Functions (`ecs:runTask.sync`, thử lại 2 lần) → một task cho mỗi message. Code xử lý giữ nguyên ([`ProcessingWorker`](../../src/JobAggregator.Presentation/ProcessingWorker.cs) gọi cùng `ScrapeProcessingService`). Ở dev (không VPC) AI Processor vẫn là Lambda.
- **Image**: [`docker/ai-processor.Dockerfile`](../../docker/ai-processor.Dockerfile) (chiseled, không có shell, chạy bằng user thường), ECR trong `infra/ci-bootstrap.yaml`, tag theo commit SHA và không ghi đè. Workflow deploy ghi URI vào SSM `/job-aggregator/ai-processor-image` rồi mới `sam deploy`.

## Hệ quả
- Chi phí cố định giảm khoảng 8,5 USD mỗi tháng. Fargate tốn khoảng 0,5 cent cho mỗi lượt xử lý 10 phút.
- Hết điểm lỗi đơn của NAT (R3) và không còn EC2 phải vá. Đổi lại, image Fargate phải build lại định kỳ để nhận bản vá.
- Mỗi lượt AI chậm thêm khoảng 30–60 giây để task khởi động.
- Lambda trong VPC chỉ gọi được dịch vụ có IPv6. Trước khi dùng dịch vụ mới phải kiểm bản ghi AAAA. Dịch vụ chỉ có IPv4 thì thêm interface endpoint cho riêng nó, hoặc chạy phần đó ngoài VPC hay trên Fargate.
- Pipe xóa message ngay khi execution bắt đầu, nên việc thử lại task lỗi do Step Functions đảm nhận; lỗi đủ 3 lần bật alarm `ai-processor-failed`.
- Chưa kiểm chứng trên AWS: sau lần deploy đầu phải thử từng dịch vụ (Secrets Manager, SQS, KMS, Cognito, Gmail) và một lượt Facebook.
- **Xem lại khi** Bedrock ở Singapore có IPv6: AI Processor có thể quay lại làm Lambda trong VPC như User API.
