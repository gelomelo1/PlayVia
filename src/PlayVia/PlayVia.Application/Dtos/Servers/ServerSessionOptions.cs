namespace PlayVia.Application.Dtos.Servers;

// Bound from the "ServerSessions" configuration section: limits of the
// real-time container command line and game server console sessions.
public sealed class ServerSessionOptions
{
    public const string SectionName = "ServerSessions";

    // The container command line runs this shell inside the server's main
    // container, attached to a pseudo-terminal, as this user (a non-root
    // uid:gid by default). The default prefers bash when the image has it.
    public string[] TerminalShell { get; set; } =
        ["/bin/sh", "-c", "if command -v bash >/dev/null 2>&1; then exec bash -i; fi; exec sh -i"];
    public string? TerminalUser { get; set; } = "1000:1000";

    public TimeSpan TerminalIdleTimeout { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan TerminalMaxDuration { get; set; } = TimeSpan.FromHours(1);

    // A disconnected terminal keeps running this long so the browser can
    // reconnect to the same shell.
    public TimeSpan TerminalReconnectGracePeriod { get; set; } = TimeSpan.FromMinutes(2);

    public int MaxTerminalSessionsPerUser { get; set; } = 4;
    public int MaxTerminalSessionsPerServer { get; set; } = 2;

    // Output kept for replay after a reconnect.
    public int TerminalReplayCharacters { get; set; } = 64 * 1024;

    // Input limits per message and per minute (terminal input or console
    // commands). A terminal sends every keystroke (and resize) as a message,
    // so its limit allows fast typing and key repeat.
    public int MaxInputCharacters { get; set; } = 4096;
    public int MaxTerminalInputsPerMinute { get; set; } = 3000;

    // How often an open terminal connection re-checks ownership and runtime access.
    public TimeSpan TerminalAuthorizationInterval { get; set; } = TimeSpan.FromSeconds(30);
    public int MaxConsoleCommandsPerMinute { get; set; } = 30;

    // Lines of the server log replayed when a game console session opens.
    public int ConsoleLogTailLines { get; set; } = 50;
    public TimeSpan ConsoleMaxDuration { get; set; } = TimeSpan.FromHours(2);

    // A message that cannot be sent within this time ends the session.
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(15);

    // Origins (scheme://host[:port]) allowed to open sessions besides the API's
    // own origin, for example the development server of the React app.
    public string[] AllowedOrigins { get; set; } = [];

    public void Validate()
    {
        if (TerminalShell.Length == 0 || TerminalShell.Any(string.IsNullOrWhiteSpace) ||
            TerminalIdleTimeout <= TimeSpan.Zero || TerminalMaxDuration <= TimeSpan.Zero ||
            TerminalReconnectGracePeriod < TimeSpan.Zero ||
            MaxTerminalSessionsPerUser <= 0 || MaxTerminalSessionsPerServer <= 0 ||
            TerminalReplayCharacters < 1024 || MaxInputCharacters is < 1 or > 65536 ||
            MaxTerminalInputsPerMinute <= 0 || MaxConsoleCommandsPerMinute <= 0 ||
            ConsoleLogTailLines is < 0 or > 1000 || ConsoleMaxDuration <= TimeSpan.Zero ||
            SendTimeout <= TimeSpan.Zero || TerminalAuthorizationInterval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("ServerSessions configuration is invalid.");
        }
    }
}
