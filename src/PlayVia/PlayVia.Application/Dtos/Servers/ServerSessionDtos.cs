namespace PlayVia.Application.Dtos.Servers;

// Messages of the real-time sessions (WebSocket, JSON text frames) of the
// container command line and the game server console. REST stays the control
// plane; these frames are the interactive data stream.

/// <summary>What the browser asks a session to do.</summary>
public enum ServerSessionAction
{
    // Terminal: keystrokes and pasted text written to the pseudo-terminal.
    Input = 0,
    // Game console: one game command.
    Command = 1,
    // Ends the session (and the terminal's shell).
    Terminate = 2,
    // Terminal: the browser's terminal changed its size (Columns, Rows).
    Resize = 3
}

/// <summary>What a session reports to the browser.</summary>
public enum ServerSessionEvent
{
    // The session is open; SessionId identifies a terminal for reconnecting.
    Ready = 0,
    // Terminal output as it was produced: the raw pseudo-terminal stream,
    // including control sequences, for a terminal emulator.
    Output = 1,
    // Game console: the response to one command.
    Result = 2,
    // Game console: a line of the server log, streamed as it is written.
    Log = 3,
    // A rejected command or input, or a failure; the session stays open unless Exit follows.
    Error = 4,
    // The session ended; Reason explains why, ExitCode is the shell's exit code if known.
    Exit = 5
}

public enum ServerSessionStream
{
    StandardOutput = 0,
    StandardError = 1
}

/// <summary>A browser-to-server frame.</summary>
public sealed record ServerSessionClientMessage(
    ServerSessionAction Action,
    // Terminal input (Input).
    string? Data = null,
    // Game command (Command) and the client's ID to match its Result.
    string? Command = null,
    int? CommandId = null,
    // Terminal size in character cells (Resize).
    int? Columns = null,
    int? Rows = null);

/// <summary>A server-to-browser frame.</summary>
public sealed record ServerSessionServerMessage(
    ServerSessionEvent Event,
    DateTimeOffset At,
    string? SessionId = null,
    // Ready: the container service the terminal runs in.
    string? Service = null,
    // Output, Result and Log text; sanitized.
    string? Data = null,
    ServerSessionStream? Stream = null,
    string? Command = null,
    int? CommandId = null,
    bool? Truncated = null,
    // Error and Exit: a stable code and a safe message.
    string? Code = null,
    string? Message = null,
    int? ExitCode = null,
    // Ready: whether the server log is streamed (game console).
    bool? LogStreaming = null);
