using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage.History;
using GreenLock.Storage.Manifest;

namespace GreenLock.Storage;

/// <summary>
/// Core engine for encrypting and decrypting full directory trees into Green Lock protected repositories.
/// Enforces transactional safety, path traversal prevention, and filename privacy per DBSS and EMS specifications.
/// </summary>
public sealed class ProtectedFolderEngine
{
    private readonly ManifestCryptoService _manifestCrypto;
    private readonly GlkFileWriter _fileWriter;
    private readonly GlkFileReader _fileReader;
    private readonly IVersionHistoryService _historyManager;

    public IVersionHistoryService HistoryManager => _historyManager;

    public ProtectedFolderEngine(
        ManifestCryptoService? manifestCrypto = null,
        GlkFileWriter? fileWriter = null,
        GlkFileReader? fileReader = null,
        IVersionHistoryService? historyManager = null)
    {
        _manifestCrypto = manifestCrypto ?? new ManifestCryptoService();
        _fileWriter = fileWriter ?? new GlkFileWriter();
        _fileReader = fileReader ?? new GlkFileReader();
        _historyManager = historyManager ?? new EncryptedVersionHistoryManager(_manifestCrypto);
    }

    /// <summary>
    /// Encrypts an entire directory tree into a secure protected folder repository.
    /// </summary>
    public async Task EncryptFolderAsync(
        string sourceFolderPath,
        string destinationProtectedFolderPath,
        PasswordSecret password,
        FilenamePrivacyMode privacyMode = FilenamePrivacyMode.Standard,
        IProgress<FolderProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFolderPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationProtectedFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        var sourceDir = new DirectoryInfo(sourceFolderPath);
        if (!sourceDir.Exists)
        {
            throw new DirectoryNotFoundException($"Source directory does not exist: '{sourceFolderPath}'.");
        }

        var fullSourcePath = Path.GetFullPath(sourceFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullDestPath = Path.GetFullPath(destinationProtectedFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string sourceWithSlash = fullSourcePath + Path.DirectorySeparatorChar;
        string destWithSlash = fullDestPath + Path.DirectorySeparatorChar;

        if (destWithSlash.StartsWith(sourceWithSlash, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(sourceWithSlash, destWithSlash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Destination directory cannot be located inside the source directory.");
        }

        Directory.CreateDirectory(destinationProtectedFolderPath);

        // Scan source directory tree
        var (entries, totalBytes) = ScanDirectoryTree(sourceDir);

        int totalItems = entries.Count;
        int itemsCompleted = 0;
        long bytesProcessed = 0;

        await using var tx = TransactionCoordinator.Begin(destinationProtectedFolderPath);

        // Encrypt file objects into staging
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!entry.IsDirectory)
            {
                if (!entry.ObjectId.HasValue)
                {
                    throw new InvalidOperationException($"File entry '{entry.RelativePath}' missing ObjectId.");
                }

                string sourceFilePath = Path.Combine(fullSourcePath, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                string stagedObjectPath = Path.Combine(tx.StagingObjectsDirectory, $"{entry.ObjectId.Value:N}.glk");

                long currentFileBase = bytesProcessed;
                var byteProgress = progress != null ? new Progress<long>(chunkBytes =>
                {
                    progress.Report(new FolderProgressInfo(entry.RelativePath, itemsCompleted, totalItems, currentFileBase + chunkBytes, totalBytes));
                }) : null;

                await using (var sourceStream = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
                await using (var destStream = new FileStream(stagedObjectPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                {
                    await _fileWriter.WriteAsync(sourceStream, destStream, password, progress: byteProgress, cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                bytesProcessed += entry.PlaintextSize;
            }

            itemsCompleted++;
            progress?.Report(new FolderProgressInfo(entry.RelativePath, itemsCompleted, totalItems, bytesProcessed, totalBytes));
        }

        // Check for existing manifest to preserve FolderId and increment GenerationNumber
        string existingManifestPath = Path.Combine(fullDestPath, "manifest.glkm");
        Guid folderId = Guid.NewGuid();
        ulong generationNumber = 1;
        ManifestModel? existingModel = null;

        if (File.Exists(existingManifestPath))
        {
            try
            {
                await using var existingStream = File.OpenRead(existingManifestPath);
                existingModel = await _manifestCrypto.ReadManifestAsync(existingStream, password, cancellationToken).ConfigureAwait(false);
                folderId = existingModel.FolderId;
                generationNumber = existingModel.GenerationNumber + 1;
            }
            catch
            {
                // If existing manifest cannot be authenticated or is corrupt, fall back to fresh generation
            }
        }

        var generationId = Guid.NewGuid();
        var manifestModel = new ManifestModel(
            folderId,
            generationId,
            generationNumber,
            privacyMode,
            entries,
            DateTimeOffset.UtcNow);

        await using (var manifestStream = new FileStream(tx.StagingManifestPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
        {
            await _manifestCrypto.WriteManifestAsync(manifestStream, manifestModel, password, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        // Archive previous manifest to history before committing new one
        if (existingModel != null)
        {
            await _historyManager.ArchiveCurrentManifestAsync(fullDestPath, existingModel, cancellationToken).ConfigureAwait(false);
        }

        // Commit transaction atomically
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        // Prune older historical generations per retention settings
        await _historyManager.PruneHistoryAsync(fullDestPath, manifestModel, password, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Decrypts a protected folder repository back into a plaintext directory tree.
    /// </summary>
    public async Task DecryptFolderAsync(
        string protectedFolderPath,
        string destinationPlaintextFolderPath,
        PasswordSecret password,
        IProgress<FolderProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPlaintextFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        if (!Directory.Exists(protectedFolderPath))
        {
            throw new DirectoryNotFoundException($"Protected folder does not exist: '{protectedFolderPath}'.");
        }

        string manifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
        if (!File.Exists(manifestPath))
        {
            throw new FileNotFoundException($"Protected folder manifest not found: '{manifestPath}'.", manifestPath);
        }

        string objectsDir = Path.Combine(protectedFolderPath, "objects");
        if (!Directory.Exists(objectsDir))
        {
            throw new DirectoryNotFoundException($"Protected folder objects directory not found: '{objectsDir}'.");
        }

        // Read and authenticate manifest
        ManifestModel manifest;
        await using (var manifestStream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
        {
            manifest = await _manifestCrypto.ReadManifestAsync(manifestStream, password, cancellationToken).ConfigureAwait(false);
        }

        // Validate all paths against directory traversal
        foreach (var entry in manifest.Entries)
        {
            PathSafety.NormalizeAndValidateRelativePath(entry.RelativePath);
        }

        Directory.CreateDirectory(destinationPlaintextFolderPath);
        string fullDestRoot = Path.GetFullPath(destinationPlaintextFolderPath);

        // Pre-create all directory structures first
        var directoryEntries = manifest.Entries
            .Where(e => e.IsDirectory)
            .OrderBy(e => e.RelativePath.Count(c => c == '/'))
            .ToList();

        foreach (var dirEntry in directoryEntries)
        {
            string targetDirPath = PathSafety.ResolveSafeDestinationPath(fullDestRoot, dirEntry.RelativePath);
            Directory.CreateDirectory(targetDirPath);
        }

        // Decrypt all files
        var fileEntries = manifest.Entries.Where(e => !e.IsDirectory).ToList();
        int totalItems = fileEntries.Count;
        int itemsCompleted = 0;
        long totalBytes = fileEntries.Sum(e => e.PlaintextSize);
        long bytesProcessed = 0;

        foreach (var fileEntry in fileEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!fileEntry.ObjectId.HasValue)
            {
                throw new InvalidDataException($"Corrupted manifest: file entry '{fileEntry.RelativePath}' has no ObjectId.");
            }

            string encObjectFile = Path.Combine(objectsDir, $"{fileEntry.ObjectId.Value:N}.glk");
            if (!File.Exists(encObjectFile))
            {
                throw new FileNotFoundException($"Encrypted object not found for '{fileEntry.RelativePath}': '{encObjectFile}'.", encObjectFile);
            }

            string targetFilePath = PathSafety.ResolveSafeDestinationPath(fullDestRoot, fileEntry.RelativePath);
            string? parentDir = Path.GetDirectoryName(targetFilePath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            // Stream decryption
            long currentFileBase = bytesProcessed;
            var byteProgress = progress != null ? new Progress<long>(chunkBytes =>
            {
                progress.Report(new FolderProgressInfo(fileEntry.RelativePath, itemsCompleted, totalItems, currentFileBase + chunkBytes, totalBytes));
            }) : null;

            await using (var encStream = new FileStream(encObjectFile, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
            await using (var plainStream = new FileStream(targetFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                await _fileReader.ReadAndDecryptAsync(encStream, plainStream, password, progress: byteProgress, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            // Restore timestamps
            try
            {
                File.SetLastWriteTimeUtc(targetFilePath, fileEntry.ModifiedUtc.UtcDateTime);
            }
            catch (IOException)
            {
                // Best effort timestamp restoration
            }

            itemsCompleted++;
            bytesProcessed += fileEntry.PlaintextSize;
            progress?.Report(new FolderProgressInfo(fileEntry.RelativePath, itemsCompleted, totalItems, bytesProcessed, totalBytes));
        }
    }

    private static (List<ManifestEntry> Entries, long TotalBytes) ScanDirectoryTree(DirectoryInfo sourceRoot)
    {
        var entries = new List<ManifestEntry>();
        long totalBytes = 0;

        var dirIdMap = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        dirIdMap[string.Empty] = Guid.Empty; // Root

        // Traverse directories breadth-first
        var dirQueue = new Queue<DirectoryInfo>();
        dirQueue.Enqueue(sourceRoot);

        while (dirQueue.Count > 0)
        {
            var currentDir = dirQueue.Dequeue();

            // Directory entry (unless it's the root itself)
            if (!string.Equals(currentDir.FullName, sourceRoot.FullName, StringComparison.OrdinalIgnoreCase))
            {
                string relDirPath = Path.GetRelativePath(sourceRoot.FullName, currentDir.FullName);
                string normalizedRelDir = PathSafety.NormalizeAndValidateRelativePath(relDirPath);

                Guid currentDirId = Guid.NewGuid();
                dirIdMap[normalizedRelDir] = currentDirId;

                string? parentRel = Path.GetDirectoryName(normalizedRelDir)?.Replace(Path.DirectorySeparatorChar, '/');
                Guid parentDirId = (string.IsNullOrEmpty(parentRel) || !dirIdMap.TryGetValue(parentRel, out var pId))
                    ? Guid.Empty
                    : pId;

                entries.Add(new ManifestEntry(
                    currentDirId,
                    parentDirId,
                    isDirectory: true,
                    normalizedRelDir,
                    objectId: null,
                    plaintextSize: 0,
                    new DateTimeOffset(currentDir.LastWriteTimeUtc, TimeSpan.Zero)));
            }

            // Enqueue subdirectories
            foreach (var subDir in currentDir.GetDirectories())
            {
                dirQueue.Enqueue(subDir);
            }

            // Add files
            foreach (var file in currentDir.GetFiles())
            {
                string relFilePath = Path.GetRelativePath(sourceRoot.FullName, file.FullName);
                string normalizedRelFile = PathSafety.NormalizeAndValidateRelativePath(relFilePath);

                Guid fileId = Guid.NewGuid();
                Guid objectId = Guid.NewGuid();

                string? parentRel = Path.GetDirectoryName(normalizedRelFile)?.Replace(Path.DirectorySeparatorChar, '/');
                Guid parentDirId = (string.IsNullOrEmpty(parentRel) || !dirIdMap.TryGetValue(parentRel, out var pId))
                    ? Guid.Empty
                    : pId;

                long fileSize = file.Length;
                totalBytes += fileSize;

                entries.Add(new ManifestEntry(
                    fileId,
                    parentDirId,
                    isDirectory: false,
                    normalizedRelFile,
                    objectId,
                    fileSize,
                    new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)));
            }
        }

        return (entries, totalBytes);
    }
}
