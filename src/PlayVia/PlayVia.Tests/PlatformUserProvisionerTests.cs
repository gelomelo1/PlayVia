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
