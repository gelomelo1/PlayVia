using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

public sealed class PlatformUserProvisionerTests
{
    [Fact]
    public async Task EnsureExistsCreatesAndSynchronizesConfirmedPasswordlessUser()
    {
        await using var services = CreateServices();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        await PlatformUserProvisioner.EnsureExistsAsync(
            userManager,
            "noreply@playvia.test");
        var originalUser = await userManager.FindByIdAsync(
            PlatformUserProvisioner.UserId.ToString());

        Assert.NotNull(originalUser);
        Assert.Equal("PlayVia", originalUser.DisplayName);
        Assert.Equal("PLAYVIA", originalUser.NormalizedDisplayName);
        Assert.Equal("noreply@playvia.test", originalUser.Email);
        Assert.True(originalUser.EmailConfirmed);
        Assert.Null(originalUser.PasswordHash);

        await PlatformUserProvisioner.EnsureExistsAsync(
            userManager,
            "noreply@playvia.test");
        await PlatformUserProvisioner.EnsureExistsAsync(
            userManager,
            "platform@playvia.test");

        var updatedUser = await userManager.FindByIdAsync(
            PlatformUserProvisioner.UserId.ToString());
        Assert.NotNull(updatedUser);
        Assert.Equal(originalUser.Id, updatedUser.Id);
        Assert.Equal("platform@playvia.test", updatedUser.Email);
        Assert.Equal("platform@playvia.test", updatedUser.UserName);
        Assert.True(updatedUser.EmailConfirmed);
        Assert.Null(updatedUser.PasswordHash);
    }

    [Fact]
    public async Task EnsureExistsDoesNotTakeOverAnExistingUserWithSenderEmail()
    {
        await using var services = CreateServices();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var existingUser = new ApplicationUser
        {
            UserName = "noreply@playvia.test",
            Email = "noreply@playvia.test",
            DisplayName = "ExistingUser",
            NormalizedDisplayName = "EXISTINGUSER",
            EmailConfirmed = true
        };
        Assert.True((await userManager.CreateAsync(existingUser)).Succeeded);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => PlatformUserProvisioner.EnsureExistsAsync(
                userManager,
                "noreply@playvia.test"));

        Assert.Contains("already belongs to a different user", exception.Message);
        Assert.Equal(
            existingUser.Id,
            (await userManager.FindByEmailAsync("noreply@playvia.test"))?.Id);
    }

    [Fact]
    public async Task DevelopmentSampleDataCreatesPublicCatalogDefinition()
    {
        await using var services = CreateServices();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        await PlatformUserProvisioner.EnsureExistsAsync(
            userManager,
            "noreply@playvia.test");
        var database = services.GetRequiredService<PlayViaDbContext>();

        await DevelopmentSampleDataSeeder.EnsureExistsAsync(database);
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(database);

        var game = await database.Games.SingleAsync(
            item => item.ExternalProvider == "igdb"
                && item.ExternalGameId == "121");
        Assert.True(game.IsActive);

        var definition = await database.ServerDefinitions
            .Include(item => item.Versions)
            .SingleAsync(item => item.GameId == game.Id);
        Assert.Equal(PlatformUserProvisioner.UserId, definition.OwnerUserId);
        Assert.Equal(PublisherType.Platform, definition.PublisherType);
        Assert.Equal(ServerDefinitionVisibility.Public, definition.Visibility);
        Assert.Equal(ServerDefinitionStatus.Published, definition.Status);
        var version = Assert.Single(definition.Versions);
        Assert.Equal(ServerDefinitionVersionStatus.Published, version.Status);
        Assert.NotNull(version.ArtifactId);
        Assert.NotNull(version.PublishedAt);
        Assert.NotNull(version.ResolvedManifestJson);
        Assert.True(await database.Artifacts.AnyAsync(
            item => item.Id == version.ArtifactId));

        var catalog = await new GameCatalogRepository(database)
            .GetActiveGameDetailsByIdAsync(game.Id, CancellationToken.None);
        Assert.NotNull(catalog);
        Assert.Equal(definition.Id, Assert.Single(catalog.ServerDefinitions).Id);
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PlayViaDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<ApplicationUser>(options =>
                options.User.RequireUniqueEmail = true)
            .AddEntityFrameworkStores<PlayViaDbContext>();
        return services.BuildServiceProvider();
    }
}
