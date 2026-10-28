namespace PlayVia.Application.Exceptions;

// A failed game-console command. Message is safe to show; raw output and
// runtime details stay in the inner exception and server logs.
public sealed class GameConsoleException(string message, Exception? innerException = null)
    : Exception(message, innerException);
