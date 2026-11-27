using System;
using System.Security.Cryptography;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;

namespace GreenLock.Crypto;

/// <summary>
/// Implements envelope encryption key slot creation and unwrapping using AES-256-GCM (CDSS Section 5.3).
/// </summary>
public sealed class KeySlotService : IKeySlotService
{
    public WrappedKeySlot CreateSlot(
        KeyEncryptionKey kek,
        DataEncryptionKey dek,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(kek);
        ArgumentNullException.ThrowIfNull(dek);

        byte[] nonce = new byte[WrappedKeySlot.NonceLength];
        RandomNumberGenerator.Fill(nonce);

        byte[] ciphertext = new byte[WrappedKeySlot.EncryptedKeyLength];
        byte[] tag = new byte[WrappedKeySlot.TagLength];

        using var aesGcm = new AesGcm(kek.Span, WrappedKeySlot.TagLength);
        aesGcm.Encrypt(nonce, dek.Span, ciphertext, tag, associatedData);

        return new WrappedKeySlot(nonce, ciphertext, tag);
    }

    public DataEncryptionKey UnwrapSlot(
        KeyEncryptionKey kek,
        WrappedKeySlot slot,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(kek);
        ArgumentNullException.ThrowIfNull(slot);

        byte[] plaintextDek = new byte[32];
        try
        {
            using var aesGcm = new AesGcm(kek.Span, WrappedKeySlot.TagLength);
            aesGcm.Decrypt(slot.Nonce, slot.EncryptedDek, slot.Tag, plaintextDek, associatedData);

            return new DataEncryptionKey(plaintextDek);
        }
        catch (CryptographicException)
        {
            // Zero out decrypted buffer immediately on failure
            CryptographicOperations.ZeroMemory(plaintextDek);
            throw new CryptographicException("Failed to unwrap DEK: Invalid password, tampered key slot, or mismatched header associated data.");
        }
    }
}
