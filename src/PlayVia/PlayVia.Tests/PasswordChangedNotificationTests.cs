using System.Text;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Authentication;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

public sealed class PasswordChangedNotificationTests
{
    [Fact]
    public async Task SuccessfulPasswordChangeQueuesNotificationAfterPasswordUpdate()
    {
        var backgroundJobs = new RecordingBackgroundJobClient();
        await using var services = CreateServices(backgroundJobs);
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateVerifiedUserAsync(userManager);
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetRequest = CreateResetRequest(user, resetToken, "NewStrongPassword123!");
        var authService = CreateAuthService(services, backgroundJobs);

        var succeeded = await authService.ResetPasswordAsync(
            resetRequest,
            CancellationToken.None);

        Assert.True(succeeded);
        Assert.True(await userManager.CheckPasswordAsync(user, resetRequest.Password));
        Assert.Equal(1, backgroundJobs.CreateCount);
        Assert.NotNull(backgroundJobs.Job);
        Assert.Equal(typeof(IPasswordChangedEmailJob), backgroundJobs.Job.Type);
        Assert.Equal("SendAsync", backgroundJobs.Job.Method.Name);
        Assert.Equal(user.Id, Assert.IsType<Guid>(backgroundJobs.Job.Args[0]));
    }

    [Fact]
    public async Task QueueFailureDoesNotUndoSuccessfulPasswordChange()
    {
        var backgroundJobs = new RecordingBackgroundJobClient
        {
            ThrowOnCreate = true
        };
        await using var services = CreateServices(backgroundJobs);
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateVerifiedUserAsync(userManager);
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var request = CreateResetRequest(user, resetToken, "NewStrongPassword123!");
        var authService = CreateAuthService(services, backgroundJobs);

        var succeeded = await authService.ResetPasswordAsync(
            request,
            CancellationToken.None);

        Assert.True(succeeded);
        Assert.True(await userManager.CheckPasswordAsync(user, request.Password));
        Assert.Equal(1, backgroundJobs.CreateCount);
    }

    [Fact]
    public async Task FailedPasswordChangeDoesNotQueueNotification()
    {
        var backgroundJobs = new RecordingBackgroundJobClient();
        await using var services = CreateServices(backgroundJobs);
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateVerifiedUserAsync(userManager);
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var request = CreateResetRequest(user, resetToken, "weak");
        var authService = CreateAuthService(services, backgroundJobs);

        var succeeded = await authService.ResetPasswordAsync(
            request,
            CancellationToken.None);

        Assert.False(succeeded);
        Assert.True(await userManager.CheckPasswordAsync(user, "OldStrongPassword123!"));
        Assert.Equal(0, backgroundJobs.CreateCount);
    }

    [Fact]
    public async Task NotificationJobSendsOnlyToVerifiedAccountEmailWithoutCredentials()
    {
        await using var services = CreateServices(new RecordingBackgroundJobClient());
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var emailSender = new RecordingEmailSender();
        var user = await CreateVerifiedUserAsync(userManager);
        var emailJob = new PasswordChangedEmailJob(userManager, emailSender);

        await emailJob.SendAsync(user.Id, CancellationToken.None);

        Assert.Equal(user.Email, emailSender.Recipient);
        Assert.Equal("Your PlayVia password was changed", emailSender.Subject);
        Assert.Contains("changed successfully", emailSender.HtmlBody);
        Assert.DoesNotContain("NewStrongPassword123!", emailSender.HtmlBody);
        Assert.DoesNotContain("token", emailSender.HtmlBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NotificationJobDoesNotSendToAnUnverifiedAddress()
    {
        await using var services = CreateServices(new RecordingBackgroundJobClient());
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var emailSender = new RecordingEmailSender();
        var user = new ApplicationUser
        {
            UserName = "unverified@example.test",
            Email = "unverified@example.test",
            EmailConfirmed = false,
            DisplayName = "Unverified User",
            NormalizedDisplayName = "UNVERIFIED USER"
        };
        var result = await userManager.CreateAsync(user, "OldStrongPassword123!");
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        var emailJob = new PasswordChangedEmailJob(userManager, emailSender);

        await emailJob.SendAsync(user.Id, CancellationToken.None);

        Assert.Null(emailSender.Recipient);
    }

    private static ServiceProvider CreateServices(
        IBackgroundJobClient backgroundJobClient)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();
        services.AddDbContext<PlayViaDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddEntityFrameworkStores<PlayViaDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        services.AddSingleton(backgroundJobClient);
        return services.BuildServiceProvider();
    }

    private static async Task<ApplicationUser> CreateVerifiedUserAsync(
        UserManager<ApplicationUser> userManager)
    {
        var user = new ApplicationUser
        {
            UserName = "user@example.test",
            Email = "user@example.test",
            EmailConfirmed = true,
            DisplayName = "Test User",
            NormalizedDisplayName = "TEST USER"
        };
        var result = await userManager.CreateAsync(user, "OldStrongPassword123!");
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return user;
    }

    private static ResetPasswordRequest CreateResetRequest(
        ApplicationUser user,
        string resetToken,
        string password) =>
        new()
        {
            UserId = user.Id,
            Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(resetToken)),
            Password = password
        };

    private static IdentityAuthService CreateAuthService(
        IServiceProvider services,
        IBackgroundJobClient backgroundJobClient) =>
        new(
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<SignInManager<ApplicationUser>>(),
            backgroundJobClient,
            services.GetRequiredService<IDataProtectionProvider>(),
            NullLogger<IdentityAuthService>.Instance);

    private sealed class RecordingBackgroundJobClient : IBackgroundJobClient
    {
        public Job? Job { get; private set; }
        public int CreateCount { get; private set; }
        public bool ThrowOnCreate { get; init; }

        public string Create(Job job, IState state)
        {
            CreateCount++;
            if (ThrowOnCreate)
            {
                throw new InvalidOperationException("Queue unavailable.");
            }

            Job = job;
            return "job-id";
        }

        public bool ChangeState(string jobId, IState state, string expectedState) =>
            true;
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public string? Recipient { get; private set; }
        public string? Subject { get; private set; }
        public string? HtmlBody { get; private set; }

        public Task SendHtmlAsync(
            string recipient,
            string subject,
            string htmlBody,
            CancellationToken cancellationToken)
        {
            Recipient = recipient;
            Subject = subject;
            HtmlBody = htmlBody;
            return Task.CompletedTask;
        }
    }
}
