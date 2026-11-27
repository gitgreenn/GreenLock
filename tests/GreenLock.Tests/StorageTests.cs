using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Core;
using GreenLock.Core.Secrets;
using GreenLock.Storage;
using GreenLock.Storage.Manifest;
using Xunit;

namespace GreenLock.Tests;

public sealed class StorageTests
{
    [Theory]
    [InlineData("valid/path/file.txt", "valid/path/file.txt")]
    [InlineData("valid\\path\\file.txt", "valid/path/file.txt")]
    [InlineData("simple.txt", "simple.txt")]
    [InlineData("deep/nested/sub/dir/item.dat", "deep/nested/sub/dir/item.dat")]
    public void PathSafety_AcceptsAndNormalizes_ValidPaths(string input, string expected)
    {
        string normalized = PathSafety.NormalizeAndValidateRelativePath(input);
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("sub/../../secret.txt")]
    [InlineData("sub/..")]
    [InlineData("..")]
    [InlineData("/root/file.txt")]
    [InlineData("\\root\\file.txt")]
    [InlineData("C:\\Windows\\System32\\cmd.exe")]
    [InlineData("D:file.txt")]
    [InlineData("invalid|char.txt")]
    [InlineData("invalid<char>.txt")]
    [InlineData("invalid*char.txt")]
    [InlineData("invalid?char.txt")]
    public void PathSafety_RejectsDirectoryTraversal_AndIllegalPaths(string maliciousPath)
    {
        Assert.Throws<InvalidDataException>(() => PathSafety.NormalizeAndValidateRelativePath(maliciousPath));
    }

    [Fact]
    public void PathSafety_ResolveSafeDestinationPath_PreventsEscape()
    {
        string tempBase = Path.Combine(Path.GetTempPath(), "gl_safety_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempBase);

        try
        {
            string safePath = PathSafety.ResolveSafeDestinationPath(tempBase, "nested/file.txt");
            Assert.StartsWith(tempBase, safePath, StringComparison.OrdinalIgnoreCase);

            // Attempting to resolve traversal directly must fail
            Assert.Throws<InvalidDataException>(() => PathSafety.NormalizeAndValidateRelativePath("../escaped.txt"));
        }
        finally
        {
            if (Directory.Exists(tempBase))
            {
                Directory.Delete(tempBase, recursive: true);
            }
        }
    }

    [Fact]
    public void ManifestSerializer_RoundTrip_PreservesAllFields()
    {
        var folderId = Guid.NewGuid();
        var genId = Guid.NewGuid();
        var dir1Id = Guid.NewGuid();
        var file1Id = Guid.NewGuid();
        var file2Id = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 24, 22, 0, 0, TimeSpan.Zero);

        var entries = new List<ManifestEntry>
        {
            new ManifestEntry(dir1Id, Guid.Empty, isDirectory: true, "documents", objectId: null, plaintextSize: 0, now),
            new ManifestEntry(file1Id, dir1Id, isDirectory: false, "documents/report.pdf", objectId: Guid.NewGuid(), plaintextSize: 1024, now),
            new ManifestEntry(file2Id, Guid.Empty, isDirectory: false, "notes.txt", objectId: Guid.NewGuid(), plaintextSize: 42, now)
        };

        var model = new ManifestModel(
            folderId,
            genId,
            generationNumber: 1,
            FilenamePrivacyMode.Privacy,
            entries,
            now);

        byte[] serialized = ManifestSerializer.Serialize(model);
        Assert.NotNull(serialized);
        Assert.True(serialized.Length > 0);

        ManifestModel deserialized = ManifestSerializer.Deserialize(serialized);

        Assert.Equal(model.FormatVersion, deserialized.FormatVersion);
        Assert.Equal(model.FolderId, deserialized.FolderId);
        Assert.Equal(model.GenerationId, deserialized.GenerationId);
        Assert.Equal(model.GenerationNumber, deserialized.GenerationNumber);
        Assert.Equal(model.PrivacyMode, deserialized.PrivacyMode);
        Assert.Equal(model.CreatedUtc.ToUnixTimeSeconds(), deserialized.CreatedUtc.ToUnixTimeSeconds());
        Assert.Equal(model.Entries.Count, deserialized.Entries.Count);

        var originalMap = new Dictionary<Guid, ManifestEntry>();
        foreach (var e in model.Entries)
        {
            originalMap[e.EntryId] = e;
        }

        foreach (var parsed in deserialized.Entries)
        {
            Assert.True(originalMap.TryGetValue(parsed.EntryId, out var original));
            Assert.NotNull(original);
            Assert.Equal(original.EntryId, parsed.EntryId);
            Assert.Equal(original.ParentEntryId, parsed.ParentEntryId);
            Assert.Equal(original.IsDirectory, parsed.IsDirectory);
            Assert.Equal(original.RelativePath, parsed.RelativePath);
            Assert.Equal(original.ObjectId, parsed.ObjectId);
            Assert.Equal(original.PlaintextSize, parsed.PlaintextSize);
            Assert.Equal(original.ModifiedUtc.ToUnixTimeSeconds(), parsed.ModifiedUtc.ToUnixTimeSeconds());
        }
    }

