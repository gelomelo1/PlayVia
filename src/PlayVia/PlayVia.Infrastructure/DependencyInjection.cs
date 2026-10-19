using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Hangfire;
using Hangfire.PostgreSql;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Authentication;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;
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
        services.AddHangfireServer(options => options.Queues = ["emails", "default"]);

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
}
