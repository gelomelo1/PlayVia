using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Workspaces;

namespace PlayVia.Infrastructure.Containers;

// Docker Compose implementation of IContainerRuntime. Everything Docker-specific
// lives here: process execution, Compose project names, effective-configuration
// validation and the inspection/readiness logic.
//
// Safety: commands use argument lists, a scrubbed environment (HOME points at
// the workspace's control folder so uploaded ${VARIABLE} references cannot read
// the application's configuration), a unique project per deployment, and a
// hardened copy of the Compose file produced by ComposeSecurityPolicy. Only
// project-scoped resources are ever removed; nothing is pruned globally.
public sealed partial class DockerComposeRuntime(
    IOptions<ContainerRuntimeOptions> runtimeOptions,
    IProcessRunner processRunner,
    ILogger<DockerComposeRuntime> logger) : IContainerRuntime
{
    private const string HardenedFileName = "compose.hardened.json";
    private const string EmptyEnvFileName = "empty.env";
    private const int MaxComposeFileBytes = 1024 * 1024;
    private const int MaxLogLines = 1000;
    private static readonly TimeSpan CleanupCommandTimeout = TimeSpan.FromSeconds(30);

    [GeneratedRegex("^[a-z]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PurposePattern();

    [GeneratedRegex(@"(?i)(password|passwd|secret|token|api[_-]?key|credential)(\s*[=:]\s*)\S+", RegexOptions.CultureInvariant)]
    private static partial Regex SecretPattern();

    [GeneratedRegex("^[0-9a-f]{12,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerIdPattern();

    [GeneratedRegex(@"^\s*([0-9]+(?:\.[0-9]+)?)\s*([KMGT]?i?B|[kKMGT]B)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex SizePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();

    // Absolute container paths of plain segments; no "..", no shell characters.
    [GeneratedRegex(@"^(/[A-Za-z0-9][A-Za-z0-9._+-]{0,127}){1,16}/?$", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerPathPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,254}$", RegexOptions.CultureInvariant)]
    private static partial Regex VolumeNamePattern();

    // A numeric uid[:gid] or a plain user name; never options or shell syntax.
    [GeneratedRegex("^(?:[0-9]{1,9}(?::[0-9]{1,9})?|[a-z_][a-z0-9_-]{0,31})$", RegexOptions.CultureInvariant)]
    private static partial Regex UserPattern();

    private readonly ConcurrentDictionary<string, DeploymentContext> deployments = new();

    private ContainerRuntimeOptions Options => runtimeOptions.Value;

    public Task<ContainerDeployment> StartAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken) =>
        DeployAsync(
            request,
            ["up", "--detach", "--no-build", "--quiet-pull"],
            "Starting the test deployment timed out.",
            "The test deployment could not be started",
            cancellationToken);

    public Task<ContainerDeployment> CreateAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken) =>
        DeployAsync(
            request,
            ["up", "--no-start", "--no-build", "--quiet-pull"],
            "Creating the deployment timed out.",
            "The deployment could not be created",
            cancellationToken);

    // Without --volumes and without removal on failure: the server's named
    // volumes, which hold its game data, are always reattached by name.
    public Task<ContainerDeployment> RecreateAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken) =>
        DeployAsync(
            request,
            ["up", "--no-start", "--no-build", "--quiet-pull", "--force-recreate"],
            "Recreating the deployment timed out.",
            "The deployment could not be recreated",
            cancellationToken,
            removeOnFailure: false);

    public Task<ContainerDeployment> AttachAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        Options.Validate();
        var context = CreateContext(request);
        PrepareDockerConfiguration(context);
        if (!File.Exists(context.EmptyEnvFile))
        {
            File.WriteAllText(context.EmptyEnvFile, string.Empty);
        }

        deployments[context.ProjectName] = context;
        return Task.FromResult(new ContainerDeployment(context.ProjectName));
    }

    public async Task StartExistingAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await ComposeAsync(context, ["start"], Options.StartTimeout, cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            logger.LogWarning(
                "Starting deployment {Project} failed: {Error}",
                context.ProjectName,
                Summarize(result.StandardError, context));
            throw new ContainerRuntimeException(
                ContainerFailureKind.StartFailed,
                result.TimedOut ? "Starting the deployment timed out." : "The deployment could not be started.");
        }
    }

    public async Task<ContainerResourceUsage> GetResourceUsageAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var ids = await ComposeAsync(context, ["ps", "--quiet"], Options.CommandTimeout, cancellationToken);
        if (ids.ExitCode != 0 || ids.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The deployment's containers could not be listed.");
        }

        var containers = ids.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(id => ContainerIdPattern().IsMatch(id))
            .ToArray();
        if (containers.Length == 0)
        {
            return new ContainerResourceUsage(null, null, null);
        }

        var stats = await RunDockerAsync(
            context,
            ["stats", "--no-stream", "--no-trunc", "--format", "{{json .}}", .. containers],
            Options.CommandTimeout,
            cancellationToken);
        if (stats.ExitCode != 0 || stats.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The deployment's resource usage could not be read.");
        }

        return ParseResourceUsage(stats.StandardOutput);
    }

    private async Task<ContainerDeployment> DeployAsync(
        ContainerDeploymentRequest request,
        IReadOnlyList<string> upCommand,
        string timeoutMessage,
        string failureMessage,
        CancellationToken cancellationToken,
        bool removeOnFailure = true)
    {
        Options.Validate();
        var context = CreateContext(request);

        PrepareDockerConfiguration(context);
        await EnsureAvailableAsync(context, cancellationToken);

        var hardened = await PrepareHardenedConfigurationAsync(request, context, cancellationToken);
        await File.WriteAllTextAsync(context.HardenedFile, hardened, Encoding.UTF8, cancellationToken);

        deployments[context.ProjectName] = context;
        try
        {
            var result = await ComposeAsync(context, upCommand, Options.StartTimeout, cancellationToken);
            if (result.TimedOut)
            {
                throw new ContainerRuntimeException(ContainerFailureKind.StartFailed, timeoutMessage);
            }

            if (result.ExitCode != 0)
            {
                throw new ContainerRuntimeException(
                    ContainerFailureKind.StartFailed,
                    $"{failureMessage}: {Summarize(result.StandardError, context)}");
            }
        }
        catch when (removeOnFailure)
        {
            // A failed or cancelled start may leave a partial deployment behind.
            await RemoveQuietlyAsync(context);
            deployments.TryRemove(context.ProjectName, out _);
            throw;
        }

        return new ContainerDeployment(context.ProjectName);
    }

    private static DeploymentContext CreateContext(ContainerDeploymentRequest request)
    {
        if (request.Workspace is not LocalWorkspaceDirectory workspace)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.StartFailed,
                "The Docker Compose runtime requires a local workspace.");
        }

        if (!PurposePattern().IsMatch(request.Purpose))
        {
            throw new ArgumentException("The deployment purpose is invalid.", nameof(request));
        }

        var projectName = $"playvia-{request.Purpose}-{request.OperationId:N}";
        return new DeploymentContext(
            projectName,
            workspace.ContentPath,
            Path.Combine(workspace.ControlPath, HardenedFileName),
            Path.Combine(workspace.ControlPath, EmptyEnvFileName),
            workspace.ControlPath,
            Path.Combine(workspace.ControlPath, "docker-config"));
    }

    public async Task<ContainerDeploymentStatus> InspectAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await ComposeAsync(
            context, ["ps", "--all", "--format", "json"], Options.CommandTimeout, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The deployment's status could not be read.");
        }

        return new ContainerDeploymentStatus(ParseStatus(result.StandardOutput), Options.ProbeHost);
    }

    public async Task WaitUntilReadyAsync(
        ContainerDeployment deployment,
        ReadinessProbe probe,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        try
        {
            while (true)
            {
                var status = await InspectAsync(deployment, linked.Token);
                var service = status.Services.FirstOrDefault(item => item.Service == probe.Service);
                var verdict = await EvaluateAsync(probe, service, linked.Token);
                if (verdict.Ready)
                {
                    return;
                }

                if (verdict.FailureMessage is not null)
                {
                    throw new ContainerRuntimeException(ContainerFailureKind.NotReady, verdict.FailureMessage);
                }

                await Task.Delay(Options.ProbeInterval, linked.Token);
            }
        }
        catch (OperationCanceledException) when (
            deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.NotReady,
                $"The service '{probe.Service}' did not become ready within {timeout.TotalSeconds:0} seconds.");
        }
    }

    public async Task StopAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        await EnsureSucceededAsync(
            await ComposeAsync(
                context,
                ["stop", "--timeout", Options.StopGracePeriodSeconds.ToString()],
                Options.CommandTimeout,
                cancellationToken),
            "The deployment could not be stopped.");
    }

    public async Task StopAsync(
        ContainerDeployment deployment,
        TimeSpan gracePeriod,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var seconds = Math.Max(0, (int)Math.Ceiling(gracePeriod.TotalSeconds));
        await EnsureSucceededAsync(
            await ComposeAsync(
                context,
                ["stop", "--timeout", seconds.ToString(CultureInfo.InvariantCulture)],
                Options.CommandTimeout + TimeSpan.FromSeconds(seconds),
                cancellationToken),
            "The deployment could not be stopped.");
    }

    public async Task KillAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await ComposeAsync(context, ["kill"], Options.CommandTimeout, cancellationToken);
        // Killing an already stopped deployment reports an error; inspection decides.
        if (result.TimedOut)
        {
            throw new ContainerRuntimeException(ContainerFailureKind.StartFailed, "The deployment could not be killed.");
        }
    }

    public async Task<IReadOnlyList<string>> ListVolumesAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await RunDockerAsync(
            context,
            ["volume", "ls", "--filter", $"label=com.docker.compose.project={context.ProjectName}", "--format", "{{.Name}}"],
            Options.CommandTimeout,
            cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The deployment's volumes could not be listed.");
        }

        return result.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(name => VolumeNamePattern().IsMatch(name))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public Task<ContainerCommandResult> ExecAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        RunCommandAsync(deployment, service, arguments, timeout, ["exec", "-T", service], cancellationToken);

    public async Task<ContainerCommandResult> RunUtilityAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (arguments.Count == 0)
        {
            throw new ArgumentException("A command is required.", nameof(arguments));
        }

        var context = GetContext(deployment);
        var name = $"{context.ProjectName}-utility-{Guid.NewGuid().ToString("N")[..12]}";
        try
        {
            var result = await RunCommandAsync(
                deployment,
                service,
                arguments.Skip(1).ToArray(),
                timeout,
                ["run", "--rm", "--no-deps", "-T", "--pull", "never", "--name", name, "--entrypoint", arguments[0], service],
                cancellationToken);
            if (result.TimedOut)
            {
                await RemoveContainerQuietlyAsync(context, name);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            await RemoveContainerQuietlyAsync(context, name);
            throw;
        }
    }

    public async Task<string> ReadLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        RequireService(service);
        var result = await ComposeAsync(
            context,
            ["logs", "--no-color", "--no-log-prefix", "--tail", Math.Clamp(tail, 1, MaxLogLines).ToString(CultureInfo.InvariantCulture), service],
            timeout,
            cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                result.TimedOut ? "Reading the server log timed out." : "The server log could not be read.");
        }

        return result.StandardOutput;
    }

    public Task<IInteractiveProcess> FollowLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        RequireService(service);
        return Task.FromResult(StartCompose(
            context,
            ["logs", "--follow", "--no-color", "--no-log-prefix", "--tail", Math.Clamp(tail, 0, MaxLogLines).ToString(CultureInfo.InvariantCulture), service]));
    }

    public Task<IInteractiveProcess> StartExecSessionAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        RequireService(service);
        if (arguments.Count == 0)
        {
            throw new ArgumentException("A command is required.", nameof(arguments));
        }

        if (user is not null && !UserPattern().IsMatch(user))
        {
            throw new ArgumentException("The user is invalid.", nameof(user));
        }

        // -T: no pseudo-terminal; the browser terminal sends lines and the
        // process reads them from standard input.
        List<string> command = user is null
            ? ["exec", "-T", service, .. arguments]
            : ["exec", "-T", "--user", user, service, .. arguments];
        return Task.FromResult(StartCompose(context, command));
    }

    public async Task CopyToServiceAsync(
        ContainerDeployment deployment,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        RequireService(service);
        if (!ContainerPathPattern().IsMatch(containerPath))
        {
            throw new ArgumentException("The container path is invalid.", nameof(containerPath));
        }

        if (source is not LocalWorkspaceDirectory workspace)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The Docker Compose runtime requires a local workspace.");
        }

        // "." copies the folder's content; any other path must stay inside the workspace.
        var root = Path.GetFullPath(workspace.ContentPath);
        var local = sourcePath == "."
            ? root + Path.DirectorySeparatorChar + "."
            : Path.GetFullPath(Path.Combine(root, sourcePath));
        if (sourcePath != "." && !local.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The source path is outside the workspace.", nameof(sourcePath));
        }

        var container = await FindContainerAsync(context, service, cancellationToken);
        var result = await RunDockerAsync(
            context, ["cp", local, $"{container}:{containerPath}"], Options.StartTimeout, cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            logger.LogWarning(
                "Copying into {Project}/{Service} failed: {Error}",
                context.ProjectName,
                service,
                Summarize(result.StandardError, context));
            throw new ContainerRuntimeException(
                ContainerFailureKind.StartFailed,
                "The files could not be copied into the server's storage.");
        }
    }

    private async Task<ContainerCommandResult> RunCommandAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        IReadOnlyList<string> prefix,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        RequireService(service);
        var result = await ComposeAsync(context, [.. prefix, .. arguments], timeout, cancellationToken);
        if (result.ExitCode != 0 && !result.TimedOut)
        {
            logger.LogInformation(
                "Command in {Project}/{Service} exited with {ExitCode}: {Error}",
                context.ProjectName,
                service,
                result.ExitCode,
                Summarize(result.StandardError, context));
        }

        return new ContainerCommandResult(result.ExitCode, result.StandardOutput, result.TimedOut);
    }

    private async Task<string> FindContainerAsync(
        DeploymentContext context,
        string service,
        CancellationToken cancellationToken)
    {
        var ids = await ComposeAsync(context, ["ps", "--all", "--quiet", service], Options.CommandTimeout, cancellationToken);
        return ids.ExitCode == 0 && !ids.TimedOut &&
               ids.StandardOutput
                   .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .FirstOrDefault(id => ContainerIdPattern().IsMatch(id)) is { } id
            ? id
            : throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The server's container was not found.");
    }

    private static void RequireService(string service)
    {
        if (!ServiceNamePattern().IsMatch(service))
        {
            throw new ArgumentException("The service name is invalid.", nameof(service));
        }
    }

    public async Task RestartAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        await EnsureSucceededAsync(
            await ComposeAsync(
                context,
                ["restart", "--timeout", Options.StopGracePeriodSeconds.ToString()],
                Options.CommandTimeout,
                cancellationToken),
            "The deployment could not be restarted.");
    }

    public async Task<string> GetDiagnosticsAsync(
        ContainerDeployment deployment,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await ComposeAsync(
            context,
            ["logs", "--no-color", "--tail", "40"],
            Options.CommandTimeout,
            cancellationToken);

        var text = SecretPattern().Replace(
            (result.StandardOutput + result.StandardError)
                .Replace(context.ProjectDirectory, "<package>", StringComparison.Ordinal),
            "$1$2<redacted>");
        return text.Length <= maxBytes ? text : "..." + text[^maxBytes..];
    }

    public async Task RemoveAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        var context = GetContext(deployment);
        var result = await ComposeAsync(
            context,
            ["down", "--volumes", "--remove-orphans", "--timeout", Options.StopGracePeriodSeconds.ToString()],
            Options.CommandTimeout,
            cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.CleanupFailed,
                "The test deployment could not be fully removed.");
        }

        deployments.TryRemove(context.ProjectName, out _);
    }

    private async Task EnsureAvailableAsync(DeploymentContext context, CancellationToken cancellationToken)
    {
        const string unavailable =
            "Docker or Docker Compose is not available in this environment, so the container smoke test cannot run.";
        try
        {
            var result = await RunDockerAsync(
                context,
                ["version", "--format", "{{.Server.Version}}"],
                Options.CommandTimeout,
                cancellationToken);
            if (result.ExitCode != 0 || result.TimedOut)
            {
                throw new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, unavailable);
            }

            var compose = await RunDockerAsync(
                context, ["compose", "version"], Options.CommandTimeout, cancellationToken);
            if (compose.ExitCode != 0 || compose.TimedOut)
            {
                throw new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, unavailable);
            }
        }
        catch (Win32Exception exception)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable, unavailable, innerException: exception);
        }
    }

    private async Task<string> PrepareHardenedConfigurationAsync(
        ContainerDeploymentRequest request,
        DeploymentContext context,
        CancellationToken cancellationToken)
    {
        var composePath = Path.Combine(context.ProjectDirectory, PackageConventions.ComposeFileName);
        var info = new FileInfo(composePath);
        if (!info.Exists || info.Length > MaxComposeFileBytes)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.PolicyViolation,
                $"'{PackageConventions.ComposeFileName}' is missing or too large.");
        }

        var sourceIssues = ComposeSourceInspector.Inspect(
            await File.ReadAllTextAsync(composePath, cancellationToken));
        if (sourceIssues.Count > 0)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.PolicyViolation,
                "The Compose file violates the security policy.",
                sourceIssues);
        }

        await File.WriteAllTextAsync(context.EmptyEnvFile, string.Empty, cancellationToken);

        // Interpolation happens here, with the scrubbed environment, so that
        // the policy validates the values Docker would really use.
        var config = await RunDockerAsync(
            context,
            [
                "compose", "-p", context.ProjectName,
                "--project-directory", context.ProjectDirectory,
                "--env-file", context.EmptyEnvFile,
                "-f", composePath,
                "config", "--no-env-resolution", "--format", "json"
            ],
            Options.CommandTimeout,
            cancellationToken);

        if (config.ExitCode != 0 || config.TimedOut)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.PolicyViolation,
                $"The Compose file is invalid: {Summarize(config.StandardError, context)}");
        }

        JsonObject effective;
        try
        {
            effective = JsonNode.Parse(config.StandardOutput) as JsonObject
                ?? throw new JsonException("Unexpected configuration.");
        }
        catch (JsonException exception)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.PolicyViolation,
                "The Compose file could not be interpreted.",
                innerException: exception);
        }

        var outcome = new ComposeSecurityPolicy(Options).Apply(
            effective,
            new ComposePolicyContext(
                context.ProjectName,
                context.ProjectDirectory,
                request.OperationId.ToString("N"),
                request.Purpose,
                request.ProbeService,
                request.ProbePorts));
        if (!outcome.IsValid)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.PolicyViolation,
                outcome.Issues.Count == 1
                    ? outcome.Issues[0].Message
                    : $"The Compose file violates the security policy ({outcome.Issues.Count} problems).",
                outcome.Issues);
        }

        EscapeInterpolation(outcome.Hardened!);
        return outcome.Hardened!.ToJsonString();
    }

    // The hardened file already contains final values; stop Compose from
    // interpolating them a second time.
    private static void EscapeInterpolation(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(item => item.Key).ToArray())
                {
                    if (obj[key] is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        obj[key] = text.Replace("$", "$$", StringComparison.Ordinal);
                    }
                    else
                    {
                        EscapeInterpolation(obj[key]);
                    }
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        array[i] = text.Replace("$", "$$", StringComparison.Ordinal);
                    }
                    else
                    {
                        EscapeInterpolation(array[i]);
                    }
                }

                break;
        }
    }

    private async Task<ReadinessVerdict> EvaluateAsync(
        ReadinessProbe probe,
        ContainerServiceStatus? service,
        CancellationToken cancellationToken)
    {
        if (service is null)
        {
            return ReadinessVerdict.Fail($"The service '{probe.Service}' has no running container.");
        }

        if (service.State is "exited" or "dead")
        {
            return ReadinessVerdict.Fail($"The service '{probe.Service}' stopped unexpectedly.");
        }

        switch (probe.Kind)
        {
            case ReadinessProbeKind.ComposeHealthCheck:
                return service.Health switch
                {
                    ContainerHealth.Healthy => ReadinessVerdict.Success,
                    ContainerHealth.Unhealthy => ReadinessVerdict.Fail(
                        $"The service '{probe.Service}' reported itself unhealthy."),
                    ContainerHealth.None when service.State == "running" => ReadinessVerdict.Fail(
                        $"The service '{probe.Service}' declares no health check, so its connectivity could not be verified. " +
                        "Declare a health check or use a TCP or HTTP probe."),
                    _ => ReadinessVerdict.Wait
                };

            case ReadinessProbeKind.Tcp or ReadinessProbeKind.Http:
                if (service.State != "running")
                {
                    return ReadinessVerdict.Wait;
                }

                if (probe.ContainerPort is not { } port ||
                    !service.PublishedLoopbackPorts.TryGetValue(port, out var hostPort))
                {
                    return ReadinessVerdict.Fail(
                        $"The probe port {probe.ContainerPort} of '{probe.Service}' is not published.");
                }

                var reachable = probe.Kind == ReadinessProbeKind.Tcp
                    ? await TcpReachableAsync(hostPort, cancellationToken)
                    : await HttpReadyAsync(hostPort, probe, cancellationToken);
                return reachable ? ReadinessVerdict.Success : ReadinessVerdict.Wait;

            default:
                return ReadinessVerdict.Fail("The readiness probe kind is not supported.");
        }
    }

    private async Task<bool> TcpReachableAsync(int hostPort, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await client.ConnectAsync(Options.ProbeHost, hostPort, attempt.Token);
            return true;
        }
        catch (Exception exception) when (
            exception is SocketException or OperationCanceledException or IOException &&
            !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task<bool> HttpReadyAsync(
        int hostPort,
        ReadinessProbe probe,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            var builder = new UriBuilder("http", Options.ProbeHost, hostPort, probe.HttpPath);
            using var response = await client.GetAsync(builder.Uri, cancellationToken);
            return (int)response.StatusCode == probe.ExpectedHttpStatus;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException &&
            !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static List<ContainerServiceStatus> ParseStatus(string output)
    {
        var elements = new List<JsonElement>();
        var trimmed = output.Trim();
        if (trimmed.Length == 0)
        {
            return [];
        }

        if (trimmed.StartsWith('['))
        {
            using var document = JsonDocument.Parse(trimmed);
            elements.AddRange(document.RootElement.EnumerateArray().Select(item => item.Clone()));
        }
        else
        {
            foreach (var line in trimmed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                using var document = JsonDocument.Parse(line);
                elements.Add(document.RootElement.Clone());
            }
        }

        return elements.Select(element =>
        {
            var ports = new Dictionary<int, int>();
            if (element.TryGetProperty("Publishers", out var publishers) &&
                publishers.ValueKind == JsonValueKind.Array)
            {
                foreach (var publisher in publishers.EnumerateArray())
                {
                    if (publisher.TryGetProperty("TargetPort", out var target) &&
                        publisher.TryGetProperty("PublishedPort", out var published) &&
                        target.TryGetInt32(out var targetPort) &&
                        published.TryGetInt32(out var publishedPort) &&
                        publishedPort > 0)
                    {
                        ports[targetPort] = publishedPort;
                    }
                }
            }

            var health = GetString(element, "Health") switch
            {
                "healthy" => ContainerHealth.Healthy,
                "unhealthy" => ContainerHealth.Unhealthy,
                "starting" => ContainerHealth.Starting,
                _ => ContainerHealth.None
            };

            return new ContainerServiceStatus(
                GetString(element, "Service"),
                GetString(element, "State"),
                health,
                ports);
        }).ToList();
    }

    // Sums `docker stats` lines; values Docker does not report stay null.
    public static ContainerResourceUsage ParseResourceUsage(string output)
    {
        double? cpu = null;
        long? used = null;
        long? limit = null;
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            JsonElement element;
            try
            {
                using var document = JsonDocument.Parse(line);
                element = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue;
            }

            var cpuText = GetString(element, "CPUPerc").TrimEnd('%');
            if (double.TryParse(cpuText, NumberStyles.Float, CultureInfo.InvariantCulture, out var cpuValue))
            {
                cpu = (cpu ?? 0) + cpuValue;
            }

            var memory = GetString(element, "MemUsage").Split('/', 2);
            if (memory.Length == 2 &&
                TryParseSize(memory[0], out var usedBytes) &&
                TryParseSize(memory[1], out var limitBytes))
            {
                used = (used ?? 0) + usedBytes;
                limit = (limit ?? 0) + limitBytes;
            }
        }

        return new ContainerResourceUsage(cpu is null ? null : Math.Round(cpu.Value, 2), used, limit);
    }

    private static bool TryParseSize(string text, out long bytes)
    {
        bytes = 0;
        var match = SizePattern().Match(text);
        if (!match.Success ||
            !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        var multiplier = match.Groups[2].Value switch
        {
            "B" => 1d,
            "KiB" => 1024d,
            "MiB" => 1024d * 1024,
            "GiB" => 1024d * 1024 * 1024,
            "TiB" => 1024d * 1024 * 1024 * 1024,
            "kB" or "KB" => 1000d,
            "MB" => 1000d * 1000,
            "GB" => 1000d * 1000 * 1000,
            "TB" => 1000d * 1000 * 1000 * 1000,
            _ => 0
        };
        if (multiplier == 0)
        {
            return false;
        }

        bytes = (long)(value * multiplier);
        return true;
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() ?? string.Empty
            : string.Empty;

    private Task<ProcessResult> ComposeAsync(
        DeploymentContext context,
        IReadOnlyList<string> command,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        RunDockerAsync(context, ComposeArguments(context, command), timeout, cancellationToken);

    private static List<string> ComposeArguments(DeploymentContext context, IReadOnlyList<string> command)
    {
        var arguments = new List<string>
        {
            "compose", "-p", context.ProjectName,
            "--project-directory", context.ProjectDirectory,
            "--env-file", context.EmptyEnvFile
        };

        if (File.Exists(context.HardenedFile))
        {
            arguments.AddRange(["-f", context.HardenedFile]);
        }

        arguments.AddRange(command);
        return arguments;
    }

    private IInteractiveProcess StartCompose(DeploymentContext context, IReadOnlyList<string> command)
    {
        try
        {
            return processRunner.Start(new ProcessCommand(
                Options.DockerExecutable,
                ComposeArguments(context, command),
                context.ControlDirectory,
                BuildEnvironment(context),
                Timeout.InfiniteTimeSpan,
                MaxOutputBytes: 4096));
        }
        catch (Win32Exception exception)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "Docker or Docker Compose is not available in this environment.",
                innerException: exception);
        }
    }

    // A utility container whose CLI was killed (timeout or cancellation) is not
    // removed by "--rm"; it is removed by name. Never bound to a caller token.
    private async Task RemoveContainerQuietlyAsync(DeploymentContext context, string name)
    {
        try
        {
            var result = await RunDockerAsync(
                context, ["rm", "--force", name], CleanupCommandTimeout, CancellationToken.None);
            if (result.ExitCode != 0 && !result.StandardError.Contains("No such container", StringComparison.Ordinal))
            {
                logger.LogWarning(
                    "Utility container {Container} of {Project} could not be removed: {Error}",
                    name,
                    context.ProjectName,
                    Summarize(result.StandardError, context));
            }
        }
        catch (ContainerRuntimeException exception)
        {
            logger.LogWarning(exception, "Utility container {Container} could not be removed.", name);
        }
    }

    private async Task<ProcessResult> RunDockerAsync(
        DeploymentContext context,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        try
        {
            return await processRunner.RunAsync(
                new ProcessCommand(
                    Options.DockerExecutable,
                    arguments,
                    context.ControlDirectory,
                    BuildEnvironment(context),
                    timeout),
                cancellationToken);
        }
        catch (Win32Exception exception)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "Docker or Docker Compose is not available in this environment, so the container smoke test cannot run.",
                innerException: exception);
        }
    }

    // The operation gets its own Docker client configuration: the host's settings
    // and plugins are reused, but registry credentials and credential helpers are
    // not, so uploaded packages can only pull public images.
    private static void PrepareDockerConfiguration(DeploymentContext context)
    {
        Directory.CreateDirectory(context.DockerConfigDirectory);
        var source = Environment.GetEnvironmentVariable("DOCKER_CONFIG") ??
            Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? string.Empty, ".docker");

        var configFile = Path.Combine(source, "config.json");
        var config = new JsonObject();
        if (File.Exists(configFile))
        {
            try
            {
                config = JsonNode.Parse(File.ReadAllText(configFile)) as JsonObject ?? config;
            }
            catch (JsonException)
            {
                config = new JsonObject();
            }
        }

        foreach (var key in new[] { "auths", "credsStore", "credHelpers", "proxies" })
        {
            config.Remove(key);
        }

        File.WriteAllText(Path.Combine(context.DockerConfigDirectory, "config.json"), config.ToJsonString());

        foreach (var name in new[] { "cli-plugins", "contexts" })
        {
            var original = Path.Combine(source, name);
            var link = Path.Combine(context.DockerConfigDirectory, name);
            if (Directory.Exists(original) && !Directory.Exists(link))
            {
                Directory.CreateSymbolicLink(link, original);
            }
        }
    }

    // Only what the Docker client needs to find its daemon and plugins.
    private static Dictionary<string, string> BuildEnvironment(DeploymentContext context)
    {
        var environment = new Dictionary<string, string>
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin",
            ["HOME"] = context.ControlDirectory
        };

        environment["DOCKER_CONFIG"] = context.DockerConfigDirectory;

        foreach (var name in new[] { "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH" })
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                environment[name] = value;
            }
        }

        return environment;
    }

    private async Task RemoveQuietlyAsync(DeploymentContext context)
    {
        try
        {
            using var timeout = new CancellationTokenSource(Options.CommandTimeout);
            await ComposeAsync(
                context,
                ["down", "--volumes", "--remove-orphans", "--timeout", Options.StopGracePeriodSeconds.ToString()],
                Options.CommandTimeout,
                timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to clean up the partial deployment {Project}.", context.ProjectName);
        }
    }

    private DeploymentContext GetContext(ContainerDeployment deployment) =>
        deployments.TryGetValue(deployment.ProjectName, out var context)
            ? context
            : throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The deployment is not known to this runtime instance.");

    private static Task EnsureSucceededAsync(ProcessResult result, string message) =>
        result.ExitCode == 0 && !result.TimedOut
            ? Task.CompletedTask
            : throw new ContainerRuntimeException(ContainerFailureKind.StartFailed, message);

    // One short, path-free line from Docker's error output.
    private static string Summarize(string errorOutput, DeploymentContext context)
    {
        var line = errorOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? "unknown error";
        line = line.Replace(context.ProjectDirectory, "<package>", StringComparison.Ordinal);
        line = SecretPattern().Replace(line, "$1$2<redacted>");
        return line.Length <= 200 ? line : line[..200] + "...";
    }

    private sealed record DeploymentContext(
        string ProjectName,
        string ProjectDirectory,
        string HardenedFile,
        string EmptyEnvFile,
        string ControlDirectory,
        string DockerConfigDirectory);

    private readonly record struct ReadinessVerdict(bool Ready, string? FailureMessage)
    {
        public static ReadinessVerdict Success => new(true, null);
        public static ReadinessVerdict Wait => new(false, null);
        public static ReadinessVerdict Fail(string message) => new(false, message);
    }
}
