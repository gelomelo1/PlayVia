using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PlayVia.Api.Controllers;

/// <summary>Exposes API readiness and liveness status.</summary>
[ApiController]
[Route("api/health")]
public sealed class HealthController(HealthCheckService healthCheckService) : ControllerBase
{
    /// <summary>Checks whether the API and its dependencies are ready.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiHealthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiHealthResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ApiHealthResponse>> GetReadiness(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(
            check => check.Tags.Contains("ready"),
            cancellationToken);
        var response = new ApiHealthResponse(report.Status.ToString(), "PlayVia.Api");

        return report.Status == HealthStatus.Unhealthy
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, response)
            : Ok(response);
    }

    /// <summary>Checks whether the API process is running.</summary>
    [HttpGet("live")]
    [ProducesResponseType(typeof(ApiHealthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiHealthResponse>> GetLiveness(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(
            _ => false,
            cancellationToken);

        return Ok(new ApiHealthResponse(report.Status.ToString(), "PlayVia.Api"));
    }
}

/// <summary>Reports the result of an API health check.</summary>
public sealed record ApiHealthResponse(string Status, string Service);
