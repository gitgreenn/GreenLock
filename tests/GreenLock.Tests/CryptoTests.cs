using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Crypto;
using Xunit;

namespace GreenLock.Tests;

public class CryptoTests
{
    [Fact]
    public void PasswordSecret_ProtectsMemory_AndZeroizesOnDisposal()
    {
        // Arrange
        string plainPassword = "SuperSecretMasterPassword!2026";
        var secret = PasswordSecret.FromChars(plainPassword);

        // Assert: ToString() suppresses password
        Assert.Equal("[PROTECTED SECRET]", secret.ToString());
        Assert.DoesNotContain(plainPassword, secret.ToString());

        // Assert: Span matches UTF-8 bytes
        byte[] expectedBytes = Encoding.UTF8.GetBytes(plainPassword);
        Assert.True(secret.AsSpan().SequenceEqual(expectedBytes));

        // Act: Dispose
        secret.Dispose();

        // Assert: Disposal prevents reuse
        Assert.True(secret.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => { _ = secret.AsMemory(); });
    }

    [Fact]
    public void KeySecrets_Generate256Bits_AndZeroizeOnDisposal()
    {
        // Arrange
        var dek = DataEncryptionKey.Generate();

        // Assert
        Assert.Equal(32, dek.Length);
        Assert.Equal("[DataEncryptionKey PROTECTED]", dek.ToString());

        // Act: Dispose
        dek.Dispose();

        // Assert
        Assert.True(dek.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => { _ = dek.Memory; });
    }

    [Fact]
    public void KdfParameters_EnforcesSecurityBounds()
    {
        byte[] validSalt = new byte[16];
        RandomNumberGenerator.Fill(validSalt);

        // Valid
        var valid = new KdfParameters(validSalt, 65536, 3, 4);
        Assert.Equal(65536, valid.MemorySizeKiB);

        // Reject bad salt length
        Assert.Throws<ArgumentException>(() => new KdfParameters(new byte[15]));

        // Reject excessive memory (DoS attack)
        Assert.Throws<ArgumentOutOfRangeException>(() => new KdfParameters(validSalt, memorySizeKiB: 1048576));

        // Reject insufficient memory
        Assert.Throws<ArgumentOutOfRangeException>(() => new KdfParameters(validSalt, memorySizeKiB: 1024));

        // Reject excessive iterations
        Assert.Throws<ArgumentOutOfRangeException>(() => new KdfParameters(validSalt, iterations: 100));
    }

    [Fact]
    public async Task Argon2id_DerivesConsistentKey_AndDivergesOnDifferentInputs()
    {
        var kdf = new Argon2idKeyDerivation();
        using var pass1 = PasswordSecret.FromChars("MySecurePassword#1");
        using var pass2 = PasswordSecret.FromChars("MySecurePassword#2");

        // Use calibrated fast test parameters (16 MiB, 1 iteration, 1 thread) for fast test execution
        byte[] salt1 = new byte[16] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
        byte[] salt2 = new byte[16] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 };

        var params1 = new KdfParameters(salt1, memorySizeKiB: 16384, iterations: 1, degreeOfParallelism: 1);
        var params2 = new KdfParameters(salt2, memorySizeKiB: 16384, iterations: 1, degreeOfParallelism: 1);

        // Act
        using var kek1 = await kdf.DeriveKeyAsync(pass1, params1);
        using var kek1Repeat = await kdf.DeriveKeyAsync(pass1, params1);
        using var kekDiffPass = await kdf.DeriveKeyAsync(pass2, params1);
        using var kekDiffSalt = await kdf.DeriveKeyAsync(pass1, params2);

        // Assert: Deterministic
        Assert.True(kek1.Span.SequenceEqual(kek1Repeat.Span));

        // Assert: Divergent on different password
        Assert.False(kek1.Span.SequenceEqual(kekDiffPass.Span));

