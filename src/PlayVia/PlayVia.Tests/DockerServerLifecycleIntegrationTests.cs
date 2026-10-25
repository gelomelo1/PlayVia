using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Containers;

namespace PlayVia.Tests;

// The Test hosting mode against the real Docker daemon: create, observe,
// stop, start, re-attach from a fresh runtime (as after a restart) and delete.
public sealed class DockerServerLifecycleIntegrationTests
{
    private const string Compose =
        """
        services:
          game:
            image: busybox:latest
            command: ["sh", "-c", "mkdir -p /www && echo \"$$NAME $$PLAYERS\" > /www/index.html && httpd -f -p 8080 -h /www"]
            environment:
              NAME: "{{playvia.server-name}}"
              PLAYERS: "{{playvia.max-players}}"
            ports:
              - "8080:8080"
            healthcheck:
              test: ["CMD", "wget", "-q", "-O", "-", "http://127.0.0.1:8080/"]
              interval: 1s
              timeout: 2s
              retries: 30
        """;

    private const string Monitoring = """{"game":{"type":"fake-game","service":"game","port":8080}}""";

    private static bool ProjectExists(string project) =>
        DockerFactAttribute.Run("inspect", "--type", "container", $"{project}-game-1");

    [DockerFact]
    public async Task TestHostingRunsTheFullLifecycleWithDocker()
    {
        // Inside a Docker-outside-of-Docker dev container, published loopback
        // ports are reached through ContainerRuntime__ProbeHost (for example
        // host.docker.internal with Docker Desktop).
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1"
            });
        var versionId = await host.PublishVersionAsync(Monitoring, Compose);
        var accepted = await host.CreateServerAsync(versionId);
        var project = $"playvia-server-{accepted.ServerId:N}";

        try
        {
            await host.ExecuteAsync(accepted.OperationId);
            var created = await host.OperationAsync(accepted.OperationId);
            Assert.True(created.Status == ServerOperationStatus.Succeeded, $"{created.ErrorCode}: {created.ErrorMessage}");
            Assert.True(ProjectExists(project));

            var card = Assert.Single((await host.OverviewAsync()).Servers);
            Assert.Equal(ServerLifecycleStatus.Running, card.Status);
            Assert.Equal(MonitoringAvailability.Available, card.Monitoring.Container.Availability);
            Assert.True(card.Monitoring.Container.IsRunning);
            var endpoint = Assert.Single(host.GameMonitor.Endpoints);
            Assert.NotEqual(8080, endpoint.Port);

            var stop = await host.RequestAsync(accepted.ServerId, ServerOperationType.Stop);
            await host.ExecuteAsync(stop.OperationId);
            Assert.Equal(ServerOperationStatus.Succeeded, (await host.OperationAsync(stop.OperationId)).Status);
            Assert.Equal(ServerRuntimeState.Stopped, (await host.InstanceAsync(accepted.ServerId)).RuntimeState);

            var start = await host.RequestAsync(accepted.ServerId, ServerOperationType.Start);
            await host.ExecuteAsync(start.OperationId);
            Assert.Equal(ServerOperationStatus.Succeeded, (await host.OperationAsync(start.OperationId)).Status);

            // A new runtime instance knows nothing in memory; it re-attaches from the workspace.
            await using (var scope = host.CreateScope())
            {
                var fresh = ActivatorUtilities.CreateInstance<DockerComposeRuntime>(scope.ServiceProvider);
                var workspaces = scope.ServiceProvider.GetRequiredService<IServerWorkspaceStore>();
                await using var workspace = (await workspaces.OpenAsync(accepted.ServerId, default))!;
                var deployment = await fresh.AttachAsync(
                    new ContainerDeploymentRequest(accepted.ServerId, PackageConventions.ServerPurpose, workspace, "game", [8080]),
                    default);
                var status = await fresh.InspectAsync(deployment, default);
                Assert.Equal("running", Assert.Single(status.Services).State);
                var usage = await fresh.GetResourceUsageAsync(deployment, default);
                Assert.NotNull(usage.MemoryUsageBytes);
            }

            var delete = await host.RequestAsync(accepted.ServerId, ServerOperationType.Delete);
            await host.ExecuteAsync(delete.OperationId);
            var deleted = await host.OperationAsync(delete.OperationId);
            Assert.True(deleted.Status == ServerOperationStatus.Succeeded, $"{deleted.ErrorCode}: {deleted.ErrorMessage}");
            Assert.False(ProjectExists(project));
            Assert.False(Directory.Exists(Path.Combine(host.ServerDirectory, accepted.ServerId.ToString("N"))));
        }
        finally
        {
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }
}
