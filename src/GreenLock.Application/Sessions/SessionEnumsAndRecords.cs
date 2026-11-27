using System;
using System.Collections.Generic;
using GreenLock.Core;
using GreenLock.Core.Results;

namespace GreenLock.Application.Sessions;

/// <summary>
/// Lifecycle state of a protected folder access session per APIIS Section 8.3.
/// </summary>
public enum SessionState
{
    Opening,
    Active,
    WaitingForHandles,
    AwaitingUserDecision,
    Committing,
    Discarding,
    Recovering,
    Closed,
    Failed
}

/// <summary>
/// Disposition when closing a protected folder session per DBSS Section 10.
/// </summary>
public enum SessionCloseMode
{
    SaveAndEncrypt,
    Discard
}

/// <summary>
/// Configuration options for opening a protected folder session.
/// </summary>
public sealed record SessionOptions(
    string? CustomWorkingDirectory = null,
    bool AutoCommitOnClose = true,
    TimeSpan HandleWaitTimeout = default);

/// <summary>
/// Real-time status of an active protected folder session.
/// </summary>
public sealed record SessionStatus(
    Guid SessionId,
    SessionState State,
    string WorkingDirectory,
    string ProtectedFolderPath,
    bool HasPendingChanges,
    int ActiveHandleCount);

/// <summary>
/// Result of opening a protected folder session.
/// </summary>
public sealed record SessionOpenResult(
    bool Succeeded,
    Guid? SessionId,
    SessionState State,
    string? WorkingDirectory,
    OperationError? Error)
{
    public static SessionOpenResult Success(Guid sessionId, string workingDir) =>
        new(true, sessionId, SessionState.Active, workingDir, null);

    public static SessionOpenResult Failure(OperationError error) =>
        new(false, null, SessionState.Failed, null, error);
}

/// <summary>
/// Result of closing a protected folder session.
/// </summary>
public sealed record SessionCloseResult(
    bool Succeeded,
    SessionState State,
    bool ChangesCommitted,
    OperationError? Error)
{
    public static SessionCloseResult Closed(bool changesCommitted) =>
        new(true, SessionState.Closed, changesCommitted, null);

    public static SessionCloseResult Waiting(OperationError error) =>
        new(false, SessionState.WaitingForHandles, false, error);

    public static SessionCloseResult Failure(SessionState state, OperationError error) =>
        new(false, state, false, error);
}

/// <summary>
/// Delta of file changes detected inside a session working directory compared to baseline.
/// </summary>
public sealed record SessionChanges(
    IReadOnlyList<string> AddedFiles,
    IReadOnlyList<string> ModifiedFiles,
    IReadOnlyList<string> DeletedFiles)
{
    public bool HasChanges => AddedFiles.Count > 0 || ModifiedFiles.Count > 0 || DeletedFiles.Count > 0;
}
