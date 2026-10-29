using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using PlayVia.Infrastructure;
using PlayVia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Net;
using System.Threading.RateLimiting;
using PlayVia.Infrastructure.Authentication;
using Hangfire;
using PlayVia.Api.Extensions;
using PlayVia.Api.Middleware;
using PlayVia.Api.Realtime;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Services;

var migrateDatabase = args.Contains("--migrate", StringComparer.Ordinal);
var reseedDevelopmentData = args.Contains("--reseed-dev-data", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(
    args.Where(arg => arg != "--migrate" && arg != "--reseed-dev-data").ToArray());
var cookieSecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

builder.Services
    .AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    })
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddOpenApi(options =>
{
    // The WebSocket session frames are not REST operations; their schemas are
    // published as components so the generated client can type them.
    options.AddDocumentTransformer(async (document, context, cancellationToken) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        foreach (var type in new[] { typeof(ServerSessionClientMessage), typeof(ServerSessionServerMessage) })
        {
            document.Components.Schemas[type.Name] = await context.GetOrCreateSchemaAsync(type, null, cancellationToken);
        }
    });
    options.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonTypeInfo.Type == typeof(CreateServerConfigFieldDto) ||
            context.JsonTypeInfo.Type == typeof(CreateServerSelectOptionDto))
        {
            if (schema.Properties?.ContainsKey("value") == true)
            {
                schema.Properties["value"] = context.JsonTypeInfo.Type == typeof(CreateServerConfigFieldDto)
                    ? new OpenApiSchema
                    {
                        Type = JsonSchemaType.String |
                               JsonSchemaType.Number |
                               JsonSchemaType.Boolean |
                               JsonSchemaType.Array,
                        Items = new OpenApiSchema
                        {
                            Type = JsonSchemaType.String | JsonSchemaType.Number
                        }
                    }
                    : new OpenApiSchema
                    {
                        Type = JsonSchemaType.String | JsonSchemaType.Number | JsonSchemaType.Boolean
                    };
            }
        }

        // Server DTOs are serialized as plain JSON numbers; describe them as such
        // instead of the default "number or numeric string".
        if (context.JsonTypeInfo.Type.Namespace == typeof(ServerCardDto).Namespace)
        {
            foreach (var property in schema.Properties?.Values.OfType<OpenApiSchema>() ?? [])
            {
                if (property.Type is { } type &&
                    (type.HasFlag(JsonSchemaType.Integer) || type.HasFlag(JsonSchemaType.Number)) &&
                    type.HasFlag(JsonSchemaType.String))
                {
                    property.Type = type & ~JsonSchemaType.String;
                    property.Pattern = null;
                }
            }
        }

        if (context.JsonTypeInfo.Type != typeof(GameSummaryDto) &&
            context.JsonTypeInfo.Type != typeof(GameDetailsDto) &&
            context.JsonTypeInfo.Type != typeof(ServerDefinitionSummaryDto))
        {
            return Task.CompletedTask;
        }

        foreach (var propertyName in new[]
                 {
                     "officialDefinitionCount",
                     "communityDefinitionCount",
                     "publishedVersionsCount"
                 })
        {
            if (schema.Properties?.TryGetValue(propertyName, out var property) == true &&
                property is OpenApiSchema mutableProperty)
            {
                mutableProperty.Type = JsonSchemaType.Integer;
                mutableProperty.Format = "int32";
                mutableProperty.Pattern = null;
            }
        }

        return Task.CompletedTask;
    });
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<RequestAbortedExceptionHandler>();
builder.Services.AddExceptionHandler<ExternalGameProviderExceptionHandler>();
builder.Services.AddExceptionHandler<ServerRequestExceptionHandler>();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var value in builder.Configuration
                 .GetSection("ForwardedHeaders:KnownProxies")
                 .Get<string[]>() ?? [])
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            continue;
        }

        if (!IPAddress.TryParse(value, out var proxyAddress))
        {
            throw new InvalidOperationException(
                "ForwardedHeaders:KnownProxies contains an invalid IP address.");
        }

        options.KnownProxies.Add(proxyAddress);
    }
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddIpPolicy(options, "registration-start", 5, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "registration-resend", 3, TimeSpan.FromMinutes(15));
    AddIpPolicy(options, "registration-verify", 20, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "registration-complete", 10, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "display-name-availability", 30, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "login", 10, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "password-reset-request", 5, TimeSpan.FromMinutes(1));
    AddIpPolicy(options, "password-reset-complete", 10, TimeSpan.FromMinutes(1));
    // Game console commands, per signed-in user.
    options.AddPolicy("server-console", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.GetUserId()?.ToString() ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
var dataProtectionKeyPath = builder.Configuration["DataProtection:KeyPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeyPath))
{
    builder.Services.AddDataProtection()
        .SetApplicationName("PlayVia")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeyPath));
}

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "PlayVia.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});
builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "PlayVia.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<ServerTerminalSessionHandler>();
builder.Services.AddScoped<ServerConsoleSessionHandler>();
builder.Services.AddScoped<IGameService, GameService>();
builder.Services.AddScoped<IServerDefinitionService, ServerDefinitionService>();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PlayViaDbContext>("postgresql", tags: ["ready"]);

var app = builder.Build();

if (reseedDevelopmentData)
{
    if (!app.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            "--reseed-dev-data is only allowed in the Development environment.");
    }

    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    await PlatformUserProvisioner.EnsureExistsAsync(
        userManager,
        app.Configuration["Email:Smtp:FromAddress"]);
    await DevelopmentSampleDataSeeder.ResetAsync(scope.ServiceProvider);
    return;
}

// Compose runs this as a separate one-shot container before starting the API.
if (migrateDatabase)
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
    await database.Database.MigrateAsync();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    await PlatformUserProvisioner.EnsureExistsAsync(
        userManager,
        app.Configuration["Email:Smtp:FromAddress"]);
    if (app.Environment.IsDevelopment())
    {
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);
    }

    return;
}

HangfireRecurringJobs.Register(
    app.Services.GetRequiredService<IRecurringJobManager>(),
    app.Configuration);
app.UseForwardedHeaders();
app.UseExceptionHandler();
// Real-time console sessions; keep-alive pings detect dead connections.
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
app.UseAuthentication();
// After authentication so per-user policies can partition by the signed-in user.
app.UseRateLimiter();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = string.Empty;
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "PlayVia.Api v1");
    });
}

// HTTPS terminates at the deployment's external reverse proxy.
app.MapControllers();

app.Run();

static void AddIpPolicy(
    RateLimiterOptions options,
    string policyName,
    int permitLimit,
    TimeSpan window)
{
    options.AddPolicy(policyName, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
}