    [Fact]
    public async Task ManifestCryptoService_RoundTrip_EncryptsAndDecrypts()
    {
        var service = new ManifestCryptoService();
        using var password = PasswordSecret.FromChars("ManifestMasterPassword!2026");

        var folderId = Guid.NewGuid();
        var genId = Guid.NewGuid();
        var fileId = Guid.NewGuid();

        var entries = new List<ManifestEntry>
        {
            new ManifestEntry(fileId, Guid.Empty, isDirectory: false, "finance.xlsx", objectId: Guid.NewGuid(), plaintextSize: 5000, DateTimeOffset.UtcNow)
        };

        var model = new ManifestModel(
            folderId,
            genId,
            generationNumber: 1,
            FilenamePrivacyMode.Standard,
            entries);

        using var stream = new MemoryStream();
        await service.WriteManifestAsync(stream, model, password);

        stream.Position = 0;
        ManifestModel decrypted = await service.ReadManifestAsync(stream, password);

        Assert.Equal(model.FolderId, decrypted.FolderId);
        Assert.Equal(model.GenerationId, decrypted.GenerationId);
        Assert.Single(decrypted.Entries);
        Assert.Equal("finance.xlsx", decrypted.Entries[0].RelativePath);
    }

    [Fact]
    public async Task ManifestCryptoService_RejectsWrongPassword()
    {
        var service = new ManifestCryptoService();
        using var correctPassword = PasswordSecret.FromChars("CorrectPassword!1");
        using var wrongPassword = PasswordSecret.FromChars("WrongPassword!2");

        var entries = new List<ManifestEntry>
        {
            new ManifestEntry(Guid.NewGuid(), Guid.Empty, isDirectory: false, "test.txt", objectId: Guid.NewGuid(), plaintextSize: 10, DateTimeOffset.UtcNow)
        };

        var model = new ManifestModel(Guid.NewGuid(), Guid.NewGuid(), 1, FilenamePrivacyMode.Standard, entries);

        using var stream = new MemoryStream();
        await service.WriteManifestAsync(stream, model, correctPassword);

        stream.Position = 0;
        await Assert.ThrowsAsync<CryptographicException>(async () =>
        {
            await service.ReadManifestAsync(stream, wrongPassword);
        });
    }

    [Fact]
    public async Task ManifestCryptoService_RejectsTamperedCiphertext()
    {
        var service = new ManifestCryptoService();
        using var password = PasswordSecret.FromChars("SecurePassword!2026");

        var entries = new List<ManifestEntry>
        {
            new ManifestEntry(Guid.NewGuid(), Guid.Empty, isDirectory: false, "confidential.docx", objectId: Guid.NewGuid(), plaintextSize: 200, DateTimeOffset.UtcNow)
        };

        var model = new ManifestModel(Guid.NewGuid(), Guid.NewGuid(), 1, FilenamePrivacyMode.Standard, entries);

        using var stream = new MemoryStream();
        await service.WriteManifestAsync(stream, model, password);

        byte[] bytes = stream.ToArray();
        // Tamper with byte inside ciphertext
        bytes[ManifestCryptoService.HeaderFixedLength + 1] ^= 0xFF;

        using var tamperedStream = new MemoryStream(bytes);
        await Assert.ThrowsAsync<CryptographicException>(async () =>
        {
            await service.ReadManifestAsync(tamperedStream, password);
        });
    }