        // Assert: Divergent on different salt
        Assert.False(kek1.Span.SequenceEqual(kekDiffSalt.Span));
    }

    [Fact]
    public void KeySlotService_WrapsAndUnwrapsDEK_AndRejectsTampering()
    {
        var keySlotService = new KeySlotService();
        using var kek = new KeyEncryptionKey(new byte[32] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32 });
        using var wrongKek = new KeyEncryptionKey(new byte[32] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 });
        using var dek = DataEncryptionKey.Generate();

        byte[] headerAssociatedData = Encoding.UTF8.GetBytes("GLK_HEADER_IMMUTABLE_v1");

        // Act: Wrap
        WrappedKeySlot slot = keySlotService.CreateSlot(kek, dek, headerAssociatedData);
        Assert.Equal(60, slot.ToByteArray().Length);

        // Act: Unwrap with correct KEK
        using var unwrappedDek = keySlotService.UnwrapSlot(kek, slot, headerAssociatedData);

        // Assert
        Assert.True(dek.Span.SequenceEqual(unwrappedDek.Span));

        // Assert: Wrong password (wrong KEK) must throw CryptographicException
        Assert.Throws<CryptographicException>(() => keySlotService.UnwrapSlot(wrongKek, slot, headerAssociatedData));

        // Assert: Tampered ciphertext must fail
        byte[] tamperedCiphertext = (byte[])slot.EncryptedDek.Clone();
        tamperedCiphertext[0] ^= 0xFF;
        var tamperedSlot = new WrappedKeySlot(slot.Nonce, tamperedCiphertext, slot.Tag);
        Assert.Throws<CryptographicException>(() => keySlotService.UnwrapSlot(kek, tamperedSlot, headerAssociatedData));

        // Assert: Tampered Associated Data must fail
        byte[] wrongAad = Encoding.UTF8.GetBytes("TAMPERED_HEADER");
        Assert.Throws<CryptographicException>(() => keySlotService.UnwrapSlot(kek, slot, wrongAad));
    }

    [Fact]
    public void AesGcmChunkCrypto_EncryptsAndDecrypts_AndRejectsTampering()
    {
        using var dek = DataEncryptionKey.Generate();
        byte[] noncePrefix = new byte[4] { 1, 2, 3, 4 };
        ulong chunkIndex = 0;
        Guid fileId = Guid.NewGuid();
        Guid generationId = Guid.NewGuid();
        uint chunkSize = 1048576;
        ushort majorVersion = 1;
        ushort minorVersion = 1;
        ushort suiteId = 1;

        byte[] plaintext = Encoding.UTF8.GetBytes("Hello Green Lock World! This is chunk 0 of our encrypted file format.");
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];
        byte[] decrypted = new byte[plaintext.Length];

        byte[] nonce = new byte[12];
        AesGcmChunkCrypto.ConstructNonce(noncePrefix, chunkIndex, nonce);

        byte[] aad = new byte[AesGcmChunkCrypto.ChunkAadLength];
        AesGcmChunkCrypto.ConstructChunkAad(majorVersion, minorVersion, suiteId, fileId, generationId, chunkSize, chunkIndex, (uint)plaintext.Length, aad);

        // Act: Encrypt
        AesGcmChunkCrypto.Encrypt(dek, nonce, plaintext, ciphertext, tag, aad);

        // Act: Decrypt
        AesGcmChunkCrypto.Decrypt(dek, nonce, ciphertext, tag, decrypted, aad);

        // Assert
        Assert.Equal(plaintext, decrypted);

        // Tamper ciphertext bit -> must fail
        ciphertext[0] ^= 0x01;
        Assert.Throws<CryptographicException>(() =>
            AesGcmChunkCrypto.Decrypt(dek, nonce, ciphertext, tag, decrypted, aad));
        ciphertext[0] ^= 0x01; // restore

        // Tamper tag bit -> must fail
        tag[0] ^= 0x01;
        Assert.Throws<CryptographicException>(() =>
            AesGcmChunkCrypto.Decrypt(dek, nonce, ciphertext, tag, decrypted, aad));
        tag[0] ^= 0x01; // restore

        // Tamper AAD (e.g. inject into wrong chunk index or wrong file) -> must fail
        byte[] tamperedAad = (byte[])aad.Clone();
        tamperedAad[18] ^= 0x01; // alter an AAD byte
        Assert.Throws<CryptographicException>(() =>
            AesGcmChunkCrypto.Decrypt(dek, nonce, ciphertext, tag, decrypted, tamperedAad));
    }

    [Fact]
    public void FinalizationService_ComputesAndVerifiesCompletionMac()
    {
        using var dek = DataEncryptionKey.Generate();
        byte[] noncePrefix = new byte[8] { 10, 20, 30, 40, 50, 60, 70, 80 };
        ushort version = 1;
        Guid objectId = Guid.NewGuid();
        ulong totalChunks = 5;
        long totalPlaintextLength = 5242880; // 5 MiB

        // Derive finalization key
        byte[] finalizationKey = FinalizationService.DeriveFinalizationKey(dek, noncePrefix);
        Assert.Equal(32, finalizationKey.Length);

        // Compute MAC
        byte[] mac = FinalizationService.ComputeCompletionMac(finalizationKey, version, objectId, totalChunks, totalPlaintextLength);
        Assert.Equal(32, mac.Length);

        // Verify valid
        bool isValid = FinalizationService.VerifyCompletionMac(finalizationKey, version, objectId, totalChunks, totalPlaintextLength, mac);
        Assert.True(isValid);

        // Verify tampering detection: total chunks altered (e.g. truncation attack)
        bool truncated = FinalizationService.VerifyCompletionMac(finalizationKey, version, objectId, totalChunks - 1, totalPlaintextLength, mac);
        Assert.False(truncated);

        // Verify tampering detection: length altered
        bool wrongLength = FinalizationService.VerifyCompletionMac(finalizationKey, version, objectId, totalChunks, totalPlaintextLength - 100, mac);
        Assert.False(wrongLength);

        // Verify tampering detection: wrong object ID
        bool wrongObject = FinalizationService.VerifyCompletionMac(finalizationKey, version, Guid.NewGuid(), totalChunks, totalPlaintextLength, mac);
        Assert.False(wrongObject);
    }
}
