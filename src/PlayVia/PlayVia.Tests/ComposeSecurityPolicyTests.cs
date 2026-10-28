using System.Text.Json.Nodes;
using PlayVia.Infrastructure.Containers;

namespace PlayVia.Tests;

public sealed class ComposeSecurityPolicyTests
{
    private const string Content = "/work/pkg/content";

    private static ComposePolicyContext Context(string? probeService = "game", params int[] probePorts) =>
        new("playvia-validation-abc", Content, "abc", "validation", probeService, probePorts);

    private static ComposePolicyResult Apply(
        string servicesJson,
        string? extraTopLevel = null,
        ContainerRuntimeOptions? options = null,
        ComposePolicyContext? context = null)
    {
        var json = $$"""
            {
              "name": "uploaded-name",
              "services": { "game": {{servicesJson}} }
              {{(extraTopLevel is null ? "" : "," + extraTopLevel)}}
            }
            """;
        return new ComposeSecurityPolicy(options ?? new ContainerRuntimeOptions())
            .Apply((JsonObject)JsonNode.Parse(json)!, context ?? Context());
    }

    private static string Service(string extra = "") =>
        "{ \"image\": \"example/game:1\"" + (extra.Length == 0 ? "" : "," + extra) + " }";

    [Fact]
    public void AcceptsANormalGameServerAndHardensIt()
    {
        var result = Apply(Service(
            """
            "ports": [ { "mode": "ingress", "target": 25565, "published": "25565", "protocol": "tcp" } ],
            "environment": { "EULA": "TRUE" },
            "restart": "unless-stopped",
            "volumes": [ { "type": "volume", "source": "data", "target": "/data" } ],
            "deploy": { "replicas": 5 },
            "labels": { "keep": "me" }
            """),
            """ "volumes": { "data": { "name": "playvia-validation-abc_data" } } """);

        Assert.True(result.IsValid, string.Join("; ", result.Issues.Select(issue => issue.Message)));
        var root = result.Hardened!;
        var game = root["services"]!["game"]!;

        Assert.Equal("playvia-validation-abc", root["name"]!.GetValue<string>());
        Assert.Equal("no", game["restart"]!.GetValue<string>());
        Assert.Null(game["deploy"]);
        Assert.Equal(2L * 1024 * 1024 * 1024, game["mem_limit"]!.GetValue<long>());
        Assert.Equal(2L * 1024 * 1024 * 1024, game["memswap_limit"]!.GetValue<long>());
        Assert.Equal(2.0, game["cpus"]!.GetValue<double>());
        Assert.Equal(512, game["pids_limit"]!.GetValue<int>());
        Assert.Equal("no-new-privileges:true", game["security_opt"]![0]!.GetValue<string>());
        Assert.Equal("1m", game["logging"]!["options"]!["max-size"]!.GetValue<string>());
        Assert.Equal("me", game["labels"]!["keep"]!.GetValue<string>());
        Assert.Equal("abc", game["labels"]!["com.playvia.operation"]!.GetValue<string>());
        Assert.Equal("validation", game["labels"]!["com.playvia.purpose"]!.GetValue<string>());
        Assert.Equal("TRUE", game["environment"]!["EULA"]!.GetValue<string>());
    }

