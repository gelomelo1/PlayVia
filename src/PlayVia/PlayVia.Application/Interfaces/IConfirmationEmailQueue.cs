namespace PlayVia.Application.Interfaces;

public interface IConfirmationEmailQueue
{
    void Enqueue(Guid userId);
}
