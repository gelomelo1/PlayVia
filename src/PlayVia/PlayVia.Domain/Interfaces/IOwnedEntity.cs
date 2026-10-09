namespace PlayVia.Domain.Interfaces;

public interface IOwnedEntity
{
    Guid OwnerUserId { get; }
}