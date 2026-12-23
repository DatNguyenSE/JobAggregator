# Ước tính chi phí hằng tháng

Giá tham khảo region `ap-southeast-1` (Singapore), USD, chưa tính thuế. Giá AWS thay đổi theo thời gian: kiểm tra lại bằng [AWS Pricing Calculator](https://calculator.aws/) trước khi chốt ngân sách. Apify tính tiền ngoài AWS.

## Chi phí cố định (prod, chạy cả khi không có ai dùng)
| Thành phần | Cấu hình | Ước tính |
|---|---|---|
| RDS PostgreSQL | `db.t4g.micro`, Single-AZ, 20 GiB gp3 | 15–20 |
| Đường ra Internet của Lambda trong VPC | IPv6 qua egress-only internet gateway, không NAT | 0 |
| ECR | Image AI Processor, giữ 10 bản mới nhất | < 0,2 |
| Secrets Manager | Khoảng 6 secret (DB app, owner RDS, Apify, Google, Gmail, origin) | 2–3 |
| KMS | 1 khóa (token Gmail) | 1 |
| CloudWatch | Khoảng 20 alarm (10 alarm đầu miễn phí), 1 dashboard (3 dashboard đầu miễn phí) | 1–2 |
| CloudTrail | Bản sao sự kiện quản lý đầu tiên miễn phí; chỉ trả lưu trữ S3 | < 0,5 |
| **Cộng** | | **khoảng 20–27** |

Môi trường `dev` không có VPC và RDS (dùng một PostgreSQL có sẵn qua `DatabaseSecretName`), nên chi phí cố định chỉ khoảng 3–5 USD.

## Chi phí theo lượng dùng
| Thành phần | Ở mức thấp (vài chục người dùng, khoảng 100 lượt cào mỗi ngày) |
|---|---|
| Lambda (arm64), API Gateway, SQS, S3, CloudFront, Cognito Lite | Gần như nằm trong gói miễn phí: dưới 2 USD |
| Fargate (AI Processor, prod) | 0,5 vCPU, 1 GB, Graviton: khoảng 0,5 cent mỗi lượt xử lý 10 phút; Step Functions và EventBridge Pipes gần như miễn phí |
| Bedrock Nova Lite | Tính theo token; phụ thuộc số bài Facebook và ảnh. Theo dõi bằng Budgets |
| Log CloudWatch | Tính theo GB ghi vào; log giữ 30 ngày |
| Dữ liệu ra Internet | Tính theo GB như mọi đường ra, không có phí xử lý của NAT; S3 đi qua gateway endpoint miễn phí |

## Đánh đổi đã chọn để giảm chi phí
| Lựa chọn | Tiết kiệm | Chấp nhận |
|---|---|---|
| IPv6 và egress-only internet gateway thay NAT | Khoảng 43 USD mỗi tháng so với NAT Gateway, 8,5 USD so với NAT instance | Lambda trong VPC chỉ gọi được dịch vụ có IPv6; AI Processor chạy Fargate, mỗi lượt chậm thêm 30–60 giây ([ADR 0008](../adr/0008-ipv6-egress-and-fargate-processor.md)) |
| RDS Single-AZ | Khoảng một nửa tiền instance | AZ lỗi thì DB dừng; khôi phục từ backup ([ADR 0005](../adr/0005-rds-single-az.md)) |
| Lambda arm64 | Khoảng 20% tiền chạy Lambda | Không có |
| Data Fetcher ngoài VPC | Apify và ảnh đi thẳng ra Internet, không cần VPC | Không có |
| Log 30 ngày, dữ liệu gốc S3 30 ngày | Lưu trữ không tăng mãi | Không xử lý lại được lượt quá 30 ngày |

Khi tải tăng, phần tăng trước tiên là Bedrock và RDS. Khi đó mới cân nhắc RDS Proxy, instance lớn hơn hoặc Multi-AZ.
