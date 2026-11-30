using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

// Runs only with PLAYVIA_RUN_MEASUREMENTS=1: it measures the lifecycle of the
// development Vanilla sample on the real itzg/minecraft-server image and takes
// tens of minutes, because the cold runs remove and download the image again.
public sealed class MeasurementDockerFactAttribute : DockerFactAttribute
{
    public MeasurementDockerFactAttribute()
    {
        if (Skip is null && Environment.GetEnvironmentVariable("PLAYVIA_RUN_MEASUREMENTS") != "1")
        {
            Skip = "Set PLAYVIA_RUN_MEASUREMENTS=1 to run the lifecycle measurements.";
        }
    }
}

// Wall-clock durations of the lifecycle operations as the platform executes
// them (rendering, security policy, Docker Compose, readiness), plus the
// resource use of the idle server. The results are written as JSON lines to
// PLAYVIA_MEASUREMENTS_OUT (default: a file in the temp directory).
public sealed class DockerLifecycleMeasurements
{
    private const string Image =
        "itzg/minecraft-server@sha256:3168dfa30c35fa1f99b8edde120f934a03ee780fcf905f450a1dbd9551d719f5";

    private static readonly Guid Owner = ServerLifecycleHost.Owner;

    private static int Repetitions(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) && value >= 0 ? value : fallback;

