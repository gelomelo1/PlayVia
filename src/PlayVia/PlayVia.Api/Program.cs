using Microsoft.EntityFrameworkCore;
using PlayVia.Infrastructure;
using PlayVia.Infrastructure.Persistence;

var migrateDatabase = args.Contains("--migrate", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--migrate").ToArray());

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddDbContextCheck<PlayViaDbContext>("postgresql", tags: ["ready"]);

var app = builder.Build();

// Compose runs this as a separate one-shot container before starting the API.
if (migrateDatabase)
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
    await database.Database.MigrateAsync();
    return;
}

app.UseExceptionHandler();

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
