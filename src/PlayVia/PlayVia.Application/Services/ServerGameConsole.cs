using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// The game console of one running server, reached through its hosting mode's
// deployment strategy. Arguments come from the adapter, never from a client;
// failures become safe GameConsoleException messages.
public sealed class ServerGameConsole(
    IDeploymentStrategy strategy,
    ServerRuntimeReference server,
    string service,
    ServerLifecycleOptions options,
    ILogger logger) : IGameConsole
{
    public async Task<string> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        try
        {
            var result = await strategy.ExecuteAsync(
                server, service, arguments, options.ConsoleCommandTimeout, cancellationToken);
            if (result.TimedOut)
            {
                throw new GameConsoleException("The game server did not answer in time.");
            }

            if (result.ExitCode != 0)
            {
                throw new GameConsoleException(
                    "The game console did not accept the command. The server may still be starting.");
            }

            return result.Output.Length <= options.MaxConsoleOutputCharacters
                ? result.Output
                : result.Output[..options.MaxConsoleOutputCharacters];
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "Console of server {ServerId} is unavailable.", server.ServerInstanceId);
            throw new GameConsoleException("The game console is currently unavailable.", exception);
        }
    }
}
