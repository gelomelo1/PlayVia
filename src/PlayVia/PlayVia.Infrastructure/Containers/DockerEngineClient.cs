using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Containers;

public sealed record DockerExecSpec(
    IReadOnlyList<string> Command,
    string? User,
    IReadOnlyList<string> Environment,
    bool Tty);

public sealed record DockerExecState(bool Running, int? ExitCode);

// A minimal client of the Docker Engine API for what the Docker CLI cannot do
// without a terminal on the PlayVia host: exec sessions attached to a
// pseudo-terminal (a hijacked, bidirectional connection) and resizing them.
// It talks to the same daemon as the CLI: ContainerRuntime:DockerEngineEndpoint,
// otherwise DOCKER_HOST, otherwise the local socket. Only exec endpoints of
// containers resolved by the runtime are called; nothing here is reachable
// from a client.
public sealed class DockerEngineClient : IDisposable
{
    private const int MaxResponseHeaderBytes = 16 * 1024;
    private const string DefaultSocket = "/var/run/docker.sock";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly Lazy<EndPoint> endpoint;
    private readonly Lazy<HttpClient> http;

    public DockerEngineClient(IOptions<ContainerRuntimeOptions> options)
    {
        endpoint = new Lazy<EndPoint>(() => ResolveEndpoint(options.Value.DockerEngineEndpoint));
        http = new Lazy<HttpClient>(() => new HttpClient(new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancellationToken) => new NetworkStream(
                await ConnectAsync(cancellationToken), ownsSocket: true),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        })
        {
            // Unversioned paths use the daemon's own API version.
            BaseAddress = new Uri("http://docker/"),
            Timeout = TimeSpan.FromSeconds(30)
        });
    }

    // Creates (but does not start) an exec instance in a running container.
    public async Task<string> CreateExecAsync(string containerId, DockerExecSpec spec, CancellationToken cancellationToken)
    {
        var body = new ExecCreateRequest(
            AttachStdin: spec.Tty,
            AttachStdout: spec.Tty,
            AttachStderr: spec.Tty,
            Tty: spec.Tty,
            Cmd: spec.Command,
            User: spec.User,
            Env: spec.Environment);
        using var response = await SendAsync(
            HttpMethod.Post, $"containers/{Uri.EscapeDataString(containerId)}/exec", body, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable, "The server's container is not running.");
        }

        await EnsureSuccessAsync(response, "The terminal could not be created in the server's container.", cancellationToken);
        var created = await response.Content.ReadFromJsonAsync<ExecCreateResponse>(JsonOptions, cancellationToken);
        return created?.Id is { Length: > 0 } id
            ? id
            : throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable, "The Docker daemon did not return an exec instance.");
    }

    // Starts an exec instance and returns its hijacked connection: the raw
    // terminal stream in both directions (not multiplexed, because of the TTY).
    public async Task<Stream> StartAttachedAsync(string execId, TerminalSize size, CancellationToken cancellationToken)
    {
        var socket = await ConnectAsync(cancellationToken);
        var stream = new NetworkStream(socket, ownsSocket: true);
        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(
                new ExecStartRequest(Detach: false, Tty: true, ConsoleSize: [size.Rows, size.Columns]), JsonOptions);
            var request = new StringBuilder()
                .Append(CultureInfo.InvariantCulture, $"POST /exec/{Uri.EscapeDataString(execId)}/start HTTP/1.1\r\n")
                .Append("Host: docker\r\n")
                .Append("Content-Type: application/json\r\n")
                .Append("Connection: Upgrade\r\n")
                .Append("Upgrade: tcp\r\n")
                .Append(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}\r\n\r\n")
                .ToString();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(request), cancellationToken);
            await stream.WriteAsync(body, cancellationToken);
            await stream.FlushAsync(cancellationToken);

            var status = await ReadResponseHeadAsync(stream, cancellationToken);
            // 101 for upgraded connections; older daemons hijack with 200.
            if (status is not (101 or 200))
            {
                throw new ContainerRuntimeException(
                    status == 409 ? ContainerFailureKind.RuntimeUnavailable : ContainerFailureKind.StartFailed,
                    status == 409
                        ? "The server's container is not running."
                        : $"The terminal could not be started (Docker answered {status}).");
            }

            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    // Starts an exec instance without attaching to it; it runs on its own.
    public async Task StartDetachedAsync(string execId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            $"exec/{Uri.EscapeDataString(execId)}/start",
            new ExecStartRequest(Detach: true, Tty: false, ConsoleSize: null),
            cancellationToken);
        await EnsureSuccessAsync(response, "The command could not be started in the server's container.", cancellationToken);
    }

    public async Task ResizeAsync(string execId, TerminalSize size, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            string.Create(CultureInfo.InvariantCulture,
                $"exec/{Uri.EscapeDataString(execId)}/resize?h={size.Rows}&w={size.Columns}"),
            null,
            cancellationToken);
        await EnsureSuccessAsync(response, "The terminal could not be resized.", cancellationToken);
    }

    public async Task<DockerExecState> InspectAsync(string execId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Get, $"exec/{Uri.EscapeDataString(execId)}/json", null, cancellationToken);
        await EnsureSuccessAsync(response, "The terminal's state could not be read.", cancellationToken);
        var state = await response.Content.ReadFromJsonAsync<ExecInspectResponse>(JsonOptions, cancellationToken);
        return new DockerExecState(state?.Running == true, state?.Running == true ? null : state?.ExitCode);
    }

    public void Dispose()
    {
        if (http.IsValueCreated)
        {
            http.Value.Dispose();
        }
    }

    // unix:///path or tcp://host:port. TLS endpoints need client certificates,
    // which this client does not handle; they are rejected with a clear message.
    internal static EndPoint ResolveEndpoint(string? configured)
    {
        var value = configured is { Length: > 0 }
            ? configured
            : Environment.GetEnvironmentVariable("DOCKER_HOST") is { Length: > 0 } host
                ? host
                : "unix://" + DefaultSocket;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            throw Unavailable("The Docker endpoint is not a valid address.");
        }

        if (uri.Scheme == "unix")
        {
            return new UnixDomainSocketEndPoint(uri.AbsolutePath);
        }

        if (uri.Scheme == "tcp" && !string.Equals(Environment.GetEnvironmentVariable("DOCKER_TLS_VERIFY"), "1", StringComparison.Ordinal))
        {
            return new DnsEndPoint(uri.Host, uri.Port > 0 ? uri.Port : 2375);
        }

        throw Unavailable("The container terminal needs a unix socket or unencrypted TCP Docker endpoint (ContainerRuntime:DockerEngineEndpoint).");
    }

    private async Task<Socket> ConnectAsync(CancellationToken cancellationToken)
    {
        var target = endpoint.Value;
        var socket = target is UnixDomainSocketEndPoint
            ? new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
            : new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(target, cancellationToken);
            return socket;
        }
        catch (SocketException exception)
        {
            socket.Dispose();
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable,
                "The Docker daemon is not reachable.",
                innerException: exception);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        }

        try
        {
            return await http.Value.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new ContainerRuntimeException(
                ContainerFailureKind.RuntimeUnavailable, "The Docker daemon is not reachable.", innerException: exception);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string message, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        // The daemon's message stays in the inner exception (server logs only).
        var detail = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new ContainerRuntimeException(
            response.StatusCode == HttpStatusCode.NotFound ? ContainerFailureKind.RuntimeUnavailable : ContainerFailureKind.StartFailed,
            message,
            innerException: new InvalidOperationException(
                $"Docker answered {(int)response.StatusCode}: {(detail.Length <= 300 ? detail : detail[..300])}"));
    }

    // Reads the status line and headers byte by byte, so nothing of the
    // following raw stream is consumed. Returns the status code.
    private static async Task<int> ReadResponseHeadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var head = new List<byte>(256);
        var buffer = new byte[1];
        while (head.Count < MaxResponseHeaderBytes)
        {
            if (await stream.ReadAsync(buffer, cancellationToken) == 0)
            {
                throw Unavailable("The Docker daemon closed the terminal connection.");
            }

            head.Add(buffer[0]);
            if (head.Count >= 4 && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n')
            {
                var statusLine = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n", 2)[0];
                var parts = statusLine.Split(' ', 3);
                return parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var status)
                    ? status
                    : throw Unavailable("The Docker daemon sent an invalid response.");
            }
        }

        throw Unavailable("The Docker daemon sent an invalid response.");
    }

    private static ContainerRuntimeException Unavailable(string message) =>
        new(ContainerFailureKind.RuntimeUnavailable, message);

    private sealed record ExecCreateRequest(
        bool AttachStdin,
        bool AttachStdout,
        bool AttachStderr,
        bool Tty,
        IReadOnlyList<string> Cmd,
        string? User,
        IReadOnlyList<string> Env);

    private sealed record ExecStartRequest(bool Detach, bool Tty, int[]? ConsoleSize);

    private sealed record ExecCreateResponse(string? Id);

    private sealed record ExecInspectResponse(bool Running, int? ExitCode);
}
