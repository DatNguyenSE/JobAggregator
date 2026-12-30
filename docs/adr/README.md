# Architecture Decision Records

Mỗi file ghi một quyết định kiến trúc: bối cảnh, các phương án đã cân nhắc, lựa chọn và hệ quả. Quyết định đã thay thế thì giữ file, đổi trạng thái và trỏ tới file mới.

| # | Quyết định | Trạng thái |
|---|---|---|
| [0001](0001-two-sqs-queues.md) | Hai queue SQS cho luồng cào: cào và xử lý tách riêng | Đã chấp nhận |
| [0002](0002-polling-instead-of-websocket.md) | Theo dõi lượt cào bằng polling (Asynchronous Request-Reply), bỏ WebSocket | Đã chấp nhận |
| [0003](0003-nat-instance.md) | NAT instance thay NAT Gateway | Đã thay bởi 0008 |
| [0004](0004-lambda-not-fargate.md) | Giữ Lambda cho worker, không chuyển sang ECS Fargate | Đã chấp nhận, phần AI Processor ở prod thay bởi 0008 |
| [0005](0005-rds-single-az.md) | RDS PostgreSQL Single-AZ, private, hai login | Đã chấp nhận |
| [0006](0006-runtime-secrets.md) | Đọc secret lúc function khởi động thay vì lúc deploy | Đã chấp nhận |
| [0007](0007-migration-function.md) | Chạy migration bằng một Lambda trong VPC | Đã chấp nhận |
| [0008](0008-ipv6-egress-and-fargate-processor.md) | Bỏ NAT: Lambda trong VPC ra ngoài bằng IPv6, AI Processor chạy trên Fargate | Đã chấp nhận |
| [0009](0009-observability-otlp.md) | Trace và log qua OTLP sang Grafana (Tempo, Loki); không thêm Serilog | Đã chấp nhận |
| [0010](0010-hybrid-cache-in-memory.md) | Cache trong bộ nhớ bằng HybridCache cho dữ liệu đọc chung; không thêm Redis | Đã chấp nhận |
| [0011](0011-clean-architecture.md) | Clean Architecture: Domain, Application, Infrastructure, Presentation; repository theo aggregate, Unit of Work, interface cho use case | Đã chấp nhận |
