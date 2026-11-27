using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Storage.Manifest;

namespace GreenLock.Storage.History;

/// <summary>
/// Service interface for managing encrypted folder version history and rollback per APIIS Section 14 and DBSS Chapter 11.
/// </summary>
public interface IVersionHistoryService
{
    Task<VersionHistorySettings> GetSettingsAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateSettingsAsync(VersionHistorySettings settings, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EncryptedGenerationInfo>> ListAsync(
        string protectedFolderPath,
        PasswordSecret password,
        CancellationToken cancellationToken = default);

    Task<OperationResult> RestoreAsync(
        string protectedFolderPath,
        Guid generationId,
        PasswordSecret password,
        CancellationToken cancellationToken = default);

    Task ArchiveCurrentManifestAsync(
        string protectedFolderPath,
        ManifestModel currentManifest,
        CancellationToken cancellationToken = default);

    Task PruneHistoryAsync(
        string protectedFolderPath,
        ManifestModel currentManifest,
        PasswordSecret password,
        VersionHistorySettings? settings = null,
        CancellationToken cancellationToken = default);
}
