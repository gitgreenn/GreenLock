using System;

namespace GreenLock.UI.Common;

public sealed record RecentOperationItem(
    string ItemName,
    string OperationType, // "Encrypt", "Decrypt", "Session", "Rollback"
    DateTime Timestamp,
    bool Succeeded,
    string Summary);

public sealed class SelectedBatchItem
{
    public string FullPath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long SizeBytes { get; set; }
    public string FormattedSize => IsDirectory ? "Folder" : $"{SizeBytes / 1024.0:F1} KB";
    public string IconKind => IsDirectory ? "📁" : "📄";
}
