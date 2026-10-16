using System.Security.Cryptography;
using System.Text;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Validations;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Services;

public sealed class EmailFirstRegistrationService(
    PlayViaDbContext database,
    UserManager<ApplicationUser> userManager,
    ILookupNormalizer normalizer,
    IDataProtectionProvider dataProtectionProvider,
    IBackgroundJobClient backgroundJobClient,
    ILogger<EmailFirstRegistrationService> logger) : IRegistrationService
{
    private static readonly TimeSpan EmailWindow = TimeSpan.FromDays(1);
    private readonly IDataProtector tokenProtector =
        dataProtectionProvider.CreateProtector("PlayVia.RegistrationEmailToken.v1");

    public async Task StartAsync(
        string email,
        bool resend,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cleanEmail = email.Trim();
        var normalizedEmail = normalizer.NormalizeEmail(cleanEmail);
        if (string.IsNullOrWhiteSpace(normalizedEmail))
        {
            return;
        }

        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);

            if (await userManager.FindByEmailAsync(cleanEmail) is { EmailConfirmed: true })
            {
                QueueNoOpEmail();
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var now = DateTimeOffset.UtcNow;
            var pending = await database.PendingRegistrations
                .FromSqlInterpolated(
                    $"SELECT * FROM \"PendingRegistrations\" WHERE \"NormalizedEmail\" = {normalizedEmail} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);

            if (pending is not null && pending.IsRegistrationExpired(now))
            {
                database.PendingRegistrations.Remove(pending);
                await database.SaveChangesAsync(cancellationToken);
                pending = null;
            }

            if (pending is null)
            {
                var secret = CreateToken();
                pending = new PendingRegistration
                {
                    Email = cleanEmail,
                    NormalizedEmail = normalizedEmail,
                    VerificationTokenHash = HashToken(secret),
                    ProtectedVerificationToken = tokenProtector.Protect(secret),
                    VerificationTokenExpiresAt = now.Add(PendingRegistration.VerificationLifetime),
                    LastVerificationEmailAt = now,
                    EmailCountWindowStartedAt = now,
                    VerificationEmailCount = 1,
                    TokenVersion = 1
                };
                database.PendingRegistrations.Add(pending);
                await database.SaveChangesAsync(cancellationToken);
                QueueEmail(pending);
            }
            else
            {
                var withinWindow = pending.EmailCountWindowStartedAt > now - EmailWindow;
                if (withinWindow && pending.VerificationEmailCount >= 5)
                {
                    QueueNoOpEmail();
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }

                var tokenExpired = pending.IsVerificationTokenExpired(now);
                if (resend || tokenExpired)
                {
                    var secret = CreateToken();
                    pending.VerificationTokenHash = HashToken(secret);
                    pending.ProtectedVerificationToken = tokenProtector.Protect(secret);
                    pending.VerificationTokenExpiresAt = now.Add(PendingRegistration.VerificationLifetime);
                    pending.LastVerificationEmailAt = now;
                    pending.TokenVersion++;
                    if (!withinWindow)
                    {
                        pending.EmailCountWindowStartedAt = now;
                        pending.VerificationEmailCount = 0;
                    }

                    pending.VerificationEmailCount++;
                    await database.SaveChangesAsync(cancellationToken);
                    QueueEmail(pending);
                }
                else
                {
                    QueueNoOpEmail();
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            logger.LogInformation("Concurrent registration request reused an existing email address.");
            QueueNoOpEmail();
        }
    }

    public async Task<RegistrationVerificationResponse> VerifyAsync(
        VerifyRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pending = await database.PendingRegistrations
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == request.RegistrationId, cancellationToken);

        if (pending is null)
        {
            var completed = await database.Users
                .AsNoTracking()
                .AnyAsync(user => user.CompletedRegistrationId == request.RegistrationId, cancellationToken);
            return new RegistrationVerificationResponse(
                false,
                completed ? "already-completed" : "invalid");
        }

        var now = DateTimeOffset.UtcNow;
        if (pending.IsRegistrationExpired(now))
        {
            return new RegistrationVerificationResponse(false, "registration-expired");
        }

        if (pending.IsVerificationTokenExpired(now))
        {
            return new RegistrationVerificationResponse(false, "token-expired");
        }

        var tokenMatches = TokenMatches(pending, request.Token);
        return new RegistrationVerificationResponse(tokenMatches, tokenMatches ? null : "invalid");
    }

    public async Task<DisplayNameAvailabilityResponse> CheckDisplayNameAsync(
        string displayName,
        CancellationToken cancellationToken)
    {
        var candidate = displayName.Trim();
        if (!DisplayNamePolicy.IsValid(candidate))
        {
            return new DisplayNameAvailabilityResponse(
                false,
                false,
                "Use 3-32 letters, numbers, underscores, or hyphens.");
        }

        var normalized = DisplayNamePolicy.Normalize(candidate);
        var available = !await database.Users
            .AsNoTracking()
            .AnyAsync(x => x.NormalizedDisplayName == normalized, cancellationToken);
        return new DisplayNameAvailabilityResponse(
            true,
            available,
            available ? null : "That display name is already taken.");
    }

    public async Task<RegistrationCompletionResult> CompleteAsync(
        CompleteRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var displayName = request.DisplayName.Trim();
        if (!DisplayNamePolicy.IsValid(displayName))
        {
            return new RegistrationCompletionResult(
                false,
                "Use 3-32 letters, numbers, underscores, or hyphens.");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var pending = await database.PendingRegistrations
            .FromSqlInterpolated(
                $"SELECT * FROM \"PendingRegistrations\" WHERE \"Id\" = {request.RegistrationId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (pending is null)
        {
            var completed = await database.Users
                .AsNoTracking()
                .AnyAsync(user => user.CompletedRegistrationId == request.RegistrationId, cancellationToken);
            return new RegistrationCompletionResult(
                false,
                completed ? "This registration has already been completed." : "The registration link is invalid or expired.");
        }

        if (pending.IsRegistrationExpired(now)
            || pending.IsVerificationTokenExpired(now)
            || !TokenMatches(pending, request.Token))
        {
            return new RegistrationCompletionResult(false, "The registration link is invalid or expired.");
        }

        var normalizedDisplayName = DisplayNamePolicy.Normalize(displayName);
        if (await database.Users.AnyAsync(
                x => x.NormalizedDisplayName == normalizedDisplayName,
                cancellationToken))
        {
            return new RegistrationCompletionResult(false, "That display name is already taken.");
        }

        try
        {
            var user = new ApplicationUser
            {
                UserName = pending.Email,
                Email = pending.Email,
                EmailConfirmed = true,
                DisplayName = displayName,
                NormalizedDisplayName = normalizedDisplayName,
                CompletedRegistrationId = pending.Id
            };
            var creation = await userManager.CreateAsync(user, request.Password);
            if (!creation.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                var message = creation.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName")
                    ? "The registration could not be completed."
                    : string.Join(" ", creation.Errors.Select(error => error.Description));
                return new RegistrationCompletionResult(false, message);
            }

            database.PendingRegistrations.Remove(pending);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation("Registration completion conflicted with a unique database constraint.");
            return new RegistrationCompletionResult(false, "That email or display name is already in use.");
        }

        return new RegistrationCompletionResult(true, null);
    }

    private void QueueEmail(PendingRegistration pending)
    {
        backgroundJobClient.Enqueue<IRegistrationEmailJob>(
            job => job.SendAsync(pending.Id, pending.TokenVersion, CancellationToken.None));
    }

    private void QueueNoOpEmail() =>
        backgroundJobClient.Enqueue<IRegistrationEmailJob>(
            job => job.SendAsync(Guid.Empty, 0, CancellationToken.None));

    private static string CreateToken() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private static byte[] HashToken(string token) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static bool TokenMatches(PendingRegistration pending, string token)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                pending.VerificationTokenHash,
                HashToken(token));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
