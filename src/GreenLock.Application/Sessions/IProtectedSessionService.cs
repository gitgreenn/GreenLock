using System;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Secrets;

namespace GreenLock.Application.Sessions;

/// <summary>
/// Service interface for opening, managing, and closing protected-folder working sessions per APIIS Section 8.3.
/// </summary>
public interface IProtectedSessionService
{
    /// <summary>
    /// Authenticates and unlocks a protected folder, preparing an isolated plaintext working directory.
    /// </summary>
    Task<SessionOpenResult> OpenAsync(
        string protectedFolderPath,
        PasswordSecret password,
        SessionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely closes a working session, coordinating handle checks, change detection, and re-encryption or discard.
    /// </summary>
    Task<SessionCloseResult> RequestCloseAsync(
        Guid sessionId,
        SessionCloseMode mode = SessionCloseMode.SaveAndEncrypt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the real-time status, pending changes, and active locks of a session.
    /// </summary>
    Task<SessionStatus> GetStatusAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);
}
