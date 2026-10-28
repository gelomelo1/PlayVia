using System.Text.Json.Nodes;
using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Infrastructure.Containers;

public sealed record ComposePolicyContext(
    string ProjectName,
    // Absolute path of the rendered package; the only host path bind mounts may use.
    string WorkspaceContentPath,
    string OperationId,
    string Purpose,
    string? ProbeService,
    IReadOnlyCollection<int> ProbePorts);

public sealed record ComposePolicyResult(
    JsonObject? Hardened,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Hardened is not null && Issues.Count == 0;
}

// Explicit security policy for untrusted Compose configuration. It validates
// the effective configuration (as produced by `docker compose config`) and
// returns a hardened copy, rather than relying on string checks of the source.
//
// Rejected: privileged mode, host PID/IPC/UTS/network/user namespaces, devices,
// capability additions beyond Docker's defaults, security options, sysctls,
// builds, env files, fixed container names, links to other containers' volumes,
// external networks and volumes, volume drivers/options, secrets/configs and
// every volume source except named volumes, tmpfs and read-only bind mounts of
// the rendered package itself.
// Rewritten: published ports bind to loopback with an ephemeral host port;
// restart policy, logging, resource limits and labels are enforced.
public sealed class ComposeSecurityPolicy(ContainerRuntimeOptions options)
{
    private const string ComposeFile = PackageConventions.ComposeFileName;

    private static readonly HashSet<string> ForbiddenServiceKeys =
    [
        "privileged", "pid", "ipc", "uts", "userns_mode", "network_mode",
        "cgroup", "cgroup_parent", "devices", "device_cgroup_rules",
        "security_opt", "sysctls", "volumes_from", "build", "env_file",
        "extends", "container_name", "external_links", "runtime", "gpus",
        "isolation", "storage_opt", "oom_kill_disable", "oom_score_adj",
        "credential_spec", "secrets", "configs", "provider", "develop",
        "use_api_socket", "models", "scale", "mac_address", "annotations"
    ];

