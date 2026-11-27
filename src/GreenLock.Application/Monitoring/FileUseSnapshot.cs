using System;
using System.Collections.Generic;

namespace GreenLock.Application.Monitoring;

/// <summary>
/// Point-in-time snapshot of file locks and open process handles for a session.
/// </summary>
public sealed record FileUseSnapshot(
    Guid SessionId,
    bool IsInUse,
    IReadOnlyList<ProcessLockInfo> ActiveLocks);
