using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Core;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Storage;
using GreenLock.Storage.History;
using Xunit;

namespace GreenLock.Tests;

public sealed class HistoryTests
{
    [Fact]
    public async Task VersionHistorySettings_EnforcesDefaultsAndBounds()
    {
        var manager = new EncryptedVersionHistoryManager();
        var defaultSettings = await manager.GetSettingsAsync();

        Assert.True(defaultSettings.Enabled);
        Assert.Equal(1, defaultSettings.PreviousVersionsToRetain);

        // Update with valid retention count
        var updateResult = await manager.UpdateSettingsAsync(new VersionHistorySettings(Enabled: true, PreviousVersionsToRetain: 3));
        Assert.True(updateResult.Succeeded);

        var updated = await manager.GetSettingsAsync();
        Assert.Equal(3, updated.PreviousVersionsToRetain);

        // Reject negative retention count
        var negativeResult = await manager.UpdateSettingsAsync(new VersionHistorySettings(Enabled: true, PreviousVersionsToRetain: -1));
        Assert.False(negativeResult.Succeeded);
        Assert.Equal(OperationErrorCode.InvalidRequest, negativeResult.Error!.Code);
    }

    [Fact]
    public async Task EncryptedVersionHistory_RetainsPreviousGenerationsAndListsCorrectly()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_history_test_list_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");

        try
        {
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "data.txt"), "Generation 1 Content", Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("HistoryVaultPass!2026");

            // 1. Commit Generation 1
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            var list1 = await engine.HistoryManager.ListAsync(protectedDir, password);
            Assert.Single(list1);
            Assert.Equal((ulong)1, list1[0].GenerationNumber);
            Assert.True(list1[0].IsCurrent);

            // 2. Commit Generation 2 (modified file)
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "data.txt"), "Generation 2 Content", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // Verify history
            var list2 = await engine.HistoryManager.ListAsync(protectedDir, password);
            Assert.Equal(2, list2.Count);

            // Generation 2 is current
            Assert.Equal((ulong)2, list2[0].GenerationNumber);
            Assert.True(list2[0].IsCurrent);

            // Generation 1 is in history
            Assert.Equal((ulong)1, list2[1].GenerationNumber);
            Assert.False(list2[1].IsCurrent);

            // Verify file in history directory is encrypted
            string historyDir = Path.Combine(protectedDir, "history");
            Assert.True(Directory.Exists(historyDir));
            Assert.Single(Directory.GetFiles(historyDir, "manifest_*.glkm"));
        }
        finally
        {
            if (Directory.Exists(testRoot))
            {
                Directory.Delete(testRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task EncryptedVersionHistory_Pruning_EnforcesRetentionLimit()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_history_test_prune_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");

        try
        {
            Directory.CreateDirectory(sourceDir);
            var engine = new ProtectedFolderEngine();
            // Retain only 1 previous version
            await engine.HistoryManager.UpdateSettingsAsync(new VersionHistorySettings(Enabled: true, PreviousVersionsToRetain: 1));

            using var password = PasswordSecret.FromChars("PruningVaultKey!99");

            // Commit Gen 1
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "item.txt"), "Gen 1", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // Commit Gen 2
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "item.txt"), "Gen 2", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // Commit Gen 3
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "item.txt"), "Gen 3", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // Commit Gen 4
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "item.txt"), "Gen 4", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // List history: current (Gen 4) + 1 historical (Gen 3)
            var history = await engine.HistoryManager.ListAsync(protectedDir, password);
            Assert.Equal(2, history.Count);

            Assert.Equal((ulong)4, history[0].GenerationNumber);
            Assert.True(history[0].IsCurrent);

            Assert.Equal((ulong)3, history[1].GenerationNumber);
            Assert.False(history[1].IsCurrent);

            // In history directory, only 1 file should exist
            string historyDir = Path.Combine(protectedDir, "history");
            Assert.Single(Directory.GetFiles(historyDir, "manifest_*.glkm"));
        }
        finally
        {
            if (Directory.Exists(testRoot))
            {
                Directory.Delete(testRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task EncryptedVersionHistory_Restore_RollsBackToTargetGeneration()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_history_test_restore_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");
        string restoredDir = Path.Combine(testRoot, "restored");

        try
        {
            Directory.CreateDirectory(sourceDir);
            var engine = new ProtectedFolderEngine();
            // Retain 2 previous versions
            await engine.HistoryManager.UpdateSettingsAsync(new VersionHistorySettings(Enabled: true, PreviousVersionsToRetain: 2));

            using var password = PasswordSecret.FromChars("RollbackTestPass!123");

            // 1. Commit Gen 1
            string v1Content = "Historical Document V1 Content";
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "report.txt"), v1Content, Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            var gen1Info = (await engine.HistoryManager.ListAsync(protectedDir, password))[0];

            // 2. Commit Gen 2 (modified)
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "report.txt"), "Modified Document V2 Content", Encoding.UTF8);
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // 3. Rollback to Gen 1
            var restoreResult = await engine.HistoryManager.RestoreAsync(protectedDir, gen1Info.GenerationId, password);
            Assert.True(restoreResult.Succeeded);

            // 4. Decrypt folder and verify content matches V1 exactly
            await engine.DecryptFolderAsync(protectedDir, restoredDir, password);

            string restoredFile = Path.Combine(restoredDir, "report.txt");
            Assert.True(File.Exists(restoredFile));
            Assert.Equal(v1Content, await File.ReadAllTextAsync(restoredFile, Encoding.UTF8));
        }
        finally
        {
            if (Directory.Exists(testRoot))
            {
                Directory.Delete(testRoot, recursive: true);
            }
        }
    }
}
