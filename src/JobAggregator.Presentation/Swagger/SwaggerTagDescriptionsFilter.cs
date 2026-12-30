using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace JobAggregator.Presentation.Swagger;

/// <summary>Names of the Swagger tags, shared by the endpoint groups and by the tag list below.</summary>
internal static class ApiTags
{
    public const string Vieclam24h = "Jobs - Vieclam24h";
    public const string Facebook = "Jobs - Facebook";
    public const string Tracking = "Jobs - Tracking & History";
    public const string UserProfile = "User Profile";
    public const string AccountSecurity = "Account Security";
    public const string ApplyByEmail = "Apply by email";
    public const string Admin = "Admin Management";
    public const string Maintenance = "System Maintenance";
}

/// <summary>Fixes the order of the tags in the Swagger UI and describes each one.</summary>
public class SwaggerTagDescriptionsFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        // A set that keeps the order in which the tags are added below.
        swaggerDoc.Tags = new HashSet<OpenApiTag>
        {
            new() { Name = ApiTags.Vieclam24h, Description = "Thu thập và tìm kiếm việc làm từ sàn Vieclam24h theo từ khóa và khu vực" },
            new() { Name = ApiTags.Facebook, Description = "Thu thập và tìm kiếm việc làm từ các hội nhóm Facebook tuyển dụng" },
            new() { Name = ApiTags.Tracking, Description = "Tìm trên mọi nguồn, theo dõi tiến độ lượt cào, lịch sử, thống kê và trạng thái ứng tuyển" },
            new() { Name = ApiTags.UserProfile, Description = "Thông tin cá nhân, trạng thái gói cước (Free/Pro) và hạn mức sử dụng hiện tại" },
            new() { Name = ApiTags.AccountSecurity, Description = "Bảo mật tài khoản, xác thực danh tính và liên kết tài khoản Google" },
            new() { Name = ApiTags.ApplyByEmail, Description = "Mẫu thư, CV, kết nối Gmail và gửi thư ứng tuyển" },
            new() { Name = ApiTags.Admin, Description = "Quản trị người dùng, khóa/mở khóa tài khoản, phân phối gói cước và điều chỉnh chính sách" },
            new() { Name = ApiTags.Maintenance, Description = "Bảo trì hệ thống và chạy database migration (chỉ có ở Development)" }
        };
    }
}
