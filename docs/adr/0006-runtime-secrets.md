# 0006. Đọc secret lúc function khởi động

Trạng thái: đã chấp nhận (2026-12-20).

## Bối cảnh
Bản đầu dùng `{{resolve:secretsmanager:...}}` trong biến môi trường Lambda. CloudFormation ghi giá trị dạng rõ vào cấu hình function, nên ai có `lambda:GetFunctionConfiguration` đều đọc được mật khẩu DB, khóa Apify và client secret Gmail. Đổi secret phải deploy lại, và không xoay vòng mật khẩu tự động được.

## Phương án
| Phương án | Nhận xét |
|---|---|
| Giữ dynamic reference trong biến môi trường | Đơn giản, nhưng lộ giá trị trong cấu hình function |
| AWS Parameters and Secrets Lambda Extension | Có cache, nhưng thêm một layer và gọi HTTP nội bộ |
| **SDK Secrets Manager đọc một lần lúc khởi động, đưa vào `IConfiguration`** | Code nhỏ, dùng được cả ở ASP.NET Core và handler SQS |

## Quyết định
Biến môi trường chỉ chứa ARN hoặc tên secret: `DB_SECRET_ARN`, `APIFY_SECRET_ARN`, `GMAIL_SECRET_ARN`, `ORIGIN_VERIFY_SECRET_ARN`. `RuntimeSecrets` đọc chúng khi function khởi động và đưa vào configuration (`DB_CONNECTION_STRING`, `APIFY_API_KEY`, `Gmail:*`, `OriginVerify:Value`). Mỗi function chỉ có quyền `secretsmanager:GetSecretValue` trên đúng secret nó cần. Secret DB nhận cả định dạng JSON của RDS (`host`, `port`, `dbname`, `username`, `password`) lẫn định dạng cũ có `DB_CONNECTION_STRING`. Ở máy dev không có biến nào, nên appsettings và user-secrets dùng như cũ.

## Hệ quả
- Giá trị secret không còn nằm trong cấu hình Lambda hay template.
- Mỗi lần khởi động lạnh thêm vài chục mili giây cho mỗi secret.
- Secret đổi có hiệu lực ở instance mới. Để áp dụng ngay, deploy lại stack app ([runbook mục 9](../operations/runbooks.md#9-đổi-secret)).
- Cognito vẫn nhận client secret Google qua dynamic reference, vì đó là thuộc tính của Cognito, không phải của Lambda.
