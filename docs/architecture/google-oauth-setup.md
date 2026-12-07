> Hướng dẫn cấu hình, thuộc yêu cầu AUTH-03 đến AUTH-05 trong [SPEC](../SPEC.md). Đăng nhập Google đã được xác nhận hoạt động. Dòng "Trạng thái" bên dưới là ghi chú lịch sử của bước cấu hình đầu tiên.

# Bước 1B — Kết nối Google với Cognito

Trạng thái: đã khai báo SAM có điều kiện. Chưa deploy, chưa có OAuth credentials,
chưa có Angular callback/PKCE và chưa kiểm thử đăng nhập thật.

## Cách đọc template mới
- Parameters/GoogleOAuthSecretName: tên secret đã tồn tại, không phải nội dung secret.
- Conditions/GoogleLoginEnabled: chỉ bật Google khi tham số tên secret không rỗng.
- Resources/GoogleIdentityProvider: kết nối Google vào User Pool.
- ProviderDetails: CloudFormation đọc client_id/client_secret trực tiếp từ Secrets Manager.
- AttributeMapping: lấy email, tên, ảnh đại diện. Không tự gộp tài khoản theo email.
- SupportedIdentityProviders: luôn có COGNITO; thêm Google khi bật. Ref provider tạo quan hệ
  phụ thuộc để app client được cập nhật sau khi provider sẵn sàng.
- Outputs/CognitoGoogleRedirectUri: URL phải nhập chính xác bên Google.

## Thứ tự thao tác thật
1. Kiểm tra account/region/stack đang dùng, build và xem change set.
2. Deploy Cognito cơ bản với GoogleOAuthSecretName rỗng. Lấy output CognitoGoogleRedirectUri.
   Bước này chưa bật Google và không cần tạo secret giả.
3. Trong Google Cloud, chọn/tạo project; cấu hình Google Auth Platform/OAuth consent:
   tên app, email hỗ trợ và audience phù hợp. Nếu giới hạn test, thêm người thử theo cấu hình Google.
4. Tạo OAuth Client loại Web application. Authorized redirect URI dùng đúng output ở bước 2,
   kết thúc bằng /oauth2/idpresponse. Không dùng localhost:4200/auth/callback ở ô redirect này:
   Google trả về Cognito; Cognito mới trả về Angular.
5. Trong AWS Secrets Manager cùng account/region, tạo secret kiểu Other type với hai key:
   client_id và client_secret. Nhập giá trị từ Google trực tiếp trong Console.
   Ví dụ tên secret: job-aggregator/dev/google-oauth. Không paste secret vào chat/file git/Angular.
6. Danh tính deploy hoặc CloudFormation execution role cần secretsmanager:GetSecretValue cho
   secret này (và kms:Decrypt nếu dùng customer-managed KMS key). Không cấp quyền này cho Angular.
7. Cập nhật deploy parameter GoogleOAuthSecretName bằng tên secret; giữ nguyên các parameter
   callback/logout hiện có. Xem change set trước khi thực thi, không tạo nhầm stack mới.
8. Kiểm tra provider Google và app client trên Cognito Console.
9. Sau khi Angular có callback/PKCE và API xác thực: thử Google login, hủy đăng nhập,
   tạo AppUser lần đầu, đăng nhập lại không tạo trùng, logout và kiểm tra quyền Free/Admin.

## Giới hạn và phần tiếp theo
- Cấu hình này không tự tạo Google Cloud project/OAuth client hoặc secret AWS.
- Email/mật khẩu vẫn hoạt động khi chưa bật Google; Facebook chưa nằm trong thay đổi này.
- Không map email_verified từ provider trong bước này; không dùng email để tự liên kết tài khoản.
  Thiết kế account linking phải xác thực quyền sở hữu trước khi dùng chung ví/subscription.
- Chỉ thay giá trị trong Secrets Manager không tự cập nhật provider Cognito qua CloudFormation;
  khi rotate cần quy trình cập nhật tài nguyên để CloudFormation đọc lại secret.
- Hosted UI có thể hiện Google sau deploy, nhưng app chưa đăng nhập hoàn chỉnh khi Angular chưa tích hợp.

## Tài liệu
- https://docs.aws.amazon.com/cognito/latest/developerguide/cognito-user-pools-social-idp.html
- https://docs.aws.amazon.com/AWSCloudFormation/latest/TemplateReference/aws-resource-cognito-userpoolidentityprovider.html
