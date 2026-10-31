using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Validations;

// Server-side rules of the restart choices offered by the restart dialog:
// a known mode, and a countdown (with its optional message) only for a
// graceful shutdown of a server whose adapter can broadcast it.
public static class ServerRestartValidation
{
    // The countdown sentence plus the message stay within one chat message.
    public const int MaxWarningMessageLength = 120;

    public static void Require(
        ServerManagementContext context,
        ServerRestartOptions options,
        ServerCapabilityEvaluator capabilities,
        IGameAdapterRegistry adapters)
    {
        if (!Enum.IsDefined(options.Mode))
        {
            throw Invalid("mode_invalid", "The shutdown mode is invalid.", "mode");
        }

        var message = options.WarningMessage?.Trim();
        if (!options.WarnPlayers)
        {
            if (!string.IsNullOrEmpty(message))
            {
                throw Invalid("warning_message_requires_countdown",
                    "A warning message is only sent with the five-minute countdown.", "warningMessage");
            }

            return;
        }

        if (options.Mode != ShutdownMode.Graceful)
        {
            throw Invalid("countdown_requires_graceful", "A countdown is only available for a graceful shutdown.", "warnPlayers");
        }

        capabilities.Require(context, FeatureKeys.GracefulShutdown);
        capabilities.Require(context, FeatureKeys.GameCommands);
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        var adapter = context.Adapter is { } registered && context.AdapterConfigurationJson is { } json
            ? adapters.Find(registered.Key) as IGameRuntimeAdapter
            : null;
        if (message.Length > MaxWarningMessageLength ||
            adapter?.BroadcastCommand(context.AdapterConfigurationJson!, message) is null)
        {
            throw Invalid("warning_message_invalid",
                $"The warning message must be a single line of at most {MaxWarningMessageLength} characters without " +
                "control or formatting characters.", "warningMessage");
        }
    }

    // The countdown text players see at each mark.
    public static string WarningText(string verb, string remaining, string? message) =>
        string.IsNullOrWhiteSpace(message)
            ? $"The server will {verb} in {remaining}."
            : $"The server will {verb} in {remaining}. {message.Trim()}";

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);
}
