namespace GreenLock.Storage;

/// <summary>
/// Represents real-time progress information during folder operations.
/// </summary>
public readonly record struct FolderProgressInfo(
    string CurrentItem,
    int ItemsCompleted,
    int TotalItems,
    long BytesProcessed,
    long TotalBytes);
