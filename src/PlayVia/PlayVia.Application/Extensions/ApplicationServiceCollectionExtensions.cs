using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Application.Services.Adapters.Minecraft;

namespace PlayVia.Application.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    // Registers the upload pipeline and its pure processing stages. The
    // infrastructure-backed contracts (storage, workspaces, archives, container
    // runtime, persistence, progress reporting) are registered by Infrastructure.
    public static IServiceCollection AddVersionUploadPipeline(
        this IServiceCollection services,
        PackageLimits limits,
        SmokeTestPolicy smokeTestPolicy)
    {
        limits.Validate();
        smokeTestPolicy.Validate();

        services.AddSingleton(limits);
        services.AddSingleton(smokeTestPolicy);
        services.AddSingleton<IUserManifestParser, UserManifestParser>();
        services.AddSingleton<IPlayViaTokenScanner, PlayViaTokenScanner>();
        services.AddSingleton<IPlayViaTokenRenderer, PlayViaTokenRenderer>();
        services.AddSingleton<IPackageTokenResolver, PackageTokenResolver>();
        services.AddSingleton<IManifestValueResolver, ManifestValueResolver>();
        services.AddSingleton<IPackageRenderer, PackageRenderer>();
        services.AddScoped<ISmokeTestRunner, SmokeTestRunner>();
        services.TryAddSingleton<IGameMonitorRegistry, GameMonitorRegistry>();
        services.AddGameAdapters();
        services.AddScoped<AdapterConfigurationValidator>();
        services.AddScoped<IVersionUploadPipeline, VersionUploadPipeline>();
        return services;
    }

    // Code implementations of the registered adapters. Idempotent, because both
    // the upload pipeline and the server lifecycle need them.
    public static IServiceCollection AddGameAdapters(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IGameAdapter, MinecraftAdapter>());
        services.TryAddSingleton<IGameAdapterRegistry, GameAdapterRegistry>();
        return services;
    }

    // Registers the server lifecycle (acceptance, pipeline, recovery), drafts,
    // the My Servers read side, deployment strategies and monitoring. The
    // runtime, workspace, persistence, dispatch and game-monitor adapters are
    // registered by Infrastructure. Requires AddVersionUploadPipeline for the
    // shared manifest and rendering stages.
    public static IServiceCollection AddServerLifecycle(
        this IServiceCollection services,
        ServerLifecycleOptions options,
        ServerContentLimits? contentLimits = null,
        ServerSessionOptions? sessionOptions = null,
        ServerFileOptions? fileOptions = null)
    {
        options.Validate();
        contentLimits ??= new ServerContentLimits();
        contentLimits.Validate();
        sessionOptions ??= new ServerSessionOptions();
        sessionOptions.Validate();
        fileOptions ??= new ServerFileOptions();
        fileOptions.Validate();

        services.AddSingleton(options);
        services.AddSingleton(contentLimits);
        services.AddSingleton(sessionOptions);
        services.AddSingleton(fileOptions);
        services.AddGameAdapters();
        services.AddSingleton<ServerCapabilityEvaluator>();
        services.AddSingleton<ServerMetricsCache>();
        services.AddScoped<IServerManagementService, ServerManagementService>();
        services.AddScoped<IServerContentService, ServerContentService>();
        services.AddScoped<IServerAdministrationService, ServerAdministrationService>();
        services.AddScoped<IServerMetricSamplingJob, ServerMetricSamplingJob>();
        services.AddScoped<IServerTerminalService, ServerTerminalService>();
        services.AddScoped<IServerConsoleService, ServerConsoleService>();
        services.AddScoped<IServerFileService, ServerFileService>();
        services.AddScoped<IServerMotdService, ServerMotdService>();
        services.AddSingleton<ServerTerminalSessions>();
        services.AddSingleton<ServerSessionRateLimiter>();
        services.TryAddSingleton<IGameMonitorRegistry, GameMonitorRegistry>();
        services.AddSingleton<ServerConfigurationResolver>();
        services.AddSingleton<IDeploymentStrategy, TestDeploymentStrategy>();
        services.AddSingleton<IDeploymentStrategy, LocalDeploymentStrategy>();
        services.AddSingleton<IDeploymentStrategy, ByocDeploymentStrategy>();
        services.AddSingleton<IDeploymentStrategy, PlayViaHostedDeploymentStrategy>();
        services.AddSingleton<IDeploymentStrategyResolver, DeploymentStrategyResolver>();
        services.AddSingleton<IContainerMonitor, RuntimeContainerMonitor>();
        services.AddSingleton<IServerMonitoringService, ServerMonitoringService>();
        services.AddScoped<GameMetadataLookup>();
        services.AddScoped<IServerLifecycleService, ServerLifecycleService>();
        services.AddScoped<IServerLifecyclePipeline, ServerLifecyclePipeline>();
        services.AddScoped<IServerOperationRecoveryJob, ServerOperationRecoveryJob>();
        services.AddScoped<IMyServersService, MyServersService>();
        services.AddScoped<IServerDraftService, ServerDraftService>();
        return services;
    }
}
