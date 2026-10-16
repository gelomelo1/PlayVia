using System;
using PlayVia.Domain.Interfaces;

namespace PlayVia.Domain.Entities;

public sealed class Secret : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }

    public string Name { get; set; } = string.Empty;

    public byte[] EncryptedPayload { get; set; } = [];

    // A kulcs azonosítója, nem maga a titkosítási kulcs.
    public string EncryptionKeyId { get; set; } = string.Empty;

    public ApplicationUser OwnerUser { get; set; } = null!;
}
