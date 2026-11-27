using System;

namespace GreenLock.Storage.History;

/// <summary>
/// Metadata describing an encrypted generation within a protected folder's history per APIIS Section 14.
/// </summary>
public sealed record EncryptedGenerationInfo(
    Guid GenerationId,
    ulong GenerationNumber,
    DateTimeOffset CreatedUtc,
    int EntryCount,
    long TotalPlaintextSize,
    bool IsCurrent);
