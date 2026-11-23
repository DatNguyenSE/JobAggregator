using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using JobAggregator.DataAccess.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Presentation;

public class WebSocketFunctions
{
    private readonly IServiceProvider _services = LambdaServices.Create();

    public Task<APIGatewayProxyResponse> ConnectHandler(APIGatewayProxyRequest request, ILambdaContext context) =>
        UpdateConnectionAsync(request, context, connect: true);

    public Task<APIGatewayProxyResponse> DisconnectHandler(APIGatewayProxyRequest request, ILambdaContext context) =>
        UpdateConnectionAsync(request, context, connect: false);

    private async Task<APIGatewayProxyResponse> UpdateConnectionAsync(
        APIGatewayProxyRequest request, ILambdaContext context, bool connect)
    {
        var connectionId = request.RequestContext.ConnectionId;
        try
        {
            using var scope = _services.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IJobRepository>();
            if (connect)
            {
                await repository.AddConnectionAsync(connectionId);
            }
            else
            {
                await repository.RemoveConnectionAsync(connectionId);
            }

            return new APIGatewayProxyResponse { StatusCode = 200, Body = connect ? "Connected" : "Disconnected" };
        }
        catch (Exception error)
        {
            context.Logger.LogLine($"WebSocket connection update failed for {connectionId}: {error}");
            return new APIGatewayProxyResponse { StatusCode = 500, Body = "Could not update connection." };
        }
    }
}
