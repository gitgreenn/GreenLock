using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GreenLock.Application.Monitoring;

/// <summary>
/// Monitors open process handles and sharing violations on working directory files per APIIS Section 13.2.
/// </summary>
public interface IFileUseMonitor
{
    /// <summary>
    /// Checks all files in the target directory for active application locks and open handles.
    /// </summary>
    Task<FileUseSnapshot> GetUseSnapshotAsync(
        Guid sessionId,
        string directoryPath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a specific set of file paths for active locks.
    /// </summary>
    Task<IReadOnlyList<ProcessLockInfo>> CheckFileLocksAsync(
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default);
}
