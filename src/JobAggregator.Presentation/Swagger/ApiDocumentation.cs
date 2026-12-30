using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace JobAggregator.Presentation.Swagger;

/// <summary>Swagger for the API. The UI is only served in Development (<see cref="UseApiDocumentation"/>).</summary>
internal static class ApiDocumentation
{
    private const string DocumentName = "v1";
    private const string BearerScheme = "Bearer";

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc(DocumentName, new OpenApiInfo
            {
                Title = "Job Aggregator API",
                Version = DocumentName,
                Description = "Tài liệu và công cụ thử nghiệm API cho Job Aggregator MVP, chia theo nhóm nghiệp vụ."
            });

            // An HTTP bearer scheme: the "Authorize" dialog takes the token alone and Swagger adds "Bearer ".
            options.AddSecurityDefinition(BearerScheme, new OpenApiSecurityScheme
            {
                Description = "Dán access token của Cognito (không kèm chữ \"Bearer\"). Ở local có thể dùng token thử, ví dụ dev-admin.",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });
            // Every operation uses that scheme (no scopes).
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(BearerScheme, document)] = []
            });

            // Order and description of each tag in the Swagger UI.
            options.DocumentFilter<SwaggerTagDescriptionsFilter>();
        });
        return services;
    }

    /// <summary>Serves the Swagger document and UI at /swagger and sends "/" there.</summary>
    public static void UseApiDocumentation(this WebApplication app)
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint($"/swagger/{DocumentName}/swagger.json", "Job Aggregator API v1");
            options.RoutePrefix = "swagger";
            options.DocExpansion(DocExpansion.List);
            options.EnableFilter();
            options.DisplayRequestDuration();
        });
        app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
    }
}
