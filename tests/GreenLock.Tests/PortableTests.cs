using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Core;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.PortableDecryptor;
using GreenLock.Storage;
using Xunit;

namespace GreenLock.Tests;

public sealed class PortableTests
{
    [Fact]
    public async Task PortableDecryptor_DecryptFileAsync_DecryptsBitForBit()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_portable_test_file_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);

        string srcFile = Path.Combine(testRoot, "document.pdf");
        string encFile = Path.Combine(testRoot, "document.pdf.glk");
        string dstFile = Path.Combine(testRoot, "document.pdf.restored");

        try
        {
            string originalText = "Green Lock Standalone Portable Decryptor Test Payload: " + new string('Z', 80000);
            await File.WriteAllTextAsync(srcFile, originalText, Encoding.UTF8);

            using var password = PasswordSecret.FromChars("PortableMasterKey!2026");

            // 1. Encrypt with standard GlkFileWriter
            var writer = new GlkFileWriter();
            await using (var srcStream = File.OpenRead(srcFile))
            await using (var encStream = File.Create(encFile))
            {
                await writer.WriteAsync(srcStream, encStream, password);
            }

            // 2. Decrypt with PortableDecryptorService
            var decryptor = new PortableDecryptorService();
            var result = await decryptor.DecryptFileAsync(encFile, password, dstFile);

            Assert.True(result.Succeeded);
            Assert.True(File.Exists(dstFile));
            Assert.Equal(originalText, await File.ReadAllTextAsync(dstFile, Encoding.UTF8));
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
    public async Task PortableDecryptor_DecryptFileAsync_RejectsWrongPassword()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_portable_test_wrongpass_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);

        string srcFile = Path.Combine(testRoot, "secret.txt");
        string encFile = Path.Combine(testRoot, "secret.txt.glk");
        string dstFile = Path.Combine(testRoot, "secret.txt.out");

        try
        {
            await File.WriteAllTextAsync(srcFile, "Top Secret Data", Encoding.UTF8);

            using var correctPassword = PasswordSecret.FromChars("CorrectKey!1");
            using var wrongPassword = PasswordSecret.FromChars("WrongKey!2");

            var writer = new GlkFileWriter();
            await using (var srcStream = File.OpenRead(srcFile))
            await using (var encStream = File.Create(encFile))
            {
                await writer.WriteAsync(srcStream, encStream, correctPassword);
            }

            var decryptor = new PortableDecryptorService();
            var result = await decryptor.DecryptFileAsync(encFile, wrongPassword, dstFile);

            Assert.False(result.Succeeded);
            Assert.Equal(OperationErrorCode.AuthenticationFailed, result.Error!.Code);
            Assert.False(File.Exists(dstFile));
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
    public async Task PortableDecryptor_VerifyFileIntegrity_ValidatesWithoutWritingPlaintext()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_portable_test_verify_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);

        string srcFile = Path.Combine(testRoot, "integrity.dat");
        string encFile = Path.Combine(testRoot, "integrity.dat.glk");

        try
        {
            byte[] rawBytes = new byte[250000]; // ~250 KB
            new Random(42).NextBytes(rawBytes);
            await File.WriteAllBytesAsync(srcFile, rawBytes);

            using var password = PasswordSecret.FromChars("VerifySecretKey!88");

            var writer = new GlkFileWriter();
            await using (var srcStream = File.OpenRead(srcFile))
            await using (var encStream = File.Create(encFile))
            {
                await writer.WriteAsync(srcStream, encStream, password);
            }

            var decryptor = new PortableDecryptorService();

            // 1. Verify authentic file
            var verifyResult = await decryptor.VerifyFileIntegrityAsync(encFile, password);
            Assert.True(verifyResult.Succeeded);
            Assert.Equal(rawBytes.Length, verifyResult.PlaintextSize);

            // 2. Tamper byte inside encrypted file
            byte[] encBytes = await File.ReadAllBytesAsync(encFile);
            encBytes[encBytes.Length - 20] ^= 0xAA; // Tamper
            await File.WriteAllBytesAsync(encFile, encBytes);

            var tamperedResult = await decryptor.VerifyFileIntegrityAsync(encFile, password);
            Assert.False(tamperedResult.Succeeded);
            Assert.Equal(OperationErrorCode.AuthenticationFailed, tamperedResult.Error!.Code);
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
    public async Task PortableDecryptor_DecryptFolderAsync_ExtractsFullHierarchy()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_portable_test_folder_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "vault.glkfolder");
        string extractedDir = Path.Combine(testRoot, "extracted");

        try
        {
            Directory.CreateDirectory(Path.Combine(sourceDir, "sub"));
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "root.txt"), "Root File Content", Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "sub", "child.txt"), "Child File Content", Encoding.UTF8);

            using var password = PasswordSecret.FromChars("FolderPortablePass!42");

            var engine = new ProtectedFolderEngine();
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password, FilenamePrivacyMode.Privacy);

            var decryptor = new PortableDecryptorService();
            var result = await decryptor.DecryptFolderAsync(protectedDir, password, extractedDir);

            Assert.True(result.Succeeded);
            Assert.True(File.Exists(Path.Combine(extractedDir, "root.txt")));
            Assert.True(File.Exists(Path.Combine(extractedDir, "sub", "child.txt")));

            Assert.Equal("Root File Content", await File.ReadAllTextAsync(Path.Combine(extractedDir, "root.txt"), Encoding.UTF8));
            Assert.Equal("Child File Content", await File.ReadAllTextAsync(Path.Combine(extractedDir, "sub", "child.txt"), Encoding.UTF8));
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
