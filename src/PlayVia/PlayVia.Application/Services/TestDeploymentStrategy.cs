using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Test hosting: the server runs as a container deployment on the machine that
// runs the backend. All container work goes through IContainerRuntime, so no
// Docker specifics appear here. The deployment is named after the instance, so
// repeating any step reuses the same deployment instead of duplicating it.
//
// Package files are re-read from content-addressed storage and verified against
// their recorded hashes before the user's configuration is rendered into a
// durable per-instance workspace.
public sealed partial class TestDeploymentStrategy(
    IContainerRuntime runtime,
    IServerWorkspaceStore serverWorkspaces,
    IWorkspaceProvider workspaces,
    IArtifactBlobStore blobStore,
    IPlayViaTokenScanner scanner,
    IPackageRenderer renderer,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<TestDeploymentStrategy> logger) : IDeploymentStrategy
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public HostingMode HostingMode => HostingMode.Test;

    public string? UnavailableReason => options.TestHostingEnabled
        ? null
        : "Test hosting is not enabled on this PlayVia installation.";

    public string? RuntimeAccessUnavailableReason => UnavailableReason;

    public async Task<ServerDeploymentHandle> CreateAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken)
    {
        await onStage(ServerOperationStage.PreparingArtifacts, cancellationToken);
        var (source, files, scans) = await PrepareSourceAsync(context, cancellationToken);
        await using (source)
        {
            await onStage(ServerOperationStage.ApplyingConfiguration, cancellationToken);
            var target = await serverWorkspaces.CreateAsync(context.ServerInstanceId, cancellationToken);
            await using (target)
            {
                await RenderAsync(context, source, target, files, scans, cancellationToken);

                await onStage(ServerOperationStage.CreatingContainer, cancellationToken);
                var deployment = await RunAsync(
                    context.ServerInstanceId,
                    DeploymentFailureKind.CreateFailed,
                    () => runtime.CreateAsync(Request(context.ServerInstanceId, target, context.Readiness), cancellationToken));
                var volumes = await RunAsync(
                    context.ServerInstanceId,
                    DeploymentFailureKind.CreateFailed,
                    () => runtime.ListVolumesAsync(deployment, cancellationToken));
                return Handle(deployment, volumes);
            }
        }
    }

    // The configuration is rendered into a disposable copy first, so invalid
    // values never replace the server's files. Recreation reuses the instance's
    // deployment name, so Compose reattaches its named volumes; the volume set
    // is compared before and after and a missing volume fails the operation.
    public async Task<ServerDeploymentHandle> ReconfigureAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken)
    {
        var reference = new ServerRuntimeReference(context.ServerInstanceId, HostingMode, null, context.Readiness);
        var existing = await AttachAsync(reference, createIfMissing: false, cancellationToken);
        var before = await RunAsync(
            context.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.ListVolumesAsync(existing, cancellationToken));

        await onStage(ServerOperationStage.PreparingArtifacts, cancellationToken);
        var (source, files, scans) = await PrepareSourceAsync(context, cancellationToken);
        await using (source)
        {
            await onStage(ServerOperationStage.ApplyingConfiguration, cancellationToken);
            await using (var check = await workspaces.CreateAsync(
                             context.OperationId, PackageConventions.RenderedPurpose, cancellationToken))
            {
                await RenderAsync(context, source, check, files, scans, cancellationToken);
            }

            var target = await serverWorkspaces.CreateAsync(context.ServerInstanceId, cancellationToken);
            await using (target)
            {
                await RenderAsync(context, source, target, files, scans, cancellationToken);

                await onStage(ServerOperationStage.CreatingContainer, cancellationToken);
                var deployment = await RunAsync(
                    context.ServerInstanceId,
                    DeploymentFailureKind.CreateFailed,
                    () => runtime.RecreateAsync(Request(context.ServerInstanceId, target, context.Readiness), cancellationToken));
                var after = await RunAsync(
                    context.ServerInstanceId,
                    DeploymentFailureKind.RuntimeUnavailable,
                    () => runtime.ListVolumesAsync(deployment, cancellationToken));
                if (before.Except(after, StringComparer.Ordinal).Any())
                {
                    logger.LogError(
                        "Server {ServerId} lost volumes on recreation: before {Before}, after {After}.",
                        context.ServerInstanceId,
                        before,
                        after);
                    throw new DeploymentException(
                        DeploymentFailureKind.StorageMismatch,
                        "The recreated server is not attached to all of its previous storage. Its data was not deleted; contact support before starting it.");
                }

                return Handle(deployment, after);
            }
        }
    }

    private async Task<(IWorkspaceDirectory Source, List<PackageFile> Files, List<PackageFileScan> Scans)> PrepareSourceAsync(
        ServerDeploymentContext context,
        CancellationToken cancellationToken)
    {
        if (context.Files.Count == 0)
        {
            throw new DeploymentException(
                DeploymentFailureKind.MissingArtifacts,
                "This server definition version has no package files. Choose another version.");
        }

        var source = await workspaces.CreateAsync(
            context.OperationId, PackageConventions.SourcePurpose, cancellationToken);
        try
        {
            var files = new List<PackageFile>(context.Files.Count);
            var scans = new List<PackageFileScan>(context.Files.Count);
            foreach (var file in context.Files)
            {
                var content = await ReadVerifiedAsync(context, file, cancellationToken);
                await using (var output = await source.CreateAsync(file.Path, cancellationToken))
                {
                    await output.WriteAsync(content, cancellationToken);
                }

                files.Add(new PackageFile(file.Path, file.SizeBytes));
                scans.Add(new PackageFileScan(file.Path, scanner.Scan(content)));
            }

            return (source, files, scans);
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }

    private async Task RenderAsync(
        ServerDeploymentContext context,
        IWorkspaceDirectory source,
        IWorkspaceDirectory target,
        IReadOnlyList<PackageFile> files,
        IReadOnlyList<PackageFileScan> scans,
        CancellationToken cancellationToken)
    {
        var rendering = await renderer.RenderAsync(
            source,
            target,
            files,
            scans,
            context.ResolvedManifest,
            context.TokenValues,
            cancellationToken);
        if (!rendering.IsValid)
        {
            logger.LogWarning(
                "Rendering server {ServerId} for operation {OperationId} produced {Count} issues.",
                context.ServerInstanceId,
                context.OperationId,
                rendering.Issues.Count);
            throw new DeploymentException(
                DeploymentFailureKind.InvalidConfiguration,
                "The configuration could not be applied to the server files. Contact the server definition's publisher.");
        }
    }

    private ServerDeploymentHandle Handle(ContainerDeployment deployment, IReadOnlyList<string> volumes) =>
        new(
            deployment.ProjectName,
            JsonSerializer.Serialize(
                new
                {
                    runtime = "container",
                    deployment = deployment.ProjectName,
                    // The managed volumes that hold the server's persistent data.
                    volumes,
                    createdAt = timeProvider.GetUtcNow()
                },
                JsonOptions));

    public async Task StartAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.StartFailed,
            async () =>
            {
                // The game never runs next to a maintenance container on the same storage.
                await runtime.StopMaintenanceAsync(deployment, cancellationToken);
                await runtime.StartExistingAsync(deployment, cancellationToken);
                return true;
            });
    }

    public async Task StartMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        var storage = await GetStorageAsync(server, cancellationToken);
        if (storage.Running)
        {
            throw new DeploymentException(
                DeploymentFailureKind.StartFailed, "The server is running. Stop it before starting maintenance mode.");
        }

        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.StartFailed,
            async () =>
            {
                await runtime.StartMaintenanceAsync(deployment, storage.Service, cancellationToken);
                return true;
            });
    }

    public async Task StopMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.StopFailed,
            async () =>
            {
                await runtime.StopMaintenanceAsync(deployment, cancellationToken);
                return true;
            });
    }

    public async Task WaitUntilReadyAsync(
        ServerRuntimeReference server,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        if (server.Readiness.Service is { } service)
        {
            // The service's own health check is preferred: it needs no network
            // path from PlayVia to the container. Otherwise the game port must
            // accept TCP connections.
            var initial = await RunAsync(
                server.ServerInstanceId,
                DeploymentFailureKind.NotReady,
                () => runtime.InspectAsync(deployment, cancellationToken));
            var declaresHealthCheck = initial.Services.Any(item =>
                item.Service == service && item.Health != ContainerHealth.None);
            ReadinessProbe? probe = declaresHealthCheck
                ? new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, service)
                : server.Readiness.Port is { } port
                    ? new ReadinessProbe(ReadinessProbeKind.Tcp, service, port)
                    : null;
            if (probe is not null)
            {
                await RunAsync(
                    server.ServerInstanceId,
                    DeploymentFailureKind.NotReady,
                    async () =>
                    {
                        await runtime.WaitUntilReadyAsync(deployment, probe, timeout, cancellationToken);
                        return true;
                    },
                    notReadyMessage: ReadinessMessage(timeout));
                return;
            }
        }

        // Without a declared service the limited criterion is used: every
        // service is running and none reports an unhealthy or pending health check.
        using var deadline = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            while (true)
            {
                var status = await RunAsync(
                    server.ServerInstanceId,
                    DeploymentFailureKind.NotReady,
                    () => runtime.InspectAsync(deployment, linked.Token));
                if (status.Services.FirstOrDefault(item => item.State is "exited" or "dead") is { } exited)
                {
                    throw new DeploymentException(
                        DeploymentFailureKind.Exited,
                        exited.ExitCode is { } code
                            ? $"The server stopped while starting (exit code {code})."
                            : "The server stopped while starting.");
                }

                if (status.Services.Count > 0 && status.Services.All(item =>
                        item.State == "running" && item.Health is ContainerHealth.None or ContainerHealth.Healthy))
                {
                    return;
                }

                if (status.Services.Any(item => item.Health == ContainerHealth.Unhealthy))
                {
                    throw new DeploymentException(
                        DeploymentFailureKind.NotReady,
                        "The server reported itself unhealthy while starting.");
                }

                await Task.Delay(TimeSpan.FromSeconds(2), timeProvider, linked.Token);
            }
        }
        catch (OperationCanceledException) when (
            deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new DeploymentException(DeploymentFailureKind.NotReady, ReadinessMessage(timeout));
        }
    }

    public async Task StopAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.StopFailed,
            async () =>
            {
                await runtime.StopAsync(deployment, cancellationToken);
                return true;
            });
    }

    public async Task<ServerRuntimeObservation> InspectAsync(
        ServerRuntimeReference server,
        bool includeResourceUsage,
        CancellationToken cancellationToken)
    {
        var observedAt = timeProvider.GetUtcNow();
        var workspace = await serverWorkspaces.OpenAsync(server.ServerInstanceId, cancellationToken);
        if (workspace is null)
        {
            return new ServerRuntimeObservation(false, [], null, observedAt);
        }

        ContainerDeploymentStatus status;
        ContainerDeployment deployment;
        await using (workspace)
        {
            deployment = await RunAsync(
                server.ServerInstanceId,
                DeploymentFailureKind.RuntimeUnavailable,
                () => runtime.AttachAsync(Request(server.ServerInstanceId, workspace, server.Readiness), cancellationToken));
            status = await RunAsync(
                server.ServerInstanceId,
                DeploymentFailureKind.RuntimeUnavailable,
                () => runtime.InspectAsync(deployment, cancellationToken));
        }

        var services = status.Services
            .Select(item => new ServerServiceObservation(
                item.Service,
                item.State,
                item.Health,
                item.PublishedLoopbackPorts
                    .Select(port => new ServerEndpoint(port.Key, status.EndpointHost, port.Value))
                    .ToArray(),
                item.ExitCode))
            .ToArray();

        ContainerResourceUsage? usage = null;
        if (includeResourceUsage && services.Any(item => item.IsRunning))
        {
            try
            {
                usage = await runtime.GetResourceUsageAsync(deployment, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Resource usage is optional monitoring data; its absence is reported as null.
                logger.LogDebug(exception, "Resource usage of server {ServerId} is unavailable.", server.ServerInstanceId);
            }
        }

        return new ServerRuntimeObservation(services.Length > 0, services, usage, observedAt);
    }

    public async Task DeleteAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        // Removal works by deployment name, so it also succeeds for a partial
        // deployment whose workspace content is gone.
        var deployment = await AttachAsync(server, createIfMissing: true, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RemoveFailed,
            async () =>
            {
                await runtime.RemoveAsync(deployment, cancellationToken);
                return true;
            });

        try
        {
            await serverWorkspaces.DeleteAsync(server.ServerInstanceId, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "The files of server {ServerId} could not be removed.", server.ServerInstanceId);
            throw new DeploymentException(
                DeploymentFailureKind.RemoveFailed,
                "The server's files could not be removed. Try deleting the server again.",
                innerException: exception);
        }
    }

    public async Task StopAsync(
        ServerRuntimeReference server,
        ShutdownMode mode,
        TimeSpan gracePeriod,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.StopFailed,
            async () =>
            {
                if (mode == ShutdownMode.Immediate)
                {
                    await runtime.KillAsync(deployment, cancellationToken);
                }
                else
                {
                    await runtime.StopAsync(deployment, gracePeriod, cancellationToken);
                }

                return true;
            });
    }

    public async Task<ContainerCommandResult> ExecuteAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.ExecAsync(deployment, service, arguments, timeout, cancellationToken));
    }

    // A running service executes the command itself; a stopped one gets a
    // temporary container with the same volumes.
    public async Task<ContainerCommandResult> RunUtilityAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        var status = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.InspectAsync(deployment, cancellationToken));
        var running = status.Services.Any(item => item.Service == service && item.State == "running");
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => running
                ? runtime.ExecAsync(deployment, service, arguments, timeout, cancellationToken)
                : runtime.RunUtilityAsync(deployment, service, arguments, timeout, cancellationToken));
    }

    public async Task<string> ReadLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.ReadLogsAsync(deployment, service, tail, timeout, cancellationToken));
    }

    public async Task<IInteractiveProcess> FollowLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.FollowLogsAsync(deployment, service, tail, cancellationToken));
    }

    public async Task<ServerShell> OpenShellAsync(
        ServerRuntimeReference server,
        IReadOnlyList<string> shell,
        string? user,
        TerminalSize size,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        var status = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.InspectAsync(deployment, cancellationToken));
        var running = status.Services.Where(item => item.State == "running").Select(item => item.Service).ToArray();
        var service = server.Readiness.Service is { } main && running.Contains(main, StringComparer.Ordinal)
            ? main
            : running.Order(StringComparer.Ordinal).FirstOrDefault();
        var maintenance = false;
        if (service is null)
        {
            maintenance = await RunAsync(
                server.ServerInstanceId,
                DeploymentFailureKind.RuntimeUnavailable,
                () => runtime.IsMaintenanceRunningAsync(deployment, cancellationToken));
            service = maintenance
                ? (await GetStorageAsync(server, cancellationToken)).Service
                : throw new DeploymentException(DeploymentFailureKind.CommandFailed, "No container of this server is running.");
        }

        var process = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.StartTerminalAsync(deployment, service, shell, user, size, cancellationToken, maintenance));
        return new ServerShell(maintenance ? $"{service} (maintenance)" : service, process);
    }

    // The main service whether or not it runs: file management also works on
    // a stopped server, through a temporary container with the same volumes.
    public async Task<ServerStorage> GetStorageAsync(ServerRuntimeReference server, CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        var status = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.InspectAsync(deployment, cancellationToken));
        var services = status.Services.Select(item => item.Service).ToArray();
        var service = server.Readiness.Service is { } main && services.Contains(main, StringComparer.Ordinal)
            ? main
            : services.Order(StringComparer.Ordinal).FirstOrDefault()
              ?? throw new DeploymentException(DeploymentFailureKind.CommandFailed, "The server has no containers.");
        var volumes = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.ListVolumeMountsAsync(deployment, service, cancellationToken));
        return new ServerStorage(
            service,
            status.Services.Any(item => item.Service == service && item.State == "running"),
            volumes);
    }

    public async Task<ContainerCommandResult> RunFileCommandAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        Stream? input,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var (deployment, running) = await ServiceStateAsync(server, service, cancellationToken);
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.RunAsUserAsync(deployment, service, arguments, user, running, input, timeout, cancellationToken));
    }

    public async Task<Stream> OpenFileStreamAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        CancellationToken cancellationToken)
    {
        var (deployment, running) = await ServiceStateAsync(server, service, cancellationToken);
        return await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            () => runtime.OpenOutputStreamAsync(deployment, service, arguments, user, running, cancellationToken));
    }

    private async Task<(ContainerDeployment Deployment, bool Running)> ServiceStateAsync(
        ServerRuntimeReference server,
        string service,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        var status = await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.RuntimeUnavailable,
            () => runtime.InspectAsync(deployment, cancellationToken));
        return (deployment, status.Services.Any(item => item.Service == service && item.State == "running"));
    }

    public async Task CopyToServiceAsync(
        ServerRuntimeReference server,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken)
    {
        var deployment = await AttachAsync(server, createIfMissing: false, cancellationToken);
        await RunAsync(
            server.ServerInstanceId,
            DeploymentFailureKind.CommandFailed,
            async () =>
            {
                await runtime.CopyToServiceAsync(deployment, service, source, sourcePath, containerPath, cancellationToken);
                return true;
            });
    }

    private async Task<byte[]> ReadVerifiedAsync(
        ServerDeploymentContext context,
        ServerPackageFile file,
        CancellationToken cancellationToken)
    {
        byte[] content;
        try
        {
            await using var stream = await blobStore.OpenReadAsync(file.StorageKey, cancellationToken);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            content = buffer.ToArray();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            logger.LogError(
                exception,
                "Package file {Path} of server {ServerId} could not be read for operation {OperationId}.",
                file.Path,
                context.ServerInstanceId,
                context.OperationId);
            throw new DeploymentException(
                DeploymentFailureKind.MissingArtifacts,
                "The server files are unavailable in PlayVia storage. Try again later or contact support.",
                innerException: exception);
        }

        if (content.LongLength != file.SizeBytes ||
            !Convert.ToHexStringLower(SHA256.HashData(content)).Equals(file.Sha256, StringComparison.Ordinal))
        {
            logger.LogError(
                "Package file {Path} of server {ServerId} failed its integrity check.",
                file.Path,
                context.ServerInstanceId);
            throw new DeploymentException(
                DeploymentFailureKind.MissingArtifacts,
                "The stored server files failed their integrity check. Contact support.");
        }

        return content;
    }

    private async Task<ContainerDeployment> AttachAsync(
        ServerRuntimeReference server,
        bool createIfMissing,
        CancellationToken cancellationToken)
    {
        var workspace = await serverWorkspaces.OpenAsync(server.ServerInstanceId, cancellationToken);
        if (workspace is null)
        {
            if (!createIfMissing)
            {
                throw new DeploymentException(
                    DeploymentFailureKind.MissingArtifacts,
                    "The server's files no longer exist. Delete the server and create it again.");
            }

            workspace = await serverWorkspaces.CreateAsync(server.ServerInstanceId, cancellationToken);
        }

        await using (workspace)
        {
            return await RunAsync(
                server.ServerInstanceId,
                DeploymentFailureKind.RuntimeUnavailable,
                () => runtime.AttachAsync(Request(server.ServerInstanceId, workspace, server.Readiness), cancellationToken));
        }
    }

    private static ContainerDeploymentRequest Request(
        Guid serverInstanceId,
        IWorkspaceDirectory workspace,
        ServerReadiness readiness) =>
        new(
            serverInstanceId,
            PackageConventions.ServerPurpose,
            workspace,
            readiness.Service,
            readiness.Port is { } port ? [port] : []);

    // Translates runtime failures into safe, classified deployment failures.
    // The original exception, which may contain runtime output, is only logged.
    private async Task<T> RunAsync<T>(
        Guid serverInstanceId,
        DeploymentFailureKind failureKind,
        Func<Task<T>> action,
        string? notReadyMessage = null)
    {
        try
        {
            return await action();
        }
        catch (ContainerRuntimeException exception)
        {
            logger.LogWarning(
                exception,
                "Container runtime failure ({RuntimeKind}) for server {ServerId}.",
                exception.Kind,
                serverInstanceId);

            throw exception.Kind switch
            {
                ContainerFailureKind.RuntimeUnavailable => new DeploymentException(
                    DeploymentFailureKind.RuntimeUnavailable,
                    "The container runtime is currently unavailable. Try again in a few minutes.",
                    innerException: exception),
                ContainerFailureKind.PolicyViolation => new DeploymentException(
                    DeploymentFailureKind.PolicyViolation,
                    "The server package was rejected by the PlayVia container security policy. Contact the server definition's publisher.",
                    exception.Issues.Select(issue => new ServerIssue(issue.Code, issue.Message)).Take(20).ToArray(),
                    exception),
                ContainerFailureKind.NotReady => new DeploymentException(
                    DeploymentFailureKind.NotReady,
                    notReadyMessage ?? "The server did not become ready.",
                    innerException: exception),
                // Reported as such, never as a timeout: the game ended by itself.
                ContainerFailureKind.Exited => new DeploymentException(
                    DeploymentFailureKind.Exited,
                    ExitCodePattern().Match(exception.Message) is { Success: true } code
                        ? $"The server stopped while starting (exit code {code.Groups[1].Value})."
                        : "The server stopped while starting.",
                    innerException: exception),
                ContainerFailureKind.CleanupFailed => new DeploymentException(
                    DeploymentFailureKind.RemoveFailed,
                    "Some server resources could not be removed. Try deleting the server again.",
                    innerException: exception),
                _ => new DeploymentException(failureKind, DefaultMessage(failureKind), innerException: exception)
            };
        }
    }

    private static string DefaultMessage(DeploymentFailureKind kind) => kind switch
    {
        DeploymentFailureKind.CreateFailed =>
            "The server container could not be created. Check that the game image is available and try again.",
        DeploymentFailureKind.StartFailed => "The server could not be started. Try again in a few minutes.",
        DeploymentFailureKind.StopFailed => "The server could not be stopped. Try again.",
        DeploymentFailureKind.RemoveFailed =>
            "Some server resources could not be removed. Try deleting the server again.",
        DeploymentFailureKind.NotReady => "The server did not become ready.",
        DeploymentFailureKind.CommandFailed => "The command could not be run in the server's container.",
        _ => "The container runtime is currently unavailable. Try again in a few minutes."
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"\(exit code (-?\d{1,4})\)")]
    private static partial System.Text.RegularExpressions.Regex ExitCodePattern();

    private static string ReadinessMessage(TimeSpan timeout) =>
        $"The server did not start accepting connections within {Math.Max(1, (int)timeout.TotalMinutes)} minutes. " +
        "Check its configuration and try again.";
}
