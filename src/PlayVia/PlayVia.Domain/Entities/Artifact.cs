using System;
using PlayVia.Domain.Common;

namespace PlayVia.Domain.Entities;

public sealed class Artifact : Entity
{
    public string Sha256 { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
}
