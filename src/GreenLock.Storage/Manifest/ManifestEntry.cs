using System;

namespace GreenLock.Storage.Manifest;

/// <summary>
/// Represents a file or directory entry inside a protected-folder manifest per EMS Chapter 3.
/// </summary>
public sealed record ManifestEntry
{
    public Guid EntryId { get; init; }
    public Guid ParentEntryId { get; init; } // Guid.Empty for root entries
    public bool IsDirectory { get; init; }
    public string RelativePath { get; init; }
    public Guid? ObjectId { get; init; } // Unique random identifier for encrypted file object (null for directory)
    public long PlaintextSize { get; init; }
    public DateTimeOffset ModifiedUtc { get; init; }

    public ManifestEntry(
        Guid entryId,
        Guid parentEntryId,
        bool isDirectory,
        string relativePath,
        Guid? objectId,
        long plaintextSize,
        DateTimeOffset modifiedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        EntryId = entryId;
        ParentEntryId = parentEntryId;
        IsDirectory = isDirectory;
        RelativePath = PathSafety.NormalizeAndValidateRelativePath(relativePath);
        ObjectId = isDirectory ? null : (objectId ?? Guid.NewGuid());
        PlaintextSize = plaintextSize;
        ModifiedUtc = modifiedUtc;
    }
}
