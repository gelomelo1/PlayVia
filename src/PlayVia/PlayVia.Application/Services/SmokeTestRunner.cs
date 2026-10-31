using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Pipeline stage 7. All container work goes through IContainerRuntime and the
// deployment is always removed again, including on failure and cancellation.
public sealed class SmokeTestRunner(
    IContainerRuntime runtime,
    SmokeTestPolicy policy,
    ILogger<SmokeTestRunner> logger) : ISmokeTestRunner
{
    private const int DiagnosticsBytes = 4096;

    public async Task RunAsync(
        Guid operationId,
        IWorkspaceDirectory renderedWorkspace,
        ReadinessProbe probe,
        Func<VersionUploadStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken)
    {
        ContainerDeployment? deployment = null;
        Exception? primary = null;

        try
        {
            await onStage(VersionUploadStage.StartingTestDeployment, cancellationToken);

            IReadOnlyCollection<int> ports = probe.ContainerPort is { } port && probe.Kind != ReadinessProbeKind.ComposeHealthCheck
                ? [port]
                : [];
            deployment = await runtime.StartAsync(
                new ContainerDeploymentRequest(
                    operationId,
                    PackageConventions.ValidationPurpose,
                    renderedWorkspace,
                    probe.Service,
                    ports),
                cancellationToken);

            await onStage(VersionUploadStage.CheckingReadiness, cancellationToken);

            var timeout = Min(probe.Timeout ?? policy.DefaultReadinessTimeout, policy.MaxReadinessTimeout);
            await runtime.WaitUntilReadyAsync(deployment, probe, timeout, cancellationToken);
        }
        catch (Exception exception)
        {
            primary = exception;
            if (deployment is not null && exception is ContainerRuntimeException)
            {
                await LogDiagnosticsAsync(operationId, deployment);
            }
        }

        var cleanupIssue = await RemoveAsync(operationId, deployment);

        if (primary is null)
        {
            if (cleanupIssue is not null)
            {
                logger.LogWarning(
                    "Smoke test {OperationId} succeeded but its deployment could not be fully removed.",
                    operationId);
            }

            return;
        }

        if (primary is ContainerRuntimeException runtimeException)
        {
            throw Map(runtimeException, cleanupIssue);
        }

        ExceptionDispatchInfo.Capture(primary).Throw();
    }

    private async Task LogDiagnosticsAsync(Guid operationId, ContainerDeployment deployment)
    {
        try
        {
            var diagnostics = await runtime.GetDiagnosticsAsync(
                deployment, DiagnosticsBytes, CancellationToken.None);
            logger.LogWarning(
                "Smoke test {OperationId} diagnostics (sanitized, truncated): {Diagnostics}",
                operationId,
                diagnostics);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not collect smoke-test diagnostics for {OperationId}.", operationId);
        }
    }

    private async Task<UploadIssue?> RemoveAsync(Guid operationId, ContainerDeployment? deployment)
    {
        if (deployment is null)
        {
            return null;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            await runtime.RemoveAsync(deployment, timeout.Token);
            return null;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to remove the smoke-test deployment {Project} of operation {OperationId}.",
                deployment.ProjectName,
                operationId);
            return new UploadIssue(
                "cleanup_failed",
                "The temporary test deployment could not be fully removed and needs operator attention.");
        }
    }

    private static VersionUploadException Map(
        ContainerRuntimeException exception,
        UploadIssue? cleanupIssue)
    {
        var code = exception.Kind switch
        {
            ContainerFailureKind.RuntimeUnavailable => "container_runtime_unavailable",
            ContainerFailureKind.PolicyViolation => "compose_policy_violation",
            ContainerFailureKind.StartFailed => "smoke_test_start_failed",
            ContainerFailureKind.NotReady or ContainerFailureKind.Exited => "smoke_test_not_ready",
            _ => "smoke_test_failed"
        };

        var issues = exception.Issues.ToList();
        if (cleanupIssue is not null)
        {
            issues.Add(cleanupIssue);
        }

        return new VersionUploadException(code, exception.Message, issues, exception);
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) =>
        left < right ? left : right;
}
