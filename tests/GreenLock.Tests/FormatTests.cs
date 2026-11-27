using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using Xunit;

namespace GreenLock.Tests;

public class FormatTests
{
    private static KdfParameters CreateFastTestKdfParams()
    {
        byte[] salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        // Calibrated test parameters (16 MiB, 1 iteration, 1 lane) for sub-second test execution
        return new KdfParameters(salt, memorySizeKiB: 16384, iterations: 1, degreeOfParallelism: 1);
    }

    [Fact]
    public void GlkHeader_SerializesAndDeserializes_Identically()
    {
        Guid fileId = Guid.NewGuid();
        Guid genId = Guid.NewGuid();
        byte[] noncePrefix = new byte[4] { 0xAA, 0xBB, 0xCC, 0xDD };
        uint chunkSize = 1048576;
        var kdfParams = CreateFastTestKdfParams();
        var keySlot = new WrappedKeySlot(new byte[12], new byte[32], new byte[16]);

        var original = new GlkHeader(fileId, genId, noncePrefix, chunkSize, kdfParams, keySlot);

        using var ms = new MemoryStream();
        original.WriteToStream(ms);
        Assert.Equal(GlkConstants.TotalHeaderLength, ms.Length);

        ms.Position = 0;
        var deserialized = GlkHeader.ReadFromStream(ms);

        Assert.Equal(original.FileId, deserialized.FileId);
        Assert.Equal(original.GenerationId, deserialized.GenerationId);
        Assert.True(original.NoncePrefix.AsSpan().SequenceEqual(deserialized.NoncePrefix));
        Assert.Equal(original.ChunkSize, deserialized.ChunkSize);
        Assert.Equal(original.KdfParams.MemorySizeKiB, deserialized.KdfParams.MemorySizeKiB);
        Assert.Equal(original.KdfParams.Iterations, deserialized.KdfParams.Iterations);
        Assert.True(original.KeySlot.EncryptedDek.AsSpan().SequenceEqual(deserialized.KeySlot.EncryptedDek));
    }

    [Fact]
    public async Task EncryptAndDecrypt_RoundTrip_EmptyFile()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("EmptyFileTestPassword!2026");
        var kdfParams = CreateFastTestKdfParams();

        using var source = new MemoryStream(Array.Empty<byte>());
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        // Encrypt
        await writer.WriteAsync(source, encrypted, password, kdfParams);
        Assert.True(encrypted.Length > GlkConstants.TotalHeaderLength); // Contains header + final record

        // Decrypt
        encrypted.Position = 0;
        await reader.ReadAndDecryptAsync(encrypted, decrypted, password);

