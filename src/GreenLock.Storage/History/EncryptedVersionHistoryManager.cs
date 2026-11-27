using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Storage.Manifest;

namespace GreenLock.Storage.History;

/// <summary>
/// Manages encrypted historical folder generations, rolling retention, and rollback per DBSS Chapter 11 and APIIS Section 14.
/// All retained manifests and file objects remain encrypted under AES-256-GCM.
/// </summary>
public sealed class EncryptedVersionHistoryManager : IVersionHistoryService
{
    private readonly ManifestCryptoService _manifestCrypto;
    private VersionHistorySettings _settings = VersionHistorySettings.Default;

    public EncryptedVersionHistoryManager(ManifestCryptoService? manifestCrypto = null)
    {
        _manifestCrypto = manifestCrypto ?? new ManifestCryptoService();
    }

    public Task<VersionHistorySettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_settings);
    }

    public Task<OperationResult> UpdateSettingsAsync(VersionHistorySettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.PreviousVersionsToRetain < 0)
        {
            return Task.FromResult(OperationResult.Failure(
                OperationErrorCode.InvalidRequest, "Retained version count must be greater than or equal to 0."));
        }

        _settings = settings;
        return Task.FromResult(OperationResult.Success());
    }

    public async Task ArchiveCurrentManifestAsync(
        string protectedFolderPath,
        ManifestModel currentManifest,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentNullException.ThrowIfNull(currentManifest);

        string currentManifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
        if (!File.Exists(currentManifestPath))
        {
            return;
        }

        string historyDir = Path.Combine(protectedFolderPath, "history");
        Directory.CreateDirectory(historyDir);

        string archivePath = Path.Combine(historyDir, $"manifest_{currentManifest.GenerationId:N}.glkm");
        File.Copy(currentManifestPath, archivePath, overwrite: true);
        await Task.CompletedTask;
    }

    public async Task PruneHistoryAsync(
        string protectedFolderPath,
        ManifestModel currentManifest,
        PasswordSecret password,
        VersionHistorySettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentNullException.ThrowIfNull(currentManifest);
        ArgumentNullException.ThrowIfNull(password);

        settings ??= _settings;
        string historyDir = Path.Combine(protectedFolderPath, "history");
        string objectsDir = Path.Combine(protectedFolderPath, "objects");

        if (!Directory.Exists(historyDir))
        {
            return;
        }

        var referencedObjectIds = new HashSet<Guid>();

        // Always retain objects referenced by current manifest
        foreach (var entry in currentManifest.Entries)
        {
            if (!entry.IsDirectory && entry.ObjectId.HasValue)
            {
                referencedObjectIds.Add(entry.ObjectId.Value);
            }
        }

        if (!settings.Enabled || settings.PreviousVersionsToRetain == 0)
        {
            // Prune all historical manifests
            string[] allManifests = Directory.GetFiles(historyDir, "manifest_*.glkm");
            foreach (var file in allManifests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Delete(file);
            }
        }
        else
        {
            // Inspect and sort historical manifests
            string[] manifestFiles = Directory.GetFiles(historyDir, "manifest_*.glkm");
            var historicalModels = new List<(string FilePath, ManifestModel Model)>();

            foreach (var file in manifestFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await using var stream = File.OpenRead(file);
                    var model = await _manifestCrypto.ReadManifestAsync(stream, password, cancellationToken).ConfigureAwait(false);
                    historicalModels.Add((file, model));
                }
                catch (CryptographicException)
                {
                    // Do NOT delete historical manifests when authentication fails (e.g. wrong password or different key).
                    // Deleting here would cause unrecoverable loss of valid history on credential mismatch.
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // If a file is completely empty (0 bytes) or corrupted header, safely remove only if 0 bytes
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Exists && info.Length == 0)
                        {
                            File.Delete(file);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors
                    }
                }
            }

            // Sort descending by GenerationNumber
            historicalModels.Sort((a, b) => b.Model.GenerationNumber.CompareTo(a.Model.GenerationNumber));

            var retained = historicalModels.Take(settings.PreviousVersionsToRetain).ToList();
            var discarded = historicalModels.Skip(settings.PreviousVersionsToRetain).ToList();

            // Delete manifests outside retention window
            foreach (var (filePath, _) in discarded)
            {
                File.Delete(filePath);
            }

            // Collect objects referenced by retained historical manifests
            foreach (var (_, model) in retained)
            {
                foreach (var entry in model.Entries)
                {
                    if (!entry.IsDirectory && entry.ObjectId.HasValue)
                    {
                        referencedObjectIds.Add(entry.ObjectId.Value);
                    }
                }
            }
        }

        // Safe object pruning: delete only objects not referenced by ANY active or retained manifest
        if (Directory.Exists(objectsDir))
        {
            string[] objectFiles = Directory.GetFiles(objectsDir, "*.glk");
            foreach (var objFile in objectFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string nameWithoutExt = Path.GetFileNameWithoutExtension(objFile);
                if (Guid.TryParseExact(nameWithoutExt, "N", out var objectId))
                {
                    if (!referencedObjectIds.Contains(objectId))
                    {
                        File.Delete(objFile);
                    }
                }
            }
        }
    }

    public async Task<IReadOnlyList<EncryptedGenerationInfo>> ListAsync(
        string protectedFolderPath,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        var list = new List<EncryptedGenerationInfo>();

        string activeManifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
        if (File.Exists(activeManifestPath))
        {
            await using var activeStream = File.OpenRead(activeManifestPath);
            var activeModel = await _manifestCrypto.ReadManifestAsync(activeStream, password, cancellationToken).ConfigureAwait(false);

            long totalBytes = activeModel.Entries.Where(e => !e.IsDirectory).Sum(e => e.PlaintextSize);
            list.Add(new EncryptedGenerationInfo(
                activeModel.GenerationId,
                activeModel.GenerationNumber,
                activeModel.CreatedUtc,
                activeModel.Entries.Count,
                totalBytes,
                IsCurrent: true));
        }

        string historyDir = Path.Combine(protectedFolderPath, "history");
        if (Directory.Exists(historyDir))
        {
            string[] manifestFiles = Directory.GetFiles(historyDir, "manifest_*.glkm");
            foreach (var file in manifestFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await using var stream = File.OpenRead(file);
                    var model = await _manifestCrypto.ReadManifestAsync(stream, password, cancellationToken).ConfigureAwait(false);

                    long totalBytes = model.Entries.Where(e => !e.IsDirectory).Sum(e => e.PlaintextSize);
                    list.Add(new EncryptedGenerationInfo(
                        model.GenerationId,
                        model.GenerationNumber,
                        model.CreatedUtc,
                        model.Entries.Count,
                        totalBytes,
                        IsCurrent: false));
                }
                catch
                {
                    // Skip unreadable history entries during listing
                }
            }
        }

        // Return sorted by GenerationNumber descending
        return list.OrderByDescending(g => g.GenerationNumber).ToList();
    }

    public async Task<OperationResult> RestoreAsync(
        string protectedFolderPath,
        Guid generationId,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        string activeManifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
        if (!File.Exists(activeManifestPath))
        {
            return OperationResult.Failure(OperationErrorCode.FormatInvalid, "Current manifest not found.");
        }

        ManifestModel currentModel;
        await using (var activeStream = File.OpenRead(activeManifestPath))
        {
            currentModel = await _manifestCrypto.ReadManifestAsync(activeStream, password, cancellationToken).ConfigureAwait(false);
        }

        if (currentModel.GenerationId == generationId)
        {
            // Target generation is already current
            return OperationResult.Success();
        }

        string historyDir = Path.Combine(protectedFolderPath, "history");
        string targetManifestPath = Path.Combine(historyDir, $"manifest_{generationId:N}.glkm");

        if (!File.Exists(targetManifestPath))
        {
            return OperationResult.Failure(
                OperationErrorCode.InvalidRequest, $"Historical generation '{generationId}' was not found in history.");
        }

        // Authenticate target historical manifest
        ManifestModel targetModel;
        await using (var targetStream = File.OpenRead(targetManifestPath))
        {
            targetModel = await _manifestCrypto.ReadManifestAsync(targetStream, password, cancellationToken).ConfigureAwait(false);
        }

        // Verify that all objects referenced by target generation exist
        string objectsDir = Path.Combine(protectedFolderPath, "objects");
        foreach (var entry in targetModel.Entries)
        {
            if (!entry.IsDirectory && entry.ObjectId.HasValue)
            {
                string objPath = Path.Combine(objectsDir, $"{entry.ObjectId.Value:N}.glk");
                if (!File.Exists(objPath))
                {
                    return OperationResult.Failure(
                        OperationErrorCode.RecoveryRequired,
                        $"Cannot restore generation {targetModel.GenerationNumber}: missing referenced object '{entry.RelativePath}' ({entry.ObjectId:N}.glk).");
                }
            }
        }

        // Archive current generation so rollback is non-destructive
        await ArchiveCurrentManifestAsync(protectedFolderPath, currentModel, cancellationToken).ConfigureAwait(false);

        // Atomically promote target historical manifest to active manifest.glkm
        string tempTarget = Path.Combine(protectedFolderPath, $"manifest_{Guid.NewGuid():N}.tmp");
        File.Copy(targetManifestPath, tempTarget, overwrite: true);
        File.Move(tempTarget, activeManifestPath, overwrite: true);

        return OperationResult.Success();
    }
}
