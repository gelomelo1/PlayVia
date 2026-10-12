using Hangfire;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Authentication;

public sealed class HangfireConfirmationEmailQueue(
    IBackgroundJobClient backgroundJobClient) : IConfirmationEmailQueue
{
    public void Enqueue(Guid userId)
    {
        backgroundJobClient.Enqueue<IEmailConfirmationJob>(
            job => job.SendAsync(userId));
    }
}
