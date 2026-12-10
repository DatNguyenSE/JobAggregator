# Cào nền theo hồ sơ (Pro) - kế hoạch, chưa làm

Mục tiêu: tài khoản Pro có tin mới theo hồ sơ mà không cần bấm cào. "Lọc theo hồ sơ" (mọi tài khoản) chỉ lọc tin đã có trong DB; phần này làm DB có thêm tin phù hợp.

## Việc cần làm
- [ ] 1. Tổng hợp nguồn cào: hợp các nghề + tỉnh từ hồ sơ của tài khoản Pro còn hạn (bỏ trùng) để ra danh sách truy vấn Vieclam24h.
- [ ] 2. "Theo dõi nhóm" Facebook: Pro chọn nhóm cần theo dõi (roadmap mục 1).
- [ ] 3. "Cào nền buổi tối" (roadmap mục 2): hàm dùng chung gọi Vieclam24h + nhóm đã theo dõi, ghi vào bảng tin, tôn trọng giới hạn mỗi lần chạy.
- [ ] 4. Hạ tầng trong `template.yaml`: EventBridge Scheduler (1 lần/ngày, đêm) + Lambda, quyền tối thiểu, DLQ, alarm lỗi.
- [ ] 5. Chặn chi phí: số truy vấn tối đa mỗi lần chạy, số trang tối đa, số nhóm Facebook tối đa mỗi Pro, log số tin mới.
- [ ] 6. Hiển thị: nhãn "mới từ cào nền" hoặc đếm tin mới từ lần xem trước (tùy chọn).
- [ ] 7. Tùy chọn sau cùng: email/thông báo tóm tắt hằng ngày.
- [ ] 8. Kiểm thử: lệnh check cho bộ gộp truy vấn, chạy thử Lambda với dữ liệu dev, không chạy cho tài khoản hết hạn Pro.

## Quyết định còn mở
- Tần suất: 1 hay 2 lần/ngày.
- Giới hạn nhóm Facebook theo dõi cho mỗi Pro.
- Có gửi thông báo không, kênh nào (email trước).
- Tin cào nền có tính vào hạn mức lượt cào không (đề xuất: không).
- Quan hệ với việc xóa tin cũ (`.kiro/specs/job-retention/tasks.md`) để tin cào nền không bị dọn sớm.