    // Docker's default capability set: adding these changes nothing.
    private static readonly HashSet<string> HarmlessCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "CHOWN", "DAC_OVERRIDE", "FSETID", "FOWNER", "MKNOD", "NET_RAW", "SETGID", "SETUID",
        "SETFCAP", "SETPCAP", "NET_BIND_SERVICE", "SYS_CHROOT", "KILL", "AUDIT_WRITE"
    };

    public ComposePolicyResult Apply(JsonObject effectiveConfig, ComposePolicyContext context)
    {
        var issues = new List<UploadIssue>();
        var root = (JsonObject)effectiveConfig.DeepClone();

        foreach (var key in new[] { "secrets", "configs", "models" })
        {
            if (IsSet(root[key]))
            {
                issues.Add(Issue($"Top-level '{key}' are not supported in PlayVia packages.", key));
            }
        }

        var namedVolumes = CheckTopLevelVolumes(root, context.ProjectName, issues);
        CheckTopLevelNetworks(root, issues);

        if (root["services"] is not JsonObject services || services.Count == 0)
        {
            issues.Add(Issue("The Compose file must define at least one service.", "services"));
            return new ComposePolicyResult(null, issues);
        }

        if (context.ProbeService is not null && !services.ContainsKey(context.ProbeService))
        {
            issues.Add(new UploadIssue(
                "probe_service_unknown",
                $"The readiness probe targets the service '{context.ProbeService}', which the Compose file does not define.",
                Property: "smokeTest.probe.service"));
        }

        foreach (var (name, node) in services.ToArray())
        {
            if (node is not JsonObject service)
            {
                issues.Add(Issue($"The service '{name}' is not a valid definition.", $"services.{name}"));
                continue;
            }

            HardenService(name, service, namedVolumes, context, issues);
        }

        root["name"] = context.ProjectName;
        return issues.Count == 0
            ? new ComposePolicyResult(root, [])
            : new ComposePolicyResult(null, issues);
    }

    private static HashSet<string> CheckTopLevelVolumes(JsonObject root, string projectName, List<UploadIssue> issues)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (root["volumes"] is not JsonObject volumes)
        {
            return names;
        }

        foreach (var (name, node) in volumes)
        {
            names.Add(name);
            if (node is not JsonObject volume)
            {
                continue;
            }

            if (volume["external"] is JsonValue { } external && IsTrue(external))
            {
                issues.Add(Issue($"The volume '{name}' is external; only project-scoped volumes are allowed.", $"volumes.{name}.external"));
            }

            if (volume["driver"]?.GetValue<string>() is { Length: > 0 } driver &&
                !driver.Equals("local", StringComparison.Ordinal))
            {
                issues.Add(Issue($"The volume '{name}' uses the driver '{driver}'; only the default local driver is allowed.", $"volumes.{name}.driver"));
            }

            if (IsSet(volume["driver_opts"]))
            {
                issues.Add(Issue($"The volume '{name}' sets driver options, which could expose host paths.", $"volumes.{name}.driver_opts"));
            }

            // Volume names are derived from the per-instance project, so each
            // server's storage maps to exactly one managed volume that container
            // recreation reattaches; a fixed name could be shared by servers.
            if (volume["name"]?.GetValue<string>() is { } volumeName &&
                !volumeName.Equals($"{projectName}_{name}", StringComparison.Ordinal))
            {
                issues.Add(Issue($"The volume '{name}' sets a fixed name; PlayVia names volumes per server.", $"volumes.{name}.name"));
            }
        }

        return names;
    }

    private void CheckTopLevelNetworks(JsonObject root, List<UploadIssue> issues)
    {
        if (root["networks"] is not JsonObject networks)
        {
            return;
        }

        foreach (var (name, node) in networks)
        {
            if (node is not JsonObject network)
            {
                continue;
            }

            if (network["external"] is JsonValue { } external && IsTrue(external))
            {
                issues.Add(Issue($"The network '{name}' is external; only project-scoped networks are allowed.", $"networks.{name}.external"));
            }

            if (network["driver"]?.GetValue<string>() is { Length: > 0 } driver &&
                !driver.Equals("bridge", StringComparison.Ordinal))
            {
                issues.Add(Issue($"The network '{name}' uses the driver '{driver}'; only bridge networks are allowed.", $"networks.{name}.driver"));
            }

            if (IsSet(network["driver_opts"]))
            {
                issues.Add(Issue($"The network '{name}' sets driver options.", $"networks.{name}.driver_opts"));
            }

            if (!options.AllowOutboundNetwork)
            {
                network["internal"] = true;
            }
        }
    }

    private void HardenService(
        string name,
        JsonObject service,
        HashSet<string> namedVolumes,
        ComposePolicyContext context,
        List<UploadIssue> issues)
    {
        var path = $"services.{name}";

        foreach (var key in ForbiddenServiceKeys)
        {
            if (IsSet(service[key]))
            {
                issues.Add(Issue(Explain(name, key), $"{path}.{key}"));
            }
        }

        if (!IsSet(service["image"]))
        {
            issues.Add(Issue($"The service '{name}' must specify an image; building from source is not supported.", $"{path}.image"));
        }

        if (service["cap_add"] is JsonArray capabilities)
        {
            foreach (var capability in capabilities.Select(item => item?.GetValue<string>() ?? string.Empty))
            {
                if (!HarmlessCapabilities.Contains(capability))
                {
                    issues.Add(Issue(
                        $"The service '{name}' adds the Linux capability '{capability}', which weakens the host boundary.",
                        $"{path}.cap_add"));
                }
            }
        }

        if (service["extra_hosts"] is JsonNode hosts &&
            hosts.ToJsonString().Contains("host-gateway", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(Issue($"The service '{name}' maps 'host-gateway', which exposes the Docker host.", $"{path}.extra_hosts"));
        }

        CheckVolumes(name, service, namedVolumes, context, issues);
        RewritePorts(name, service, context);

        service.Remove("deploy");
        service["restart"] = "no";
        service["mem_limit"] = options.MemoryLimitBytes;
        service["memswap_limit"] = options.MemoryLimitBytes;
        service["cpus"] = options.CpuLimit;
        service["pids_limit"] = options.PidsLimit;
        service["stop_grace_period"] = $"{options.StopGracePeriodSeconds}s";
        service["security_opt"] = new JsonArray("no-new-privileges:true");
        service["logging"] = new JsonObject
        {
            ["driver"] = "json-file",
            ["options"] = new JsonObject { ["max-size"] = "1m", ["max-file"] = "2" }
        };

        var labels = service["labels"] as JsonObject ?? [];
        labels["com.playvia.managed"] = "true";
        labels["com.playvia.purpose"] = context.Purpose;
        labels["com.playvia.operation"] = context.OperationId;
        service["labels"] = labels;
    }

    private static void CheckVolumes(
        string name,
        JsonObject service,
        HashSet<string> namedVolumes,
        ComposePolicyContext context,
        List<UploadIssue> issues)
    {
        if (service["volumes"] is not JsonArray volumes)
        {
            return;
        }

        var content = Path.TrimEndingDirectorySeparator(context.WorkspaceContentPath);
        foreach (var node in volumes)
        {
            if (node is not JsonObject volume)
            {
                continue;
            }

            var type = volume["type"]?.GetValue<string>();
            var source = volume["source"]?.GetValue<string>();
            var property = $"services.{name}.volumes";

            switch (type)
            {
                case "volume":
                    if (!string.IsNullOrEmpty(source) && !namedVolumes.Contains(source))
                    {
                        issues.Add(Issue($"The service '{name}' mounts the undeclared volume '{source}'.", property));
                    }

                    break;

                case "tmpfs":
                    break;

                case "bind":
                    if (source is null || source.Contains("docker.sock", StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(Issue($"The service '{name}' must never mount the Docker socket.", property));
                        break;
                    }

                    var full = Path.GetFullPath(source);
                    if (!full.Equals(content, StringComparison.Ordinal) &&
                        !full.StartsWith(content + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    {
                        issues.Add(Issue(
                            $"The service '{name}' bind-mounts a host path outside the package. Only files from the package itself may be mounted.",
                            property));
                        break;
                    }

                    // Package files are mounted read-only; writable data belongs in named volumes.
                    volume["read_only"] = true;
                    if (volume["bind"] is JsonObject bind)
                    {
                        bind["create_host_path"] = false;
                    }

                    break;

                default:
                    issues.Add(Issue($"The service '{name}' uses the unsupported volume type '{type}'.", property));
                    break;
            }
        }
    }

    private static void RewritePorts(string name, JsonObject service, ComposePolicyContext context)
    {
        var ports = service["ports"] as JsonArray ?? [];
        var rewritten = new JsonArray();
        var declaredTargets = new HashSet<int>();

        foreach (var node in ports)
        {
            if (node is not JsonObject port || !TryGetInt(port["target"], out var target))
            {
                continue;
            }

            var protocol = port["protocol"]?.GetValue<string>() ?? "tcp";
            declaredTargets.Add(target);
            rewritten.Add(new JsonObject
            {
                ["mode"] = "ingress",
                ["host_ip"] = "127.0.0.1",
                ["target"] = target,
                ["protocol"] = protocol
            });
        }

        if (context.ProbeService == name)
        {
            foreach (var probePort in context.ProbePorts.Where(port => !declaredTargets.Contains(port)))
            {
                rewritten.Add(new JsonObject
                {
                    ["mode"] = "ingress",
                    ["host_ip"] = "127.0.0.1",
                    ["target"] = probePort,
                    ["protocol"] = "tcp"
                });
            }
        }

        if (rewritten.Count > 0)
        {
            service["ports"] = rewritten;
        }
        else
        {
            service.Remove("ports");
        }
    }

    private static string Explain(string service, string key) => key switch
    {
        "privileged" => $"The service '{service}' requests privileged mode, which gives it host-level access.",
        "pid" or "ipc" or "uts" or "userns_mode" or "cgroup" or "cgroup_parent" =>
            $"The service '{service}' shares a host namespace via '{key}', which undermines container isolation.",
        "network_mode" => $"The service '{service}' sets 'network_mode'; PlayVia manages isolated project networks.",
        "devices" or "device_cgroup_rules" or "gpus" => $"The service '{service}' requests host device access via '{key}'.",
        "build" => $"The service '{service}' builds an image; only prebuilt images are supported.",
        "env_file" => $"The service '{service}' uses 'env_file'; declare environment values in the Compose file instead.",
        "container_name" => $"The service '{service}' sets a fixed 'container_name', which would collide with other deployments. Remove it.",
        "security_opt" => $"The service '{service}' sets 'security_opt'; PlayVia applies its own security options.",
        "use_api_socket" => $"The service '{service}' requests access to the Docker API socket.",
        _ => $"The service '{service}' uses '{key}', which is not supported in PlayVia packages."
    };

    private static UploadIssue Issue(string message, string property) =>
        new("compose_policy_violation", message, ComposeFile, property);

    private static bool IsSet(JsonNode? node) => node switch
    {
        null => false,
        JsonArray array => array.Count > 0,
        JsonObject obj => obj.Count > 0,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        JsonValue value when value.TryGetValue<string>(out var text) => text.Length > 0,
        _ => true
    };

    private static bool IsTrue(JsonValue value) =>
        value.TryGetValue<bool>(out var flag) && flag ||
        value.TryGetValue<string>(out var text) && text.Equals("true", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetInt(JsonNode? node, out int value)
    {
        value = 0;
        if (node is JsonValue json)
        {
            if (json.TryGetValue<int>(out value))
            {
                return true;
            }

            if (json.TryGetValue<string>(out var text))
            {
                return int.TryParse(text, out value);
            }
        }

        return false;
    }
}
