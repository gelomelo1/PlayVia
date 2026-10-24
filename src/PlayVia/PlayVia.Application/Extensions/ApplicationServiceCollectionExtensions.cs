using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;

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
        services.AddScoped<IVersionUploadPipeline, VersionUploadPipeline>();
        return services;
    }
}
