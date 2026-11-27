using System;
using System.Collections.Generic;
using GreenLock.Core;

namespace GreenLock.Storage.Manifest;

/// <summary>
/// Logical snapshot of a protected folder's directory graph and object index (EMS Chapter 3 &amp; DBSS Chapter 7).
/// </summary>
public sealed record ManifestModel
{
    public ushort FormatVersion { get; init; } = 1;
    public Guid FolderId { get; init; }
    public Guid GenerationId { get; init; }
    public ulong GenerationNumber { get; init; } = 1;
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public FilenamePrivacyMode PrivacyMode { get; init; } = FilenamePrivacyMode.Privacy;
    public IReadOnlyList<ManifestEntry> Entries { get; init; }

    public ManifestModel(
        Guid folderId,
        Guid generationId,
        ulong generationNumber,
        FilenamePrivacyMode privacyMode,
        IReadOnlyList<ManifestEntry> entries,
        DateTimeOffset? createdUtc = null,
        ushort formatVersion = 1)
    {
        ArgumentNullException.ThrowIfNull(entries);

        FolderId = folderId;
        GenerationId = generationId;
        GenerationNumber = generationNumber;
        PrivacyMode = privacyMode;
        Entries = entries;
        CreatedUtc = createdUtc ?? DateTimeOffset.UtcNow;
        FormatVersion = formatVersion;
    }
}