    [MeasurementDockerFact]
    public async Task MeasuresTheVanillaSampleLifecycle()
    {
        var output = Environment.GetEnvironmentVariable("PLAYVIA_MEASUREMENTS_OUT")
            ?? Path.Combine(Path.GetTempPath(), "playvia-measurements.jsonl");
        await using var results = new StreamWriter(output, append: false);
        void Record(object entry)
        {
            results.WriteLine(JsonSerializer.Serialize(entry));
            results.Flush();
        }

        Record(new
        {
            kind = "environment",
            docker = Docker("info", "--format", "{{.ServerVersion}}|{{.OperatingSystem}}|{{.NCPU}}|{{.MemTotal}}").Trim(),
            processor = File.ReadLines("/proc/cpuinfo").FirstOrDefault(line => line.StartsWith("model name"))?.Split(':', 2)[1].Trim(),
            measuredAt = DateTimeOffset.UtcNow
        });

        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1"
            });

        // The sample package; the test host's manifest declares only the server
        // name and the maximum players, so the other fields get literal values.
        string compose;
        using (var archive = ZipFile.OpenRead(
                   Path.Combine(AppContext.BaseDirectory, "Assets", DevelopmentSampleDataSeeder.SampleArchiveFileName)))
        using (var reader = new StreamReader(archive.GetEntry("docker-compose.yml")!.Open()))
        {
            compose = (await reader.ReadToEndAsync())
                .Replace("{{playvia.difficulty}}", "normal")
                .Replace("{{playvia.gamemode}}", "survival")
                .Replace("{{playvia.hardcore}}", "false");
        }

        EnsureImage();
        var publish = Stopwatch.StartNew();
        var versionId = await host.PublishVersionAsync(
            DevelopmentSampleDataSeeder.SampleMonitoringConfiguration, compose,
            adapter: DevelopmentSampleDataSeeder.SampleAdapterConfiguration,
            probe: new Application.Dtos.VersionUploads.ReadinessProbe(
                Application.Dtos.VersionUploads.ReadinessProbeKind.ComposeHealthCheck, "minecraft",
                Timeout: TimeSpan.FromMinutes(10)));
        Record(new { kind = "operation", scenario = "upload", run = 1, seconds = publish.Elapsed.TotalSeconds });

        Record(new { kind = "image", bytes = long.Parse(Docker("image", "inspect", "--format", "{{.Size}}", Image).Trim()) });

        // Warm cache: the image is present; every server still downloads the
        // Minecraft server into its own new volume on its first start.
        for (var run = 1; run <= Repetitions("PLAYVIA_MEASURE_WARM", 5); run++)
        {
            await MeasureServerAsync(host, versionId, run, cold: false, Record);
        }

        // Cold cache: the image is removed before the server is created.
        for (var run = 1; run <= Repetitions("PLAYVIA_MEASURE_COLD", 3); run++)
        {
            RemoveImage();
            await MeasureServerAsync(host, versionId, run, cold: true, Record);
        }

        EnsureImage();
    }

    private static async Task MeasureServerAsync(
        ServerLifecycleHost host,
        Guid versionId,
        int run,
        bool cold,
        Action<object> record)
    {
        var create = await host.CreateServerAsync(versionId);
        var serverId = create.ServerId;
        var project = $"playvia-server-{serverId:N}";
        try
        {
            record(new
            {
                kind = "operation",
                scenario = cold ? "create-cold" : "create-warm",
                run,
                seconds = await TimeAsync(host, create.OperationId)
            });
            if (cold)
            {
                return;
            }

            // Idle resource use of the ready server: five samples, ten seconds apart.
            for (var sample = 1; sample <= 5; sample++)
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                var stats = Docker("stats", "--no-stream", "--format", "{{.MemUsage}}|{{.CPUPerc}}", $"{project}-minecraft-1").Trim();
                record(new { kind = "resources", run, sample, stats });
            }

            record(new
            {
                kind = "volume",
                run,
                megabytes = int.Parse(Docker("compose", "-p", project, "exec", "-T", "minecraft", "du", "-sm", "/data").Split('\t')[0])
            });

            record(new { kind = "operation", scenario = "stop", run, seconds = await TimeAsync(host, await ShutdownAsync(host, serverId, ServerOperationType.Stop)) });
            record(new { kind = "operation", scenario = "start", run, seconds = await TimeAsync(host, (await host.RequestAsync(serverId, ServerOperationType.Start)).OperationId) });
            record(new { kind = "operation", scenario = "restart", run, seconds = await TimeAsync(host, await ShutdownAsync(host, serverId, ServerOperationType.Restart)) });
        }
        finally
        {
            var delete = await host.RequestAsync(serverId, ServerOperationType.Delete);
            var seconds = await TimeAsync(host, delete.OperationId, assert: false);
            if (!cold)
            {
                record(new { kind = "operation", scenario = "delete", run, seconds });
            }

            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }

    private static async Task<Guid> ShutdownAsync(ServerLifecycleHost host, Guid serverId, ServerOperationType type)
    {
        await using var scope = host.CreateScope();
        var accepted = await scope.ServiceProvider.GetRequiredService<IServerManagementService>()
            .RequestShutdownAsync(Owner, serverId, type, new ServerShutdownRequest(), default);
        return accepted.OperationId;
    }

    private static async Task<double> TimeAsync(ServerLifecycleHost host, Guid operationId, bool assert = true)
    {
        var watch = Stopwatch.StartNew();
        await host.ExecuteAsync(operationId);
        watch.Stop();
        var operation = await host.OperationAsync(operationId);
        if (assert)
        {
            Assert.True(operation.Status == ServerOperationStatus.Succeeded, $"{operation.ErrorCode}: {operation.ErrorMessage}");
        }

        return watch.Elapsed.TotalSeconds;
    }

    // Removes the image under every name, so the next create downloads it; the
    // "latest" tag is restored by EnsureImage when it pointed to the same image.
    private static void RemoveImage()
    {
        var id = Docker("image", "inspect", "--format", "{{.Id}}", Image).Trim();
        Docker("image", "rm", "--force", id);
    }

    private static void EnsureImage()
    {
        Docker("pull", "--quiet", Image);
        Docker("tag", Image, "itzg/minecraft-server:latest");
    }

    private static string Docker(params string[] arguments)
    {
        var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"docker {string.Join(' ', arguments)} failed: {output}{error}");
        return output;
    }
}