        Assert.Equal(0, decrypted.Length);
    }

    [Fact]
    public async Task EncryptAndDecrypt_RoundTrip_SmallFile()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("SmallFileTestPassword!2026");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog. Green Lock authenticated encryption.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        // Encrypt
        await writer.WriteAsync(source, encrypted, password, kdfParams);

        // Decrypt
        encrypted.Position = 0;
        await reader.ReadAndDecryptAsync(encrypted, decrypted, password);

        Assert.Equal(plainBytes, decrypted.ToArray());
    }

    [Fact]
    public async Task EncryptAndDecrypt_RoundTrip_MultiChunkFile()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("MultiChunkPassword!2026");
        var kdfParams = CreateFastTestKdfParams();

        // Test with custom small 64 KiB chunks to verify multiple chunk sequencing
        uint customChunkSize = 65536; // 64 KiB
        byte[] plainBytes = new byte[customChunkSize * 2 + 1024]; // 2 full chunks + 1 partial chunk (132 KiB)
        RandomNumberGenerator.Fill(plainBytes);

        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        // Encrypt
        await writer.WriteAsync(source, encrypted, password, kdfParams, chunkSize: customChunkSize);

        // Decrypt
        encrypted.Position = 0;
        await reader.ReadAndDecryptAsync(encrypted, decrypted, password);

        Assert.Equal(plainBytes, decrypted.ToArray());
    }

    [Fact]
    public async Task Decrypt_RejectsWrongPassword()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var correctPassword = PasswordSecret.FromChars("CorrectSecretPassword#123");
        using var wrongPassword = PasswordSecret.FromChars("WrongSecretPassword#999");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("Classified engineering data.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        await writer.WriteAsync(source, encrypted, correctPassword, kdfParams);

        encrypted.Position = 0;
        await Assert.ThrowsAsync<CryptographicException>(async () =>
        {
            await reader.ReadAndDecryptAsync(encrypted, decrypted, wrongPassword);
        });

        // Fail-closed: destination stream must remain empty
        Assert.Equal(0, decrypted.Length);
    }

    [Fact]
    public async Task Decrypt_RejectsTamperedCiphertext()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("TamperTestPassword");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("Important contract terms and signatures.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        await writer.WriteAsync(source, encrypted, password, kdfParams);

        byte[] encryptedBytes = encrypted.ToArray();

        // Tamper a ciphertext byte in the first chunk
        // Header length is 188. Chunk header is 5 bytes (type + len). Ciphertext starts at 193.
        encryptedBytes[195] ^= 0xFF;

        using var tamperedStream = new MemoryStream(encryptedBytes);

        await Assert.ThrowsAsync<CryptographicException>(async () =>
        {
            await reader.ReadAndDecryptAsync(tamperedStream, decrypted, password);
        });

        // Fail-closed
        Assert.Equal(0, decrypted.Length);
    }

    [Fact]
    public async Task Decrypt_RejectsTruncatedFile()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("TruncationTestPassword");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("Mission critical payload that must not be truncated.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        await writer.WriteAsync(source, encrypted, password, kdfParams);

        byte[] encryptedBytes = encrypted.ToArray();

        // Chop off the last 43 bytes (final completion record: 3 bytes header + 24 bytes cipher + 16 bytes tag)
        byte[] truncatedBytes = encryptedBytes[..^43];

        using var truncatedStream = new MemoryStream(truncatedBytes);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await reader.ReadAndDecryptAsync(truncatedStream, decrypted, password);
        });
    }

    [Fact]
    public async Task Decrypt_RejectsTrailingBytesAfterFinalRecord()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("TrailingBytesPassword");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("Data before injection.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        await writer.WriteAsync(source, encrypted, password, kdfParams);

        byte[] encryptedBytes = encrypted.ToArray();

        // Append 10 illegal trailing bytes
        byte[] injectedBytes = new byte[encryptedBytes.Length + 10];
        Array.Copy(encryptedBytes, injectedBytes, encryptedBytes.Length);
        RandomNumberGenerator.Fill(injectedBytes.AsSpan(encryptedBytes.Length, 10));

        using var injectedStream = new MemoryStream(injectedBytes);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await reader.ReadAndDecryptAsync(injectedStream, decrypted, password);
        });
    }

    [Fact]
    public async Task Decrypt_RejectsCorruptedMagic()
    {
        var writer = new GlkFileWriter();
        var reader = new GlkFileReader();
        using var password = PasswordSecret.FromChars("MagicTestPassword");
        var kdfParams = CreateFastTestKdfParams();

        byte[] plainBytes = Encoding.UTF8.GetBytes("Checking magic bytes verification.");
        using var source = new MemoryStream(plainBytes);
        using var encrypted = new MemoryStream();
        using var decrypted = new MemoryStream();

        await writer.WriteAsync(source, encrypted, password, kdfParams);

        byte[] encryptedBytes = encrypted.ToArray();
        encryptedBytes[0] = (byte)'X'; // Corrupt first magic byte 'G' -> 'X'

        using var corruptStream = new MemoryStream(encryptedBytes);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await reader.ReadAndDecryptAsync(corruptStream, decrypted, password);
        });
    }
}
