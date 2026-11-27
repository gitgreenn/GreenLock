using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GreenLock.Core.Secrets;

namespace GreenLock.Crypto;

/// <summary>
/// Computes and verifies the final completion record authentication tag using HKDF-SHA256 and HMAC-SHA256 (CDSS Section 6.5 &amp; EFFS Section 6).
/// Prevents file truncation and record count manipulation.
/// </summary>
public static class FinalizationService
{
    private static readonly byte[] FinalizationInfo = Encoding.UTF8.GetBytes("GreenLock v1 Finalization");
    public const int MacLength = 32; // HMAC-SHA256 produces 32 bytes

    /// <summary>
    /// Derives the dedicated 256-bit finalization key from the DEK via HKDF-SHA256.
    /// </summary>
    public static byte[] DeriveFinalizationKey(DataEncryptionKey dek, ReadOnlySpan<byte> noncePrefix)
    {
        ArgumentNullException.ThrowIfNull(dek);

        byte[] finalizationKey = new byte[32];
        HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            ikm: dek.Span,
            output: finalizationKey,
            salt: noncePrefix,
            info: FinalizationInfo);

        return finalizationKey;
    }

    /// <summary>
    /// Computes the HMAC-SHA256 tag over final completion metadata: Version || ObjectId || TotalChunks || TotalPlaintextLength.
    /// </summary>
    public static byte[] ComputeCompletionMac(
        byte[] finalizationKey,
        ushort formatVersion,
        Guid objectId,
        ulong totalChunks,
        long totalPlaintextLength)
    {
        ArgumentNullException.ThrowIfNull(finalizationKey);

        byte[] data = new byte[2 + 16 + 8 + 8]; // 34 bytes
        BinaryPrimitives.WriteUInt16BigEndian(data[..2], formatVersion);
        if (!objectId.TryWriteBytes(data.AsSpan(2, 16)))
        {
            throw new InvalidOperationException("Failed to serialize ObjectId.");
        }
        BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(18, 8), totalChunks);
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(26, 8), totalPlaintextLength);

        using var hmac = new HMACSHA256(finalizationKey);
        return hmac.ComputeHash(data);
    }

    /// <summary>
    /// Verifies the completion record MAC in constant time.
    /// </summary>
    public static bool VerifyCompletionMac(
        byte[] finalizationKey,
        ushort formatVersion,
        Guid objectId,
        ulong totalChunks,
        long totalPlaintextLength,
        ReadOnlySpan<byte> expectedMac)
    {
        byte[] actualMac = ComputeCompletionMac(finalizationKey, formatVersion, objectId, totalChunks, totalPlaintextLength);
        return CryptographicOperations.FixedTimeEquals(actualMac, expectedMac);
    }
}