    [Fact]
    public void RejectsFixedVolumeNamesSoEachServerKeepsItsOwnStorage()
    {
        var result = Apply(
            Service(""" "volumes": [ { "type": "volume", "source": "data", "target": "/data" } ] """),
            """ "volumes": { "data": { "name": "shared_world" } } """);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("fixed name"));
    }

    [Fact]
    public void PublishedPortsBindToLoopbackWithAnEphemeralHostPort()
    {
        var result = Apply(Service(
            """
            "ports": [
              { "mode": "ingress", "target": 25565, "published": "25565", "protocol": "tcp" },
              { "mode": "ingress", "host_ip": "0.0.0.0", "target": 19132, "published": "19132", "protocol": "udp" }
            ]
            """));

        var ports = result.Hardened!["services"]!["game"]!["ports"]!.AsArray();
        Assert.Equal(2, ports.Count);
        Assert.All(ports, port =>
        {
            Assert.Equal("127.0.0.1", port!["host_ip"]!.GetValue<string>());
            Assert.Null(port["published"]);
        });
        Assert.Equal("udp", ports[1]!["protocol"]!.GetValue<string>());
    }

    [Fact]
    public void ProbePortsAreExposedOnLoopbackWhenThePackageDoesNotPublishThem()
    {
        var result = Apply(Service(), context: Context("game", 8080));

        var port = Assert.Single(result.Hardened!["services"]!["game"]!["ports"]!.AsArray())!;
        Assert.Equal(8080, port["target"]!.GetValue<int>());
        Assert.Equal("127.0.0.1", port["host_ip"]!.GetValue<string>());
    }

    [Fact]
    public void RejectsAProbeForAServiceThatDoesNotExist()
    {
        var result = Apply(Service(), context: Context("missing"));

        Assert.Contains(result.Issues, issue => issue.Code == "probe_service_unknown");
    }

    [Theory]
    [InlineData("\"privileged\": true", "privileged")]
    [InlineData("\"pid\": \"host\"", "namespace")]
    [InlineData("\"ipc\": \"host\"", "namespace")]
    [InlineData("\"uts\": \"host\"", "namespace")]
    [InlineData("\"userns_mode\": \"host\"", "namespace")]
    [InlineData("\"network_mode\": \"host\"", "network_mode")]
    [InlineData("\"devices\": [ { \"source\": \"/dev/sda\", \"target\": \"/dev/sda\" } ]", "device")]
    [InlineData("\"cap_add\": [ \"SYS_ADMIN\" ]", "capability")]
    [InlineData("\"cap_add\": [ \"ALL\" ]", "capability")]
    [InlineData("\"security_opt\": [ \"seccomp=unconfined\" ]", "security_opt")]
    [InlineData("\"sysctls\": { \"net.ipv4.ip_forward\": \"1\" }", "sysctls")]
    [InlineData("\"container_name\": \"fixed\"", "container_name")]
    [InlineData("\"build\": { \"context\": \".\" }", "builds")]
    [InlineData("\"env_file\": [ { \"path\": \"/etc/shadow\" } ]", "env_file")]
    [InlineData("\"volumes_from\": [ \"other\" ]", "volumes_from")]
    [InlineData("\"extra_hosts\": [ \"gateway:host-gateway\" ]", "host-gateway")]
    [InlineData("\"use_api_socket\": true", "Docker API socket")]
    [InlineData("\"gpus\": \"all\"", "device")]
    [InlineData("\"secrets\": [ \"token\" ]", "secrets")]
    public void RejectsDangerousServiceSettings(string setting, string expectedFragment)
    {
        var result = Apply(Service(setting));

        Assert.False(result.IsValid);
        Assert.Null(result.Hardened);
        Assert.Contains(result.Issues, issue =>
            issue.Code == "compose_policy_violation" &&
            issue.Message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase) &&
            issue.Path == "docker-compose.yml" &&
            issue.Property!.StartsWith("services.game"));
    }

    [Theory]
    [InlineData("/var/run/docker.sock")]
    [InlineData("/run/docker.sock")]
    public void NeverAllowsTheDockerSocket(string source)
    {
        var result = Apply(Service(
            $$"""
            "volumes": [ { "type": "bind", "source": "{{source}}", "target": "/var/run/docker.sock" } ]
            """));

        Assert.Contains(result.Issues, issue => issue.Message.Contains("Docker socket"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/etc")]
    [InlineData("/workspaces/playvia/src")]
    [InlineData("/work/pkg")]
    [InlineData("/work/pkg/content/../secrets")]
    [InlineData("/work/pkg/content-evil")]
    public void RejectsBindMountsOutsideThePackage(string source)
    {
        var result = Apply(Service(
            $$"""
            "volumes": [ { "type": "bind", "source": "{{source}}", "target": "/mnt" } ]
            """));

        Assert.Contains(result.Issues, issue => issue.Message.Contains("outside the package"));
    }

    [Fact]
    public void AllowsReadOnlyBindMountsOfThePackageItself()
    {
        var result = Apply(Service(
            """
            "volumes": [
              { "type": "bind", "source": "/work/pkg/content/config/server.properties", "target": "/data/server.properties", "bind": { "create_host_path": true } },
              { "type": "tmpfs", "target": "/tmp" }
            ]
            """));

        Assert.True(result.IsValid);
        var volume = result.Hardened!["services"]!["game"]!["volumes"]![0]!;
        Assert.True(volume["read_only"]!.GetValue<bool>());
        Assert.False(volume["bind"]!["create_host_path"]!.GetValue<bool>());
    }

    [Fact]
    public void RejectsUndeclaredAndUnsupportedVolumes()
    {
        var undeclared = Apply(Service(
            """ "volumes": [ { "type": "volume", "source": "nope", "target": "/x" } ] """));
        var unsupported = Apply(Service(
            """ "volumes": [ { "type": "npipe", "source": "x", "target": "/x" } ] """));

        Assert.Contains(undeclared.Issues, issue => issue.Message.Contains("undeclared volume"));
        Assert.Contains(unsupported.Issues, issue => issue.Message.Contains("unsupported volume type"));
    }

    [Theory]
    [InlineData("""{ "data": { "external": true } }""", "external")]
    [InlineData("""{ "data": { "driver": "nfs" } }""", "driver")]
    [InlineData("""{ "data": { "driver": "local", "driver_opts": { "type": "none", "o": "bind", "device": "/" } } }""", "driver options")]
    public void RejectsExternalVolumesAndVolumeDriversThatCouldExposeHostPaths(string volumes, string fragment)
    {
        var result = Apply(Service(), $"\"volumes\": {volumes}");

        Assert.Contains(result.Issues, issue => issue.Message.Contains(fragment));
    }

    [Theory]
    [InlineData("""{ "net": { "external": true, "name": "playvia-dev_default" } }""", "external")]
    [InlineData("""{ "net": { "driver": "host" } }""", "driver")]
    [InlineData("""{ "net": { "driver": "macvlan" } }""", "driver")]
    [InlineData("""{ "net": { "driver_opts": { "parent": "eth0" } } }""", "driver options")]
    public void RejectsExternalAndNonBridgeNetworks(string networks, string fragment)
    {
        var result = Apply(Service(), $"\"networks\": {networks}");

        Assert.Contains(result.Issues, issue => issue.Message.Contains(fragment));
    }

    [Theory]
    [InlineData("secrets")]
    [InlineData("configs")]
    public void RejectsTopLevelSecretsAndConfigs(string key)
    {
        var result = Apply(Service(), $$""" "{{key}}": { "x": { "file": "/etc/passwd" } } """);

        Assert.Contains(result.Issues, issue => issue.Property == key);
    }

    [Fact]
    public void RequiresAnImageAndAtLeastOneService()
    {
        var noImage = Apply("{ \"command\": [\"sh\"] }");
        var none = new ComposeSecurityPolicy(new ContainerRuntimeOptions())
            .Apply((JsonObject)JsonNode.Parse("""{ "services": {} }""")!, Context());

        Assert.Contains(noImage.Issues, issue => issue.Message.Contains("must specify an image"));
        Assert.False(none.IsValid);
    }

    [Fact]
    public void AllowsCapabilitiesThatDockerGrantsAnywayButNothingElse()
    {
        Assert.True(Apply(Service("\"cap_add\": [ \"CHOWN\", \"setuid\", \"NET_BIND_SERVICE\" ]")).IsValid);
        Assert.False(Apply(Service("\"cap_add\": [ \"CHOWN\", \"NET_ADMIN\" ]")).IsValid);
    }

    [Fact]
    public void NetworksBecomeInternalWhenOutboundAccessIsDisabled()
    {
        var restricted = Apply(
            Service(),
            """ "networks": { "default": { "name": "p_default" } } """,
            new ContainerRuntimeOptions { AllowOutboundNetwork = false });
        var open = Apply(Service(), """ "networks": { "default": { "name": "p_default" } } """);

        Assert.True(restricted.Hardened!["networks"]!["default"]!["internal"]!.GetValue<bool>());
        Assert.Null(open.Hardened!["networks"]!["default"]!["internal"]);
    }

    [Fact]
    public void ReportsEveryViolationWithItsLocationInsteadOfStoppingAtTheFirst()
    {
        var result = Apply(Service("\"privileged\": true, \"pid\": \"host\", \"container_name\": \"x\""));

        Assert.Equal(3, result.Issues.Count);
        Assert.Equal(
            ["services.game.container_name", "services.game.pid", "services.game.privileged"],
            result.Issues.Select(issue => issue.Property!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void DoesNotMutateTheInputConfiguration()
    {
        var input = (JsonObject)JsonNode.Parse(
            """{ "services": { "game": { "image": "x", "restart": "always", "ports": [ { "target": 1, "published": "1" } ] } } }""")!;
        var before = input.ToJsonString();

        new ComposeSecurityPolicy(new ContainerRuntimeOptions()).Apply(input, Context());

        Assert.Equal(before, input.ToJsonString());
    }
}

public sealed class ComposeSourceInspectorTests
{
    [Fact]
    public void AcceptsPlainComposeFiles()
    {
        Assert.Empty(ComposeSourceInspector.Inspect(
            "services:\n  game:\n    image: x\n    environment:\n      A: \"1\"\n"));
    }

    [Theory]
    [InlineData("include:\n  - /etc/other.yml\nservices:\n  a:\n    image: x\n", "include")]
    [InlineData("services:\n  a:\n    image: x\n    extends:\n      file: /etc/x.yml\n      service: y\n", "extends")]
    [InlineData("services:\n  a:\n    image: x\n    env_file: /workspaces/playvia/src/infrastructure/compose/.env.dev\n", "env_file")]
    [InlineData("x-common: &c\n  env_file: .env\nservices:\n  a:\n    <<: *c\n    image: x\n", "env_file")]
    public void RejectsReferencesToFilesOutsideThePackage(string yaml, string key)
    {
        var issue = Assert.Single(ComposeSourceInspector.Inspect(yaml));

        Assert.Equal("compose_policy_violation", issue.Code);
        Assert.Equal(key, issue.Property);
    }

    [Theory]
    [InlineData("services: [unclosed")]
    [InlineData("- just\n- a list\n")]
    [InlineData("")]
    public void RejectsInvalidYaml(string yaml)
    {
        Assert.NotEmpty(ComposeSourceInspector.Inspect(yaml));
    }
}
