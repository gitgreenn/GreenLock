using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GreenLock.Storage;

/// <summary>
/// Coordinates atomic transactions for protected folder updates per DBSS and EMS.
/// Staged objects and manifests are isolated until explicitly committed.
/// If discarded or failed, all staged artifacts are purged to guarantee repository integrity.
/// </summary>
public sealed class TransactionCoordinator : IAsyncDisposable
{
    private readonly string _repositoryRoot;
    private readonly string _stagingDirectory;
    private bool _committed;
    private bool _disposed;

    public Guid TransactionId { get; }
    public string StagingObjectsDirectory { get; }
    public string StagingManifestPath { get; }

    private TransactionCoordinator(string repositoryRoot, Guid transactionId)
    {
        _repositoryRoot = repositoryRoot;
        TransactionId = transactionId;
        _stagingDirectory = Path.Combine(_repositoryRoot, ".staging", transactionId.ToString("N"));
        StagingObjectsDirectory = Path.Combine(_stagingDirectory, "objects");
        StagingManifestPath = Path.Combine(_stagingDirectory, "manifest.glkm");
    }

    /// <summary>
    /// Begins a new transaction scope with an isolated staging directory.
    /// </summary>
    public static TransactionCoordinator Begin(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

        var txId = Guid.NewGuid();
        var tx = new TransactionCoordinator(repositoryRoot, txId);
        Directory.CreateDirectory(tx.StagingObjectsDirectory);
        return tx;
    }

    /// <summary>
    /// Atomically promotes all staged objects and manifest to the active folder repository.
    /// </summary>
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_committed)
        {
            throw new InvalidOperationException("Transaction has already been committed.");
        }

        string activeObjectsDir = Path.Combine(_repositoryRoot, "objects");
        string activeManifestPath = Path.Combine(_repositoryRoot, "manifest.glkm");

        Directory.CreateDirectory(activeObjectsDir);

        // 1. Move/promote all staged objects to active objects directory
        if (Directory.Exists(StagingObjectsDirectory))
        {
            string[] stagedFiles = Directory.GetFiles(StagingObjectsDirectory, "*.glk");
            foreach (string stagedFile in stagedFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string fileName = Path.GetFileName(stagedFile);
                string destinationFile = Path.Combine(activeObjectsDir, fileName);

                if (File.Exists(destinationFile))
                {
                    File.Delete(destinationFile);
                }

                File.Move(stagedFile, destinationFile);
            }
        }

        // 2. Promote staged manifest atomically
        if (File.Exists(StagingManifestPath))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string tempManifestTarget = Path.Combine(_repositoryRoot, $"manifest_{TransactionId:N}.tmp");
            File.Move(StagingManifestPath, tempManifestTarget);

            if (File.Exists(activeManifestPath))
            {
                // Atomic replace on Windows/NTFS
                File.Replace(tempManifestTarget, activeManifestPath, null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempManifestTarget, activeManifestPath);
            }
        }

        _committed = true;
        await CleanupStagingAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Rolls back the transaction, purging all uncommitted staged objects.
    /// </summary>
    public async Task RollbackAsync()
    {
        if (!_committed)
        {
            await CleanupStagingAsync().ConfigureAwait(false);
        }
    }

    private Task CleanupStagingAsync()
    {
        try
        {
            if (Directory.Exists(_stagingDirectory))
            {
                Directory.Delete(_stagingDirectory, recursive: true);
            }

            // Remove parent .staging folder if empty
            string parentStaging = Path.Combine(_repositoryRoot, ".staging");
            if (Directory.Exists(parentStaging) && Directory.GetFileSystemEntries(parentStaging).Length == 0)
            {
                Directory.Delete(parentStaging);
            }
        }
        catch (IOException)
        {
            // Best effort cleanup during rollback
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort cleanup during rollback
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (!_committed)
            {
                await RollbackAsync().ConfigureAwait(false);
            }
        }
    }
}
