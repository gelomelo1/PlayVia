using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

// Runs only when a Docker daemon with Compose is reachable (and the busybox
// image can be pulled). Set PLAYVIA_SKIP_DOCKER_TESTS=1 to skip explicitly.
public sealed class DockerFactAttribute : FactAttribute
{
    private static readonly Lazy<string?> UnavailableReason = new(CheckDocker);

    public DockerFactAttribute()
    {
        Skip = UnavailableReason.Value;
    }

    private static string? CheckDocker()
    {
        if (Environment.GetEnvironmentVariable("PLAYVIA_SKIP_DOCKER_TESTS") == "1")
        {
            return "Skipped by PLAYVIA_SKIP_DOCKER_TESTS=1.";
        }

        return Run("version", "--format", "{{.Server.Version}}") && Run("compose", "version")
            ? null
            : "Docker or Docker Compose is not available.";
    }

    internal static bool Run(params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info)!;
            process.StandardOutput.ReadToEnd();
            process.StandardError.ReadToEnd();
            return process.WaitForExit(30_000) && process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public sealed class DockerSmokeTestIntegrationTests
{
    private static readonly Guid Owner = Guid.Parse("0199EF20-0000-7000-8000-0000000000C1");

    private const string Manifest =
        """
        {
          "fields": [ { "id": "greeting", "label": "Greeting", "type": "text", "default": "hello", "section": "Basic" } ]
        }
        """;

    private static string Compose(string extra = "", string healthcheck = HealthCheck) =>
        """
        services:
          web:
            image: busybox:latest
            command: ["sh", "-c", "mkdir -p /www && echo '{{playvia.greeting}}' > /www/index.html && httpd -f -p 8080 -h /www"]
            ports:
              - "8080:8080"
        @@HEALTH@@@@EXTRA@@
        """.Replace("@@HEALTH@@", healthcheck).Replace("@@EXTRA@@", extra);

    private const string HealthCheck =
        """
            healthcheck:
              test: ["CMD", "wget", "-q", "-O", "-", "http://127.0.0.1:8080/"]
              interval: 1s
              timeout: 2s
              retries: 30
        """;

    private static UploadPipelineHost CreateHost()
    {
        var host = UploadPipelineHost.Create(services =>
            services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)));
        return host;
    }

    private static async Task<Guid> AddDefinitionAsync(UploadPipelineHost host)
    {
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var definition = new PlayVia.Domain.Entities.ServerDefinition
        {
            OwnerUserId = Owner,
            Name = "n",
            Slug = "n",
            Description = "d"
        };
        database.ServerDefinitions.Add(definition);
        await database.SaveChangesAsync();
        return definition.Id;
    }

    private static async Task<VersionUploadResult> UploadAsync(
        UploadPipelineHost host,
        Guid definitionId,
        string compose,
        ReadinessProbe probe)
    {
        using var archive = ZipBuilder.Create(("docker-compose.yml", compose));
        await using var scope = host.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IVersionUploadPipeline>().UploadAsync(
            UploadPipelineHost.CreateRequest(archive, Owner, definitionId, manifest: Manifest, probe: probe,
                values: new Dictionary<string, JsonElement> { ["greeting"] = JsonSerializer.SerializeToElement("hi there") }),
            default);
    }

    private static string DockerOutput(params string[] arguments)
    {
        var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output.Trim();
    }

    private static string[] Leftovers(Guid operationId)
    {
        var filter = $"label=com.playvia.operation={operationId:N}";
        return
        [
            .. DockerOutput("ps", "-a", "--filter", filter, "--format", "{{.ID}}").Split('\n', StringSplitOptions.RemoveEmptyEntries),
            .. DockerOutput("network", "ls", "--filter", $"name=playvia-validation-{operationId:N}", "--format", "{{.ID}}").Split('\n', StringSplitOptions.RemoveEmptyEntries)
        ];
    }

    [DockerFact]
    public async Task RendersStartsVerifiesHealthAndRemovesTheRealDeployment()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host);

        var result = await UploadAsync(
            host,
            definitionId,
            Compose(),
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "web", Timeout: TimeSpan.FromSeconds(90)));

        Assert.True(result.Succeeded, result.ErrorMessage + string.Join("; ", result.Issues.Select(issue => issue.Message)));
        Assert.Empty(Leftovers(result.OperationId));
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
        await using var scope = host.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerDefinitionVersions.ToListAsync());
    }

    [DockerFact]
    public async Task RejectsPrivilegedPackagesWithoutStartingAnyContainer()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host);

        var result = await UploadAsync(
            host,
            definitionId,
            Compose(extra: "\n    privileged: true\n    container_name: fixed"),
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "web"));

        Assert.False(result.Succeeded);
        Assert.Equal("compose_policy_violation", result.ErrorCode);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("privileged"));
        Assert.Contains(result.Issues, issue => issue.Message.Contains("container_name"));
        Assert.Empty(Leftovers(result.OperationId));
        Assert.Empty(host.PublishedBlobs());
    }

    [DockerFact]
    public async Task ServicesWithoutAHealthCheckAreNotReportedAsReady()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host);

        var result = await UploadAsync(
            host,
            definitionId,
            Compose(healthcheck: ""),
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "web", Timeout: TimeSpan.FromSeconds(60)));

        Assert.False(result.Succeeded);
        Assert.Equal("smoke_test_not_ready", result.ErrorCode);
        Assert.Contains("could not be verified", result.ErrorMessage);
        Assert.Empty(Leftovers(result.OperationId));
        Assert.Empty(host.PublishedBlobs());
    }

    [DockerFact]
    public async Task ReadinessTimeoutStillCleansUp()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host);
        var failing = HealthCheck.Replace("http://127.0.0.1:8080/", "http://127.0.0.1:9/");

        var result = await UploadAsync(
            host,
            definitionId,
            Compose(healthcheck: failing.Replace("retries: 30", "retries: 100")),
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "web", Timeout: TimeSpan.FromSeconds(6)));

        Assert.False(result.Succeeded);
        Assert.Equal("smoke_test_not_ready", result.ErrorCode);
        Assert.Empty(Leftovers(result.OperationId));
    }
}
