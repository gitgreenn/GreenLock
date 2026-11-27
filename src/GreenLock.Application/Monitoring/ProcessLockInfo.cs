namespace GreenLock.Application.Monitoring;

/// <summary>
/// Details of a process holding an active lock or handle on a file.
/// </summary>
public readonly record struct ProcessLockInfo(
    int ProcessId,
    string ProcessName,
    string FilePath);
