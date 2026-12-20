using JobAggregator.BusinessLogic;
using JobAggregator.DataAccess;
using JobAggregator.Presentation.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobAggregator.Presentation;

internal static class LambdaServices
{
    public static IServiceProvider Create(Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddRuntimeSecrets().Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDataAccess(configuration);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>Services for a function that must not reach the database: no data access is registered at all.</summary>
    public static IServiceProvider CreateFetchOnly()
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddRuntimeSecrets().Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddFetchServices();
        return services.BuildServiceProvider();
    }
}
