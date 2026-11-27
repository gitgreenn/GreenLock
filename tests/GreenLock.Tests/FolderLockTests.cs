using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Application.Shell;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using Xunit;

namespace GreenLock.Tests;

public sealed class FolderLockTests
{
    private static KdfParameters CreateFastKdf()
    {
        byte[] salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        return new KdfParameters(salt, memorySizeKiB: 16384, iterations: 1, degreeOfParallelism: 1);
    }

    [Fact]
    public async Task FolderLock_FullLifecycle_LocksUnlocksAndProtectsFiles()
    {
        string rootDir = Path.Combine(Path.GetTempPath(), "glk_folder_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(rootDir);

        try
        {
            // 1. Create a directory structure with files
            string subDir = Path.Combine(rootDir, "SubFolder");
            Directory.CreateDirectory(subDir);

            string file1 = Path.Combine(rootDir, "Document.txt");
            string file2 = Path.Combine(subDir, "Secret.data");

            await File.WriteAllTextAsync(file1, "Root document plaintext", Encoding.UTF8);
            await File.WriteAllTextAsync(file2, "Subfolder secret plaintext", Encoding.UTF8);

            using var correctPass = PasswordSecret.FromChars("FolderPass123!");
            using var wrongPass = PasswordSecret.FromChars("WrongPass999!");

            var folderService = new FolderLockService();

            // 2. Lock the folder (in-place, folder is NOT renamed)
            string lockedFolder = await folderService.LockFolderAsync(rootDir, correctPass, kdfParams: CreateFastKdf());

            Assert.Equal(rootDir, lockedFolder);
            Assert.True(Directory.Exists(rootDir));

            // Verify plaintexts are gone and .glk files exist in their places
            string glkFile1 = Path.Combine(lockedFolder, "Document.txt.glk");
            string glkFile2 = Path.Combine(lockedFolder, "SubFolder", "Secret.data.glk");
            Assert.True(File.Exists(glkFile1));
            Assert.True(File.Exists(glkFile2));
            Assert.False(File.Exists(Path.Combine(lockedFolder, "Document.txt")));
            Assert.False(File.Exists(Path.Combine(lockedFolder, "SubFolder", "Secret.data")));

            // Verify no .exe launcher is placed in the folder, and lock icon desktop.ini is applied
            Assert.False(File.Exists(Path.Combine(lockedFolder, FolderLockService.UnlockLauncherFileName)));
            string desktopIni = Path.Combine(lockedFolder, "desktop.ini");
            Assert.True(File.Exists(desktopIni));
            var iniAttrs = File.GetAttributes(desktopIni);
            Assert.True((iniAttrs & FileAttributes.Hidden) != 0);
            Assert.True((iniAttrs & FileAttributes.System) != 0);

            // 3. Unlock with WRONG password -> must throw
            await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
            {
                await folderService.DecryptAllFilesAsync(lockedFolder, wrongPass);
            });

            // 4. Decrypt with CORRECT password -> restores plaintext files completely and removes lock icon
            await folderService.DecryptAllFilesAsync(rootDir, correctPass);

            Assert.False(File.Exists(desktopIni));
            Assert.True(File.Exists(file1));
            Assert.True(File.Exists(file2));
            Assert.False(File.Exists(Path.Combine(rootDir, "Document.txt.glk")));
            Assert.False(File.Exists(Path.Combine(rootDir, "SubFolder", "Secret.data.glk")));

            string restored1 = await File.ReadAllTextAsync(file1, Encoding.UTF8);
            string restored2 = await File.ReadAllTextAsync(file2, Encoding.UTF8);
            Assert.Equal("Root document plaintext", restored1);
            Assert.Equal("Subfolder secret plaintext", restored2);
        }
        finally
        {
            try
            {
                if (Directory.Exists(rootDir)) Directory.Delete(rootDir, recursive: true);
                string lockedCheck = rootDir + FolderLockService.FolderLockExtension;
                if (Directory.Exists(lockedCheck)) Directory.Delete(lockedCheck, recursive: true);
            }
            catch { }
        }
    }
}
