using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace JobAggregator.Presentation.Swagger;

public class SwaggerTagDescriptionsFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        swaggerDoc.Tags = new List<OpenApiTag>
        {
            new() { Name = "Jobs - Vieclam24h", Description = "Thu thập và tìm kiếm việc làm từ sàn Vieclam24h theo từ khóa và khu vực" },
            new() { Name = "Jobs - Facebook", Description = "Thu thập và tìm kiếm việc làm từ các hội nhóm Facebook tuyển dụng" },
            new() { Name = "Jobs - Tracking & History", Description = "Theo dõi tiến độ cào tin thời gian thực, xem lịch sử và quản lý nhóm" },
            new() { Name = "User Profile", Description = "Thông tin cá nhân, trạng thái gói cước (Free/Pro) và hạn mức sử dụng hiện tại" },
            new() { Name = "Account Security", Description = "Bảo mật tài khoản, xác thực danh tính và liên kết tài khoản Google" },
            new() { Name = "Admin Management", Description = "Quản trị người dùng, khóa/mở khóa tài khoản, phân phối gói cước và điều chỉnh chính sách" },
            new() { Name = "System Maintenance", Description = "Bảo trì hệ thống và chạy database migration (Chỉ khả dụng ở Local/Development)" }
        };
    }
}
