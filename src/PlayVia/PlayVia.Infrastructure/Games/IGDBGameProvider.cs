using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Games;

public sealed class IGDBGameProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<IGDBOptions> options,
    ILogger<IGDBGameProvider> logger) : IExternalGameProvider
{
    public const string ProviderNameValue = "igdb";
    public const string ApiClientName = "IGDB";
    public const string OAuthClientName = "TwitchOAuth";

    private static readonly Uri OAuthEndpoint =
        new("https://id.twitch.tv/oauth2/token");
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _tokenExpiresAt;

    public string ProviderName => ProviderNameValue;

    public async Task<IReadOnlyDictionary<string, ExternalGameMetadata>> GetGamesAsync(
        IReadOnlyCollection<string> externalGameIds,
        CancellationToken cancellationToken)
    {
        var requestedIds = externalGameIds
            .Select(id => (ExternalId: id, ParsedId: ParseExternalId(id)))
            .Where(item => item.ParsedId.HasValue)
            .ToArray();
        var games = new Dictionary<string, ExternalGameMetadata>(
            StringComparer.Ordinal);

        if (requestedIds.Length == 0)
        {
            return games;
        }

        var clientId = options.Value.ClientId.Trim();
        var clientSecret = options.Value.ClientSecret.Trim();
        if (clientId.Length == 0 || clientSecret.Length == 0)
        {
            throw new ExternalGameProviderException(
                ProviderName,
                "IGDB credentials are not configured.");
        }

        var accessToken = await GetAccessTokenAsync(
            clientId,
            clientSecret,
            cancellationToken);
        var httpClient = httpClientFactory.CreateClient(ApiClientName);
        foreach (var batch in requestedIds.Chunk(500))
        {
            var ids = batch
                .Select(item => item.ParsedId!.Value)
                .Distinct()
                .ToArray();
            var query = $"fields name,summary,genres.name,themes.name,keywords.name,cover.image_id,artworks.image_id; where id = ({string.Join(",", ids)});";

            using var request = new HttpRequestMessage(HttpMethod.Post, "games")
            {
                Content = new StringContent(query, Encoding.UTF8, "text/plain")
            };
            request.Headers.Add("Client-ID", clientId);
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await SendAsync(
                httpClient,
                request,
                "game metadata",
                cancellationToken);
            var responseGames = await DeserializeAsync<IgdbGameResponse[]>(
                response,
                "game metadata",
                cancellationToken);

            foreach (var game in responseGames)
            {
                foreach (var requested in batch.Where(
                             item => item.ParsedId == game.Id))
                {
                    games[requested.ExternalId] = Map(game);
                }
            }
        }

        return games;
    }

    private async Task<string> GetAccessTokenAsync(
        string clientId,
        string clientSecret,
        CancellationToken cancellationToken)
    {
        if (_accessToken is not null &&
            _tokenExpiresAt > DateTimeOffset.UtcNow)
        {
            return _accessToken;
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is not null &&
                _tokenExpiresAt > DateTimeOffset.UtcNow)
            {
                return _accessToken;
            }

            var httpClient = httpClientFactory.CreateClient(OAuthClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, OAuthEndpoint)
            {
                Content = new FormUrlEncodedContent(
                [
                    new KeyValuePair<string, string>("client_id", clientId),
                    new KeyValuePair<string, string>("client_secret", clientSecret),
                    new KeyValuePair<string, string>(
                        "grant_type",
                        "client_credentials")
                ])
            };
            using var response = await SendAsync(
                httpClient,
                request,
                "Twitch OAuth",
                cancellationToken);
            var token = await DeserializeAsync<TwitchTokenResponse>(
                response,
                "Twitch OAuth",
                cancellationToken);

            if (string.IsNullOrWhiteSpace(token.AccessToken) ||
                token.ExpiresIn <= 0)
            {
                throw new ExternalGameProviderException(
                    ProviderName,
                    "Twitch OAuth returned an invalid access token.");
            }

            _accessToken = token.AccessToken;
            var safetyWindow = Math.Min(60, Math.Max(1, token.ExpiresIn / 10));
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(
                Math.Max(0, token.ExpiresIn - safetyWindow));
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                exception,
                "IGDB provider request failed during {Operation}.",
                operation);
            throw new ExternalGameProviderException(
                ProviderName,
                $"IGDB {operation} request failed.",
                exception);
        }
        catch (TaskCanceledException exception)
            when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "IGDB provider request timed out during {Operation}.",
                operation);
            throw new ExternalGameProviderException(
                ProviderName,
                $"IGDB {operation} request timed out.",
                exception);
        }

        if (!response.IsSuccessStatusCode)
        {
            var retryAfter = response.Headers.RetryAfter?.Delta;
            if (retryAfter is null && response.Headers.RetryAfter?.Date is { } retryDate)
            {
                retryAfter = retryDate - DateTimeOffset.UtcNow;
            }

            int? retryAfterSeconds = retryAfter.HasValue
                ? (int)Math.Clamp(
                    Math.Ceiling(retryAfter.Value.TotalSeconds),
                    1d,
                    int.MaxValue)
                : null;
            var upstreamStatusCode = response.StatusCode;
            logger.LogWarning(
                "IGDB provider returned HTTP {StatusCode} during {Operation}.",
                (int)upstreamStatusCode,
                operation);
            response.Dispose();
            throw new ExternalGameProviderException(
                ProviderName,
                $"IGDB {operation} request failed.",
                upstreamStatusCode: upstreamStatusCode,
                retryAfterSeconds: retryAfterSeconds);
        }

        return response;
    }

    private async Task<T> DeserializeAsync<T>(
        HttpResponseMessage response,
        string operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(
                cancellationToken);
            var value = await JsonSerializer.DeserializeAsync<T>(
                stream,
                JsonOptions,
                cancellationToken);
            return value ?? throw new JsonException("The response was empty.");
        }
        catch (JsonException exception)
        {
            logger.LogWarning(
                exception,
                "IGDB provider returned an invalid response during {Operation}.",
                operation);
            throw new ExternalGameProviderException(
                ProviderName,
                $"IGDB returned invalid {operation} data.",
                exception);
        }
        catch (IOException exception)
        {
            logger.LogWarning(
                exception,
                "IGDB response could not be read during {Operation}.",
                operation);
            throw new ExternalGameProviderException(
                ProviderName,
                $"IGDB {operation} response could not be read.",
                exception);
        }
    }

    private static ulong? ParseExternalId(string externalId) =>
        ulong.TryParse(
            externalId,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var parsedId) && parsedId > 0
            ? parsedId
            : null;

    private static ExternalGameMetadata Map(IgdbGameResponse game)
    {
        var tags = (game.Keywords ?? [])
            .Concat(game.Themes ?? [])
            .Select(item => item.Name)
            .OfType<string>()
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        var coverImage = ImageUrl(game.Cover?.ImageId, "cover_big");
        var bannerImage = ImageUrl(
            game.Artworks?.FirstOrDefault()?.ImageId ?? game.Cover?.ImageId,
            "1080p");

        return new ExternalGameMetadata(
            game.Name,
            game.Summary,
            tags,
            coverImage,
            bannerImage,
            game.Genres?.FirstOrDefault(genre =>
                !string.IsNullOrWhiteSpace(genre.Name))?.Name);
    }

    private static string ImageUrl(string? imageId, string size) =>
        string.IsNullOrWhiteSpace(imageId)
            ? string.Empty
            : $"https://images.igdb.com/igdb/image/upload/t_{size}/{imageId}.jpg";

    private sealed record TwitchTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record IgdbGameResponse
    {
        public ulong Id { get; init; }
        public string? Name { get; init; }
        public string? Summary { get; init; }
        public IgdbNamedEntity[]? Genres { get; init; }
        public IgdbNamedEntity[]? Themes { get; init; }
        public IgdbNamedEntity[]? Keywords { get; init; }
        public IgdbImage? Cover { get; init; }
        public IgdbImage[]? Artworks { get; init; }
    }

    private sealed record IgdbNamedEntity(string? Name);

    private sealed record IgdbImage(
        [property: JsonPropertyName("image_id")] string? ImageId);
}
