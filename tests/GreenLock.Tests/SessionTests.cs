using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Application.Monitoring;
using GreenLock.Application.Sessions;
using GreenLock.Core;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Storage;
using GreenLock.Storage.Manifest;
using Xunit;

namespace GreenLock.Tests;

public sealed class SessionTests
{
    [Fact]
    public async Task FileUseMonitor_DetectsOpenExclusiveFileLock()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), "gl_lock_test_" + Guid.NewGuid().ToString("N") + ".tmp");
        await File.WriteAllTextAsync(tempFile, "Testing file handle lock detection", Encoding.UTF8);

        var monitor = new WindowsRestartManagerFileUseMonitor();

        try
        {
            // 1. When file is unlocked
            var unlockedSnapshot = await monitor.GetUseSnapshotAsync(Guid.NewGuid(), Path.GetDirectoryName(tempFile)!);
            // File should not be locked
            var unlockedList = await monitor.CheckFileLocksAsync([tempFile]);
            Assert.Empty(unlockedList);

            // 2. Lock file exclusively with FileShare.None (simulating application hold)
            using (var lockStream = new FileStream(tempFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var lockedList = await monitor.CheckFileLocksAsync([tempFile]);
                Assert.NotEmpty(lockedList);
                Assert.Equal(tempFile, lockedList[0].FilePath);
            }

            // 3. Once stream is closed, lock is released
            var releasedList = await monitor.CheckFileLocksAsync([tempFile]);
            Assert.Empty(releasedList);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void ChangeTracker_Detects_AdditionsModificationsAndDeletions()
    {
        string tempWorkDir = Path.Combine(Path.GetTempPath(), "gl_change_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempWorkDir);

        try
        {
            string file1Path = Path.Combine(tempWorkDir, "file1.txt");
            string file2Path = Path.Combine(tempWorkDir, "file2.txt");

            File.WriteAllText(file1Path, "Original content 1");
            File.WriteAllText(file2Path, "Original content 2");

            var file1Info = new FileInfo(file1Path);
            var file2Info = new FileInfo(file2Path);

            var baselineEntries = new[]
            {
                new ManifestEntry(Guid.NewGuid(), Guid.Empty, false, "file1.txt", Guid.NewGuid(), file1Info.Length, file1Info.LastWriteTimeUtc),
                new ManifestEntry(Guid.NewGuid(), Guid.Empty, false, "file2.txt", Guid.NewGuid(), file2Info.Length, file2Info.LastWriteTimeUtc)
            };

            var baselineManifest = new ManifestModel(Guid.NewGuid(), Guid.NewGuid(), 1, FilenamePrivacyMode.Standard, baselineEntries);
            var tracker = new SessionChangeTracker();

            // 1. Initial state: no changes
            var initialChanges = tracker.DetectChanges(tempWorkDir, baselineManifest);
            Assert.False(initialChanges.HasChanges);
            Assert.Empty(initialChanges.AddedFiles);
            Assert.Empty(initialChanges.ModifiedFiles);
            Assert.Empty(initialChanges.DeletedFiles);

            // 2. Modify file1, delete file2, add file3
            File.AppendAllText(file1Path, " - MODIFIED!");
            File.Delete(file2Path);
            File.WriteAllText(Path.Combine(tempWorkDir, "new_file.txt"), "Brand new content");

            var delta = tracker.DetectChanges(tempWorkDir, baselineManifest);
            Assert.True(delta.HasChanges);
            Assert.Contains("file1.txt", delta.ModifiedFiles);
            Assert.Contains("file2.txt", delta.DeletedFiles);
            Assert.Contains("new_file.txt", delta.AddedFiles);
        }
        finally
        {
            if (Directory.Exists(tempWorkDir))
            {
                Directory.Delete(tempWorkDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ProtectedSessionManager_FullLifecycle_SaveAndEncrypt()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_session_test_save_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");
        string customWorkDir = Path.Combine(testRoot, "workspace");

        try
        {
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "notes.txt"), "Original secure notes", Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("SessionSecretKey!2026");

            // 1. Prepare protected folder
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            // 2. Open session
            using var sessionManager = new ProtectedSessionManager();
            var options = new SessionOptions(CustomWorkingDirectory: customWorkDir);
            var openResult = await sessionManager.OpenAsync(protectedDir, password, options);

            Assert.True(openResult.Succeeded);
            Assert.NotNull(openResult.SessionId);
            Assert.Equal(SessionState.Active, openResult.State);
            Assert.True(Directory.Exists(customWorkDir));

            string workingFile = Path.Combine(customWorkDir, "notes.txt");
            Assert.True(File.Exists(workingFile));
            Assert.Equal("Original secure notes", await File.ReadAllTextAsync(workingFile, Encoding.UTF8));

            // 3. User makes modifications in working directory
            await File.WriteAllTextAsync(workingFile, "Updated confidential notes in active session!", Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(customWorkDir, "added.txt"), "Newly added session document", Encoding.UTF8);

            // Verify status shows pending changes
            var status = await sessionManager.GetStatusAsync(openResult.SessionId.Value);
            Assert.True(status.HasPendingChanges);
            Assert.Equal(0, status.ActiveHandleCount);

            // 4. Request close with SaveAndEncrypt
            var closeResult = await sessionManager.RequestCloseAsync(openResult.SessionId.Value, SessionCloseMode.SaveAndEncrypt);
            Assert.True(closeResult.Succeeded);
            Assert.True(closeResult.ChangesCommitted);
            Assert.Equal(SessionState.Closed, closeResult.State);

            // Working directory must be cleaned up
            Assert.False(Directory.Exists(customWorkDir));

            // 5. Decrypt protected folder into verification directory and assert changes persisted
            string verifyDir = Path.Combine(testRoot, "verify");
            await engine.DecryptFolderAsync(protectedDir, verifyDir, password);

            Assert.True(File.Exists(Path.Combine(verifyDir, "notes.txt")));
            Assert.True(File.Exists(Path.Combine(verifyDir, "added.txt")));
            Assert.Equal("Updated confidential notes in active session!", await File.ReadAllTextAsync(Path.Combine(verifyDir, "notes.txt"), Encoding.UTF8));
            Assert.Equal("Newly added session document", await File.ReadAllTextAsync(Path.Combine(verifyDir, "added.txt"), Encoding.UTF8));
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
    public async Task ProtectedSessionManager_DiscardContract_RestoresExactCommittedBaseline()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_session_test_discard_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");
        string customWorkDir = Path.Combine(testRoot, "workspace");

        try
        {
            Directory.CreateDirectory(sourceDir);
            string originalContent = "Exact Committed Baseline Content";
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "baseline.txt"), originalContent, Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("DiscardSecretKey!99");

            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            using var sessionManager = new ProtectedSessionManager();
            var options = new SessionOptions(CustomWorkingDirectory: customWorkDir);
            var openResult = await sessionManager.OpenAsync(protectedDir, password, options);
            Assert.True(openResult.Succeeded);

            // Corrupt and modify working copy
            string workingFile = Path.Combine(customWorkDir, "baseline.txt");
            await File.WriteAllTextAsync(workingFile, "Tainted unwanted edits", Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(customWorkDir, "garbage.tmp"), "Garbage data", Encoding.UTF8);

            // Discard Changes
            var closeResult = await sessionManager.RequestCloseAsync(openResult.SessionId!.Value, SessionCloseMode.Discard);
            Assert.True(closeResult.Succeeded);
            Assert.False(closeResult.ChangesCommitted);
            Assert.Equal(SessionState.Closed, closeResult.State);

            // Working directory wiped
            Assert.False(Directory.Exists(customWorkDir));

            // Verify protected folder is 100% intact to original baseline
            string verifyDir = Path.Combine(testRoot, "verify");
            await engine.DecryptFolderAsync(protectedDir, verifyDir, password);

            Assert.True(File.Exists(Path.Combine(verifyDir, "baseline.txt")));
            Assert.False(File.Exists(Path.Combine(verifyDir, "garbage.tmp")));
            Assert.Equal(originalContent, await File.ReadAllTextAsync(Path.Combine(verifyDir, "baseline.txt"), Encoding.UTF8));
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
    public async Task ProtectedSessionManager_WaitingForHandles_PreventsCommitWhileFileIsLocked()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_session_test_handles_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");
        string customWorkDir = Path.Combine(testRoot, "workspace");

        try
        {
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "document.docx"), "Important Document", Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("HandleMonitorPass!1");

            await engine.EncryptFolderAsync(sourceDir, protectedDir, password);

            using var sessionManager = new ProtectedSessionManager();
            // Short handle wait timeout for fast test verification
            var options = new SessionOptions(CustomWorkingDirectory: customWorkDir, HandleWaitTimeout: TimeSpan.FromMilliseconds(500));
            var openResult = await sessionManager.OpenAsync(protectedDir, password, options);
            Assert.True(openResult.Succeeded);

            string lockedFile = Path.Combine(customWorkDir, "document.docx");

            // Open exclusive lock on working file (simulating Word holding file handle)
            using (var lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                // Attempt to close session
                var closeResult = await sessionManager.RequestCloseAsync(openResult.SessionId!.Value, SessionCloseMode.SaveAndEncrypt);

                // Must fail or enter WaitingForHandles state with FileBusy error
                Assert.False(closeResult.Succeeded);
                Assert.Equal(SessionState.WaitingForHandles, closeResult.State);
                Assert.NotNull(closeResult.Error);
                Assert.Equal(OperationErrorCode.FileBusy, closeResult.Error.Code);
                Assert.True(closeResult.Error.IsRetryable);

                // File on disk must NOT be deleted while locked
                Assert.True(File.Exists(lockedFile));
            }

            // After releasing lock, closing session succeeds
            var retryClose = await sessionManager.RequestCloseAsync(openResult.SessionId!.Value, SessionCloseMode.SaveAndEncrypt);
            Assert.True(retryClose.Succeeded);
            Assert.Equal(SessionState.Closed, retryClose.State);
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
