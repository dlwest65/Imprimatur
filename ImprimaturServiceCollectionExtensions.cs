using Fabric.Imprimatur.Data;
using Fabric.Imprimatur.Services;
using Fabric.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace Fabric.Imprimatur;

public static class ImprimaturServiceCollectionExtensions
{
    public static IServiceCollection AddImprimaturServices(this IServiceCollection services)
    {
        services.AddSingleton<ImprimaturRepository>();
        services.AddSingleton<IImprimaturService>(sp =>
            new ImprimaturService(
                sp.GetRequiredService<ImprimaturRepository>(),
                sp.GetService<ITelemetrySink>()));

        services.AddSingleton<ApiKeyRepository>();
        services.AddSingleton<IApiKeyService>(sp =>
            new ApiKeyService(
                sp.GetRequiredService<ApiKeyRepository>(),
                sp.GetService<ITelemetrySink>()));

        return services;
    }
}
