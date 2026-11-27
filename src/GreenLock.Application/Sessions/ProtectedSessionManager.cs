using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Application.Monitoring;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Storage;
using GreenLock.Storage.Manifest;

namespace GreenLock.Application.Sessions;

/// <summary>
/// Manages protected folder working sessions per APIIS Section 8.3 and DBSS Section 10.
/// Coordinates working directory isolation, handle monitoring, change detection, and atomic commit/discard.
/// </summary>
public sealed class ProtectedSessionManager : IProtectedSessionService, IDisposable
{
    private readonly ConcurrentDictionary<Guid, ActiveSessionContext> _activeSessions = new();
    private readonly ProtectedFolderEngine _folderEngine;
    private readonly ManifestCryptoService _manifestCrypto;
    private readonly IFileUseMonitor _fileUseMonitor;
    private readonly ISessionChangeTracker _changeTracker;
    private bool _disposed;

    public ProtectedSessionManager(
        ProtectedFolderEngine? folderEngine = null,
        ManifestCryptoService? manifestCrypto = null,
        IFileUseMonitor? fileUseMonitor = null,
        ISessionChangeTracker? changeTracker = null)
    {
        _folderEngine = folderEngine ?? new ProtectedFolderEngine();
        _manifestCrypto = manifestCrypto ?? new ManifestCryptoService();
        _fileUseMonitor = fileUseMonitor ?? new WindowsRestartManagerFileUseMonitor();
        _changeTracker = changeTracker ?? new SessionChangeTracker();
    }

    public async Task<SessionOpenResult> OpenAsync(
        string protectedFolderPath,
        PasswordSecret password,
        SessionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        options ??= new SessionOptions();

        if (!Directory.Exists(protectedFolderPath))
        {
            return SessionOpenResult.Failure(
                OperationError.Create(OperationErrorCode.PathRejected, $"Protected folder not found: '{protectedFolderPath}'."));
        }

        string manifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
        if (!File.Exists(manifestPath))
        {
            return SessionOpenResult.Failure(
                OperationError.Create(OperationErrorCode.FormatInvalid, $"Manifest not found in '{protectedFolderPath}'."));
        }

        // Authenticate manifest
        ManifestModel baselineManifest;
        try
        {
            await using var manifestStream = File.OpenRead(manifestPath);
            baselineManifest = await _manifestCrypto.ReadManifestAsync(manifestStream, password, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return SessionOpenResult.Failure(
                OperationError.Create(OperationErrorCode.AuthenticationFailed, $"Failed to authenticate protected folder: {ex.Message}"));
        }

        var sessionId = Guid.NewGuid();
        string workingDir = options.CustomWorkingDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreenLock", "Workspaces", sessionId.ToString("N"));

        try
        {
            if (Directory.Exists(workingDir))
            {
                Directory.Delete(workingDir, recursive: true);
            }
            Directory.CreateDirectory(workingDir);

            // Decrypt protected folder contents into the working directory
            await _folderEngine.DecryptFolderAsync(protectedFolderPath, workingDir, password, cancellationToken: cancellationToken).ConfigureAwait(false);

            // Clone password secret for session lifetime
            var sessionPassword = PasswordSecret.FromUtf8Bytes(password.AsSpan().ToArray(), takeOwnership: true);

            var context = new ActiveSessionContext(
                sessionId,
                Path.GetFullPath(protectedFolderPath),
                Path.GetFullPath(workingDir),
                sessionPassword,
                baselineManifest,
                options)
            {
                State = SessionState.Active
            };

            _activeSessions[sessionId] = context;
            return SessionOpenResult.Success(sessionId, workingDir);
        }
        catch (Exception ex)
        {
            TryCleanupDirectory(workingDir);
            return SessionOpenResult.Failure(
                OperationError.Create(OperationErrorCode.StorageFailure, $"Failed to prepare working directory: {ex.Message}"));
        }
    }

    public async Task<SessionCloseResult> RequestCloseAsync(
        Guid sessionId,
        SessionCloseMode mode = SessionCloseMode.SaveAndEncrypt,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_activeSessions.TryGetValue(sessionId, out var context))
        {
            return SessionCloseResult.Failure(SessionState.Failed,
                OperationError.Create(OperationErrorCode.InvalidRequest, $"Active session '{sessionId}' not found."));
        }

        // 1. Check for active application locks & handles
        var snapshot = await _fileUseMonitor.GetUseSnapshotAsync(sessionId, context.WorkingDirectory, cancellationToken).ConfigureAwait(false);

        if (snapshot.IsInUse)
        {
            // Attempt waiting if a timeout is configured
            TimeSpan timeout = context.Options.HandleWaitTimeout == default ? TimeSpan.FromSeconds(3) : context.Options.HandleWaitTimeout;
            DateTime deadline = DateTime.UtcNow + timeout;

            while (snapshot.IsInUse && DateTime.UtcNow < deadline)
            {
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
                snapshot = await _fileUseMonitor.GetUseSnapshotAsync(sessionId, context.WorkingDirectory, cancellationToken).ConfigureAwait(false);
            }

            if (snapshot.IsInUse)
            {
                context.State = SessionState.WaitingForHandles;
                string lockDetails = string.Join(", ", snapshot.ActiveLocks.Select(l => $"{l.ProcessName} (PID {l.ProcessId})"));
                return SessionCloseResult.Waiting(
                    OperationError.Create(
                        OperationErrorCode.FileBusy,
                        $"Files in session are locked by active applications: {lockDetails}. Close applications and retry.",
                        isRetryable: true));
            }
        }

        // 2. Execute Close disposition
        if (mode == SessionCloseMode.Discard)
        {
            // Discard contract (DBSS 10.4): leaves encrypted baseline intact, wipes working copy
            context.State = SessionState.Discarding;
            TryCleanupDirectory(context.WorkingDirectory);

            _activeSessions.TryRemove(sessionId, out _);
            context.Dispose();

            return SessionCloseResult.Closed(changesCommitted: false);
        }

        // Mode: SaveAndEncrypt
        context.State = SessionState.Committing;
        try
        {
            var changes = _changeTracker.DetectChanges(context.WorkingDirectory, context.BaselineManifest);
            bool committed = false;

            if (changes.HasChanges)
            {
                // Re-encrypt working directory into protected folder atomically with retry
                int attempts = 0;
                while (true)
                {
                    try
                    {
                        attempts++;
                        await _folderEngine.EncryptFolderAsync(
                            context.WorkingDirectory,
                            context.ProtectedFolderPath,
                            context.Password,
                            context.BaselineManifest.PrivacyMode,
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        break;
                    }
                    catch (IOException) when (attempts < 3)
                    {
                        await Task.Delay(500 * attempts, cancellationToken).ConfigureAwait(false);
                    }
                }

                committed = true;
            }

            // Cleanup working directory
            TryCleanupDirectory(context.WorkingDirectory);

            _activeSessions.TryRemove(sessionId, out _);
            context.Dispose();

            return SessionCloseResult.Closed(changesCommitted: committed);
        }
        catch (Exception ex)
        {
            context.State = SessionState.Failed;
            return SessionCloseResult.Failure(SessionState.Failed,
                OperationError.Create(OperationErrorCode.StorageFailure, $"Failed to commit session changes: {ex.Message}"));
        }
    }

    public async Task<SessionStatus> GetStatusAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_activeSessions.TryGetValue(sessionId, out var context))
        {
            return new SessionStatus(sessionId, SessionState.Closed, string.Empty, string.Empty, false, 0);
        }