    [Fact]
    public async Task ProtectedFolderEngine_RoundTrip_StandardMode_PreservesHierarchyAndFiles()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_folder_test_std_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "protected");
        string restoredDir = Path.Combine(testRoot, "restored");

        try
        {
            // Set up test hierarchy
            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(Path.Combine(sourceDir, "docs"));
            Directory.CreateDirectory(Path.Combine(sourceDir, "docs", "empty_folder"));
            Directory.CreateDirectory(Path.Combine(sourceDir, "photos"));

            string file1Content = "Hello Green Lock Root File!";
            string file2Content = "Nested documents content inside docs/report.txt";
            string file3Content = new string('A', 50000); // 50 KB

            await File.WriteAllTextAsync(Path.Combine(sourceDir, "root.txt"), file1Content, Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "docs", "report.txt"), file2Content, Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "photos", "image.bin"), file3Content, Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("FolderMasterKey!2026");

            // 1. Encrypt Folder
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password, FilenamePrivacyMode.Standard);

            // Assert protected folder contents
            Assert.True(File.Exists(Path.Combine(protectedDir, "manifest.glkm")));
            string objectsDir = Path.Combine(protectedDir, "objects");
            Assert.True(Directory.Exists(objectsDir));
            Assert.Equal(3, Directory.GetFiles(objectsDir, "*.glk").Length);

            // 2. Decrypt Folder
            await engine.DecryptFolderAsync(protectedDir, restoredDir, password);

            // Assert reconstructed files
            Assert.True(File.Exists(Path.Combine(restoredDir, "root.txt")));
            Assert.True(File.Exists(Path.Combine(restoredDir, "docs", "report.txt")));
            Assert.True(File.Exists(Path.Combine(restoredDir, "photos", "image.bin")));
            Assert.True(Directory.Exists(Path.Combine(restoredDir, "docs", "empty_folder")));

            Assert.Equal(file1Content, await File.ReadAllTextAsync(Path.Combine(restoredDir, "root.txt"), Encoding.UTF8));
            Assert.Equal(file2Content, await File.ReadAllTextAsync(Path.Combine(restoredDir, "docs", "report.txt"), Encoding.UTF8));
            Assert.Equal(file3Content, await File.ReadAllTextAsync(Path.Combine(restoredDir, "photos", "image.bin"), Encoding.UTF8));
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
    public async Task ProtectedFolderEngine_RoundTrip_PrivacyMode_HidesFilenamesOnDisk()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_folder_test_priv_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "protected");
        string restoredDir = Path.Combine(testRoot, "restored");

        try
        {
            Directory.CreateDirectory(Path.Combine(sourceDir, "secret_financial_records"));
            string secretContent = "Top Secret Q4 Financial Data";
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "secret_financial_records", "payroll.csv"), secretContent, Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var password = PasswordSecret.FromChars("PrivacyVaultPass!99");

            // 1. Encrypt Folder in Privacy Mode
            await engine.EncryptFolderAsync(sourceDir, protectedDir, password, FilenamePrivacyMode.Privacy);

            // Inspect on-disk layout: verify NO plaintext names exist anywhere in filenames or folder names!
            string[] allEntries = Directory.GetFileSystemEntries(protectedDir, "*", SearchOption.AllDirectories);
            foreach (var entry in allEntries)
            {
                string name = Path.GetFileName(entry);
                Assert.DoesNotContain("secret_financial_records", name, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("payroll.csv", name, StringComparison.OrdinalIgnoreCase);
            }

            // 2. Decrypt Folder
            await engine.DecryptFolderAsync(protectedDir, restoredDir, password);

            // Assert restored
            string restoredFile = Path.Combine(restoredDir, "secret_financial_records", "payroll.csv");
            Assert.True(File.Exists(restoredFile));
            Assert.Equal(secretContent, await File.ReadAllTextAsync(restoredFile, Encoding.UTF8));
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
    public async Task ProtectedFolderEngine_Decrypt_RejectsWrongPassword()
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "gl_folder_test_wrongpass_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(testRoot, "source");
        string protectedDir = Path.Combine(testRoot, "protected");
        string restoredDir = Path.Combine(testRoot, "restored");

        try
        {
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "test.txt"), "Important Text", Encoding.UTF8);

            var engine = new ProtectedFolderEngine();
            using var correctPass = PasswordSecret.FromChars("PassCorrect123!");
            using var wrongPass = PasswordSecret.FromChars("PassWrong999!");

            await engine.EncryptFolderAsync(sourceDir, protectedDir, correctPass);

            await Assert.ThrowsAsync<CryptographicException>(async () =>
            {
                await engine.DecryptFolderAsync(protectedDir, restoredDir, wrongPass);
            });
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
