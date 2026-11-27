using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Application.Sessions;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using Xunit;

namespace GreenLock.Tests;

public sealed class SingleFileSessionTests
{
    [Fact]
    public async Task SingleFileSession_FullLifecycle_OpensEditsAndAutoReEncrypts()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "glk_single_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            // 1. Create original plaintext file
            string plainFile = Path.Combine(tempDir, "notes.txt");
            string glkFile = Path.Combine(tempDir, "notes.txt.glk");
            await File.WriteAllTextAsync(plainFile, "Original Secret Content 123", Encoding.UTF8);

            using var password = PasswordSecret.FromChars("TestPass123!");
            var writer = new GlkFileWriter();
            var reader = new GlkFileReader();

            // Encrypt original file
            await using (var src = File.OpenRead(plainFile))
            await using (var dst = File.Create(glkFile))
            {
                await writer.WriteAsync(src, dst, password);
            }
            File.Delete(plainFile);

            // 2. Open session via SingleFileSessionManager
            using var sessionManager = new SingleFileSessionManager(reader, writer);
            using var session = await sessionManager.OpenAsync(glkFile, password);

            Assert.True(File.Exists(session.WorkingFilePath));
            string initialContent = await File.ReadAllTextAsync(session.WorkingFilePath, Encoding.UTF8);
            Assert.Equal("Original Secret Content 123", initialContent);

            // 3. User edits the file in their application
            await File.WriteAllTextAsync(session.WorkingFilePath, "Updated Content After Editing 456", Encoding.UTF8);
            Assert.True(sessionManager.HasBeenModified(session));

            // 4. Save and auto re-encrypt
            bool modified = await sessionManager.CommitAsync(session);
            Assert.True(modified);

            // Verify plaintext workspace was securely wiped
            Assert.False(File.Exists(session.WorkingFilePath));
            Assert.False(Directory.Exists(session.WorkspaceDirectory));

            // 5. Decrypt glk again to verify changes were committed bit-for-bit
            string restoredFile = Path.Combine(tempDir, "restored.txt");
            await using (var src = File.OpenRead(glkFile))
            await using (var dst = File.Create(restoredFile))
            {
                await reader.ReadAndDecryptAsync(src, dst, password);
            }

            string restoredContent = await File.ReadAllTextAsync(restoredFile, Encoding.UTF8);
            Assert.Equal("Updated Content After Editing 456", restoredContent);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }
}
