using System.Net;

namespace PlayVia.Application.Exceptions;

public sealed class ExternalGameProviderException(
    string providerName,
    string message,
    Exception? innerException = null,
    HttpStatusCode? upstreamStatusCode = null,
    int? retryAfterSeconds = null)
    : Exception(message, innerException)
{
    public string ProviderName { get; } = providerName;
    public HttpStatusCode? UpstreamStatusCode { get; } = upstreamStatusCode;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}
