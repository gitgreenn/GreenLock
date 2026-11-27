using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GreenLock.Core.Secrets;

namespace GreenLock.Crypto;

/// <summary>
/// Authenticated chunk-level and final-record cryptographic operations using AES-256-GCM
/// conforming strictly to EFFS v1.1 Chapter 5 and 6.
/// </summary>
public static class AesGcmChunkCrypto
{
    public const int NonceLength = 12; // 96 bits
    public const int NoncePrefixLength = 4; // 32-bit random prefix per generation (P32)
    public const int TagLength = 16; // 128-bit authentication tag
    public const int ChunkAadLength = 10 + 2 + 2 + 2 + 16 + 16 + 4 + 8 + 4; // 64 bytes
    public const int FinalAadLength = 10 + 2 + 2 + 2 + 16 + 16 + 4; // 52 bytes

    private static readonly byte[] ChunkDomainLabel = Encoding.ASCII.GetBytes("GLK1-CHUNK"); // 10 bytes
    private static readonly byte[] FinalDomainLabel = Encoding.ASCII.GetBytes("GLK1-FINAL"); // 10 bytes

    /// <summary>
    /// Constructs a 12-byte AES-GCM nonce: [4-byte random prefix (P32)] || [64-bit big-endian counter].
    /// Conforms to EFFS v1.1 Section 4.6.
    /// </summary>
    public static void ConstructNonce(ReadOnlySpan<byte> noncePrefix, ulong counter, Span<byte> destinationNonce)
    {
        if (noncePrefix.Length != NoncePrefixLength)
            throw new ArgumentException($"Nonce prefix must be exactly {NoncePrefixLength} bytes.", nameof(noncePrefix));
        if (destinationNonce.Length != NonceLength)
            throw new ArgumentException($"Destination nonce buffer must be {NonceLength} bytes.", nameof(destinationNonce));

        noncePrefix.CopyTo(destinationNonce[..NoncePrefixLength]);
        BinaryPrimitives.WriteUInt64BigEndian(destinationNonce.Slice(NoncePrefixLength, 8), counter);
    }

    /// <summary>
    /// Constructs canonical Associated Data (AAD) for a chunk per EFFS v1.1 Section 5.3 (64 bytes).
    /// </summary>
    public static void ConstructChunkAad(
        ushort majorVersion,
        ushort minorVersion,
        ushort suiteId,
        Guid fileId,
        Guid generationId,
        uint chunkSize,
        ulong chunkIndex,
        uint plaintextLength,
        Span<byte> destinationAad)
    {
        if (destinationAad.Length != ChunkAadLength)
            throw new ArgumentException($"Destination AAD buffer must be {ChunkAadLength} bytes.", nameof(destinationAad));

        // 1. ASCII "GLK1-CHUNK" (10 bytes)
        ChunkDomainLabel.CopyTo(destinationAad[..10]);

        // 2. MajorVersion (2 bytes), MinorVersion (2 bytes), SuiteId (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(10, 2), majorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(12, 2), minorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(14, 2), suiteId);

        // 3. FileId (16 bytes), GenerationId (16 bytes)
        if (!fileId.TryWriteBytes(destinationAad.Slice(16, 16)))
            throw new InvalidOperationException("Failed to serialize FileId.");
        if (!generationId.TryWriteBytes(destinationAad.Slice(32, 16)))
            throw new InvalidOperationException("Failed to serialize GenerationId.");

        // 4. ChunkSize (4 bytes), ChunkIndex (8 bytes), PlaintextLength (4 bytes)
        BinaryPrimitives.WriteUInt32BigEndian(destinationAad.Slice(48, 4), chunkSize);
        BinaryPrimitives.WriteUInt64BigEndian(destinationAad.Slice(52, 8), chunkIndex);
        BinaryPrimitives.WriteUInt32BigEndian(destinationAad.Slice(60, 4), plaintextLength);
    }

    /// <summary>
    /// Constructs canonical Associated Data (AAD) for the final completion record per EFFS v1.1 Section 6.3 (52 bytes).
    /// </summary>
    public static void ConstructFinalAad(
        ushort majorVersion,
        ushort minorVersion,
        ushort suiteId,
        Guid fileId,
        Guid generationId,
        uint chunkSize,
        Span<byte> destinationAad)
    {
        if (destinationAad.Length != FinalAadLength)
            throw new ArgumentException($"Destination AAD buffer must be {FinalAadLength} bytes.", nameof(destinationAad));

        // 1. ASCII "GLK1-FINAL" (10 bytes)
        FinalDomainLabel.CopyTo(destinationAad[..10]);

        // 2. MajorVersion (2 bytes), MinorVersion (2 bytes), SuiteId (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(10, 2), majorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(12, 2), minorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(destinationAad.Slice(14, 2), suiteId);

        // 3. FileId (16 bytes), GenerationId (16 bytes)
        if (!fileId.TryWriteBytes(destinationAad.Slice(16, 16)))
            throw new InvalidOperationException("Failed to serialize FileId.");
        if (!generationId.TryWriteBytes(destinationAad.Slice(32, 16)))
            throw new InvalidOperationException("Failed to serialize GenerationId.");

        // 4. ChunkSize (4 bytes)
        BinaryPrimitives.WriteUInt32BigEndian(destinationAad.Slice(48, 4), chunkSize);
    }

    /// <summary>
    /// Encrypts a plaintext chunk or final payload using AES-256-GCM.
    /// </summary>
    public static void Encrypt(
        DataEncryptionKey dek,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> plaintext,
        Span<byte> destinationCiphertext,
        Span<byte> destinationTag,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(dek);

        using var aesGcm = new AesGcm(dek.Span, TagLength);
        aesGcm.Encrypt(nonce, plaintext, destinationCiphertext, destinationTag, associatedData);
    }

    /// <summary>
    /// Decrypts and authenticates a chunk or final payload using AES-256-GCM.
    /// Throws CryptographicException if authentication fails, zeroing destination buffer.
    /// </summary>
    public static void Decrypt(
        DataEncryptionKey dek,
        ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> tag,
        Span<byte> destinationPlaintext,
        ReadOnlySpan<byte> associatedData)
    {
        ArgumentNullException.ThrowIfNull(dek);

        try
        {
            using var aesGcm = new AesGcm(dek.Span, TagLength);
            aesGcm.Decrypt(nonce, ciphertext, tag, destinationPlaintext, associatedData);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(destinationPlaintext);
            throw new CryptographicException("Authentication failed: ciphertext, tag, or associated data has been modified or corrupted.");
        }
    }
}
