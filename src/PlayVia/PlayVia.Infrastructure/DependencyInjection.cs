using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Hangfire;
using Hangfire.PostgreSql;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Extensions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Adapters;
using PlayVia.Infrastructure.Archives;
using PlayVia.Infrastructure.Authentication;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Monitoring;
using PlayVia.Infrastructure.Servers;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;
using PlayVia.Infrastructure.Storage;
using PlayVia.Infrastructure.Workspaces;
using Microsoft.AspNetCore.Identity;

namespace PlayVia.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = DatabaseConfiguration.GetConnectionString(configuration);
        services.AddDbContext<PlayViaDbContext>(options => options.UseNpgsql(connectionString));

        services.AddHangfire(hangfire => hangfire.UsePostgreSqlStorage(
            options => options.UseNpgsqlConnection(connectionString)));
        services.AddHangfireServer(options => options.Queues = ["emails", "servers", "default"]);

        services.Configure<SmtpEmailOptions>(
            configuration.GetSection(SmtpEmailOptions.SectionName));
        services.Configure<EmailConfirmationOptions>(
            configuration.GetSection(EmailConfirmationOptions.SectionName));
        services.Configure<IGDBOptions>(
            configuration.GetSection(IGDBOptions.SectionName));
        services.AddHttpClient(IGDBGameProvider.ApiClientName, client =>
        {
            client.BaseAddress = new Uri("https://api.igdb.com/v4/");
            client.Timeout = TimeSpan.FromSeconds(20);
        });
        services.AddHttpClient(IGDBGameProvider.OAuthClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddTransient<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IAuthService, IdentityAuthService>();
        services.AddScoped<IGameCatalogRepository, GameCatalogRepository>();
        services.AddScoped<IServerDefinitionRepository, ServerDefinitionRepository>();
        services.AddSingleton<IExternalGameProvider, IGDBGameProvider>();
        services.AddScoped<IRegistrationService, EmailFirstRegistrationService>();
        services.AddScoped<IPendingRegistrationCleanupJob, PendingRegistrationCleanupJob>();
        services.AddTransient<IRegistrationEmailJob, RegistrationEmailJob>();
        services.AddTransient<IPasswordResetEmailJob, PasswordResetEmailJob>();
        services.AddTransient<IPasswordChangedEmailJob, PasswordChangedEmailJob>();
        services.AddVersionUploadInfrastructure(configuration);
        services.AddServerLifecycleInfrastructure(configuration);
        services.AddScoped<IServerOperationDispatcher, HangfireServerOperationDispatcher>();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<PlayViaDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        return services;
    }

    // Storage paths and container settings are validated lazily on first use, so
    // environments that never upload (for example production before the upload
    // feature ships) start without them.
    public static IServiceCollection AddVersionUploadInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddVersionUploadPipeline(
            configuration.GetSection("VersionUpload:Limits").Get<PackageLimits>() ?? new PackageLimits(),
            configuration.GetSection("VersionUpload:SmokeTest").Get<SmokeTestPolicy>() ?? new SmokeTestPolicy());

        services.Configure<LocalStorageOptions>(configuration.GetSection(LocalStorageOptions.SectionName));
        services.Configure<ContainerRuntimeOptions>(configuration.GetSection(ContainerRuntimeOptions.SectionName));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IArtifactBlobStore, LocalFileSystemBlobStore>();
        services.AddSingleton<IWorkspaceProvider, LocalWorkspaceProvider>();
        services.AddSingleton<IPackageArchiveReader, ZipPackageArchiveReader>();
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<DockerEngineClient>();
        services.AddSingleton<IContainerRuntime, DockerComposeRuntime>();
        // Game monitor adapters: monitoring configuration is validated at upload.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IGameMonitor, MinecraftServerListPingMonitor>());
        services.AddScoped<IVersionUploadRepository, VersionUploadRepository>();
        services.AddScoped<IAdapterRegistryRepository, AdapterRegistryRepository>();
        services.AddSingleton<IComposeServiceReader, ComposeServiceReader>();
        services.AddScoped<DatabaseUploadProgressReporter>();
        services.AddScoped<IUploadProgressReporter>(provider =>
            provider.GetRequiredService<DatabaseUploadProgressReporter>());
        services.AddScoped<IVersionUploadStatusReader>(provider =>
            provider.GetRequiredService<DatabaseUploadProgressReporter>());
        return services;
    }

    // Server lifecycle, drafts, My Servers and monitoring. Requires
    // AddVersionUploadInfrastructure (storage, workspaces, container runtime).
    // The operation dispatcher is registered separately because it needs Hangfire.
    public static IServiceCollection AddServerLifecycleInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddServerLifecycle(
            configuration.GetSection(ServerLifecycleOptions.SectionName).Get<ServerLifecycleOptions>()
            ?? new ServerLifecycleOptions(),
            configuration.GetSection(ServerContentLimits.SectionName).Get<ServerContentLimits>()
            ?? new ServerContentLimits(),
            configuration.GetSection(ServerSessionOptions.SectionName).Get<ServerSessionOptions>()
            ?? new ServerSessionOptions(),
            configuration.GetSection(ServerFileOptions.SectionName).Get<ServerFileOptions>()
            ?? new ServerFileOptions());

        services.AddSingleton<IServerWorkspaceStore, LocalServerWorkspaceStore>();
        services.AddScoped<IServerLifecycleRepository, ServerLifecycleRepository>();
        services.AddScoped<IMyServersRepository, MyServersRepository>();
        services.AddScoped<IServerDraftRepository, ServerDraftRepository>();
        services.AddScoped<IServerOperationProgressReporter, DatabaseServerOperationProgressReporter>();
        services.AddScoped<IServerManagementRepository, ServerManagementRepository>();
        services.AddSingleton<IServerBackupService, MockServerBackupService>();
        services.AddSingleton<IServerUploadStore, LocalServerUploadStore>();
        services.AddScoped<ServerOperationJob>();
        return services;
    }
}
