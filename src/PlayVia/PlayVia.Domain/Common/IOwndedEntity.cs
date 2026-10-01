namespace PlayVia.Domain.Common;

public interface IOwnedEntity
{
    Guid OwnerUserId { get; }
}