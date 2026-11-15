using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services.Adapters.Minecraft;

public static class MinecraftServiceCollectionExtensions
{
    // The Minecraft: Java Edition adapter behind IGameAdapter and its sub-interfaces.
    public static IServiceCollection AddMinecraftAdapter(this IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IGameAdapter, MinecraftAdapter>());
        return services;
    }
}
