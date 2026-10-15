using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PlayVia.Infrastructure.Games;

namespace PlayVia.Tests;

public sealed class IGDBGameProviderTests
{
    [Fact]
    public async Task ProviderBatchesIdsCachesTokenAndSafelyMapsMissingImages()
    {
        var oauthRequests = 0;
        var apiRequests = new List<string>();
        var authHeaders = new List<string?>();
        using var clientFactory = new FakeHttpClientFactory(
            new FakeHttpMessageHandler((_, _) =>
            {
                oauthRequests++;
                return Task.FromResult(JsonResponse(
                    """{"access_token":"cached-token","expires_in":3600}"""));
            }),
            new FakeHttpMessageHandler(async (request, cancellationToken) =>
            {
                apiRequests.Add(await request.Content!.ReadAsStringAsync(
                    cancellationToken));
                authHeaders.Add(request.Headers.Authorization?.ToString());
                return JsonResponse(
                    """
                    [
                      {
                        "id": 1,
                        "name": "Mapped game",
                        "summary": "Game summary",
                        "genres": [{"name": "Adventure"}],
                        "themes": [{"name": "Fantasy"}],
                        "keywords": [
                          {"name": "Magic"},
                          {"name": "Quest"},
                          {"name": "Combat"},
                          {"name": "Lore"},
                          {"name": "Crafting"},
                          {"name": "Extra"}
                        ],
                        "cover": {"image_id": "cover-id"},
                        "artworks": [{"image_id": "art-id"}]
                      },
                      {
                        "id": 2,
                        "name": "Game with missing artwork",
                        "genres": [],
                        "themes": null,
                        "keywords": null,
                        "cover": null,
                        "artworks": []
                      }
                    ]
                    """);
            }));
        var provider = new IGDBGameProvider(
            clientFactory,
            Options.Create(new IGDBOptions
            {
                ClientId = "test-client",
                ClientSecret = "test-secret"
            }),
            NullLogger<IGDBGameProvider>.Instance);

        var games = await provider.GetGamesAsync(
            ["1", "invalid", "2"],
            CancellationToken.None);
        await provider.GetGamesAsync(["1"], CancellationToken.None);

        Assert.Equal(1, oauthRequests);
        Assert.Equal(2, apiRequests.Count);
        Assert.Contains("where id = (1,2)", apiRequests[0]);
        Assert.All(authHeaders, header => Assert.Equal("Bearer cached-token", header));

        var mapped = games["1"];
        Assert.Equal("Mapped game", mapped.Name);
        Assert.Equal("Game summary", mapped.Description);
        Assert.Equal(
            ["Magic", "Quest", "Combat", "Lore", "Crafting"],
            mapped.Tags);
        Assert.Equal("Adventure", mapped.Genre);
        Assert.Equal(
            "https://images.igdb.com/igdb/image/upload/t_cover_big/cover-id.jpg",
            mapped.CoverImage);
        Assert.Equal(
            "https://images.igdb.com/igdb/image/upload/t_1080p/art-id.jpg",
            mapped.BannerImage);

        var missingArtwork = games["2"];
        Assert.Null(missingArtwork.Description);
        Assert.Empty(missingArtwork.Tags!);
        Assert.Equal(string.Empty, missingArtwork.CoverImage);
        Assert.Equal(string.Empty, missingArtwork.BannerImage);
        Assert.Null(missingArtwork.Genre);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        };

    private sealed class FakeHttpClientFactory(
        HttpMessageHandler oauthHandler,
        HttpMessageHandler apiHandler) : IHttpClientFactory, IDisposable
    {
        private readonly HttpClient _oauthClient = new(oauthHandler);
        private readonly HttpClient _apiClient = new(apiHandler)
        {
            BaseAddress = new Uri("https://api.igdb.com/v4/")
        };

        public HttpClient CreateClient(string name) => name switch
        {
            IGDBGameProvider.OAuthClientName => _oauthClient,
            IGDBGameProvider.ApiClientName => _apiClient,
            _ => throw new InvalidOperationException(
                $"Unexpected HTTP client name: {name}")
        };

        public void Dispose()
        {
            _oauthClient.Dispose();
            _apiClient.Dispose();
        }
    }

    private sealed class FakeHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
