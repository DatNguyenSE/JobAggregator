using JobAggregator.DataAccess;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Presentation;

internal static class LambdaServices
{
    public static IServiceProvider Create(Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDataAccess(configuration);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