        var snapshot = await _fileUseMonitor.GetUseSnapshotAsync(sessionId, context.WorkingDirectory, cancellationToken).ConfigureAwait(false);
        var changes = _changeTracker.DetectChanges(context.WorkingDirectory, context.BaselineManifest);

        return new SessionStatus(
            sessionId,
            context.State,
            context.WorkingDirectory,
            context.ProtectedFolderPath,
            changes.HasChanges,
            snapshot.ActiveLocks.Count);
    }

    private static void TryCleanupDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                SecureWipeService.WipeDirectory(path);
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            foreach (var kvp in _activeSessions)
            {
                kvp.Value.Dispose();
                TryCleanupDirectory(kvp.Value.WorkingDirectory);
            }
            _activeSessions.Clear();
        }
    }

    private sealed class ActiveSessionContext : IDisposable
    {
        public Guid SessionId { get; }
        public string ProtectedFolderPath { get; }
        public string WorkingDirectory { get; }
        public PasswordSecret Password { get; }
        public ManifestModel BaselineManifest { get; }
        public SessionOptions Options { get; }
        public SessionState State { get; set; }

        public ActiveSessionContext(
            Guid sessionId,
            string protectedFolderPath,
            string workingDirectory,
            PasswordSecret password,
            ManifestModel baselineManifest,
            SessionOptions options)
        {
            SessionId = sessionId;
            ProtectedFolderPath = protectedFolderPath;
            WorkingDirectory = workingDirectory;
            Password = password;
            BaselineManifest = baselineManifest;
            Options = options;
            State = SessionState.Opening;
        }

        public void Dispose()
        {
            Password.Dispose();
        }
    }
}
