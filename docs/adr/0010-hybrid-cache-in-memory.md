# 0010. Cache trong bộ nhớ bằng HybridCache cho dữ liệu đọc chung; không thêm Redis

Trạng thái: đã chấp nhận (2026-12-30).

## Bối cảnh
`GET /api/jobs/occupations` trả các nhãn nghề phổ biến nhất để làm bộ lọc ở trang chủ. Truy vấn phía sau đếm trên toàn bộ tin đã lưu, chạy mỗi lần mở trang chủ, và kết quả giống nhau cho mọi tài khoản.

Các phép đọc còn lại không hợp để cache:

- Gói, hạn mức, việc tạm tắt cào và trạng thái tài khoản phải có hiệu lực ngay. Một tài khoản bị khóa không được dùng thêm phút nào.
- Kết quả tìm kiếm, `/api/me` và lịch sử khác nhau theo từng người, số khóa cache gần như không giới hạn.
- Số liệu của trang quản trị ít người xem và cần mới.
- Danh sách nhóm Facebook: nhóm vừa thêm phải hiện ngay.

Ràng buộc: User API chạy trên Lambda, mỗi instance là một tiến trình riêng và AI Processor (nơi lưu tin mới) là một tiến trình khác. Chi phí cố định phải gần bằng 0.

## Phương án
| Phương án | Nhận xét |
|---|---|
| Không cache | Đơn giản nhất. Mỗi lần mở trang chủ là một truy vấn đếm toàn bảng |
| `IMemoryCache` | Trong bộ nhớ. Nhiều request cùng lúc trên một cache trống sẽ cùng chạy truy vấn, không xóa được theo nhóm, và muốn dùng cache chung về sau phải viết lại nơi gọi |
| `HybridCache`, chỉ dùng bộ nhớ | Nhiều request cùng lúc chỉ chạy một truy vấn, xóa được theo tag, thêm cache chung về sau không phải sửa nơi gọi |
| `HybridCache` với Redis (ElastiCache) | Mọi instance và AI Processor dùng chung cache và cùng thấy lệnh xóa. Có chi phí cố định hằng tháng và thêm một dịch vụ trong VPC phải vận hành, để phục vụ một phép đọc |

## Quyết định
Dùng `HybridCache` và chỉ dùng tầng bộ nhớ của nó (`CatalogCache`).

- Chỉ cache nhãn nghề, trong 1 phút. Mỗi cặp (nguồn, có gồm tin hết hạn hay không) có một bản ghi chứa 60 nhãn, là số lớn nhất một request được hỏi. Số nhãn request cần được cắt từ danh sách đó, nên số bản ghi không phụ thuộc vào tham số client gửi.
- Nguồn không hợp lệ bị từ chối trước khi đụng tới cache, và vẫn trả `400 scrape_invalid`.
- Bản ghi bị xóa (tag `jobs`) khi chính tiến trình đó lưu tin mới hoặc khi quản trị viên đổi thời hạn mặc định của tin, vì hai việc này đổi số tin còn hạn.
- Không đăng ký `IDistributedCache`. Khi cần cache chung, đăng ký Redis là đủ, `CatalogCache` không phải sửa.

## Hệ quả
- Trên AWS, lệnh xóa chỉ tới tiến trình gọi nó. AI Processor không xóa được cache của User API, nên nhãn của tin vừa cào có thể hiện chậm tối đa 1 phút. Điều này chấp nhận được vì nhãn chỉ dùng làm bộ lọc gợi ý. Ở local, API và bước xử lý chạy chung tiến trình nên nhãn hiện ngay.
- Lợi ích tỷ lệ với lưu lượng: một instance Lambda phục vụ từng request một, nên cache chỉ bỏ được các truy vấn lặp lại trong vòng 1 phút trên cùng instance.
- Mảng nhãn là kiểu thay đổi được, nên `HybridCache` lưu nó ở dạng đã serialize và mỗi lần đọc dựng lại tối đa 60 bản ghi nhỏ.
- `HybridCache` chạy phép tải ngoài ngữ cảnh của request. Để trace vẫn đầy đủ, phép tải được gắn lại vào request đã khởi động nó ([ADR 0009](0009-observability-otlp.md)).
- Muốn cache thêm một phép đọc khác, nó phải giống nhau cho mọi tài khoản và chịu được dữ liệu cũ trong thời gian sống của bản ghi.
