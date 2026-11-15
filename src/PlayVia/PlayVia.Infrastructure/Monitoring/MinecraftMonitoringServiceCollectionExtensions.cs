using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Monitoring;

public static class MinecraftMonitoringServiceCollectionExtensions
{
    // The Minecraft Server List Ping monitor behind IGameMonitor.
    public static IServiceCollection AddMinecraftMonitoring(this IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IGameMonitor, MinecraftServerListPingMonitor>());
        return services;
    }
}
