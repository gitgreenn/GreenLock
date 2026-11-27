using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using GreenLock.Core.Cryptography;

namespace GreenLock.Format;

/// <summary>
/// Encapsulates the fixed prefix, immutable header, and key slot of a .glk file per EFFS v1.1 Chapter 3.
/// </summary>
public sealed record GlkHeader
{
    public ushort MajorVersion { get; init; } = GlkConstants.MajorVersion;
    public ushort MinorVersion { get; init; } = GlkConstants.MinorVersion;
    public ushort SuiteId { get; init; } = GlkConstants.SuiteId;
    public ushort Flags { get; init; } = GlkConstants.DefaultFlags;
    public uint ChunkSize { get; init; } = GlkConstants.DefaultChunkSize;

    public Guid FileId { get; init; }
    public Guid GenerationId { get; init; }
    public byte[] NoncePrefix { get; init; } // 4 bytes

    public KdfParameters KdfParams { get; init; }
    public WrappedKeySlot KeySlot { get; init; }

    public GlkHeader(
        Guid fileId,
        Guid generationId,
        byte[] noncePrefix,
        uint chunkSize,
        KdfParameters kdfParams,
        WrappedKeySlot keySlot)
    {
        ArgumentNullException.ThrowIfNull(noncePrefix);
        ArgumentNullException.ThrowIfNull(kdfParams);
        ArgumentNullException.ThrowIfNull(keySlot);

        if (noncePrefix.Length != GlkConstants.NoncePrefixLength)
            throw new ArgumentException($"Nonce prefix must be exactly {GlkConstants.NoncePrefixLength} bytes.", nameof(noncePrefix));

        FileId = fileId;
        GenerationId = generationId;
        NoncePrefix = (byte[])noncePrefix.Clone();
        ChunkSize = chunkSize;
        KdfParams = kdfParams;
        KeySlot = keySlot;
    }

    /// <summary>
    /// Builds the exact canonical Associated Data for key wrapping per EFFS v1.1 Section 4.4 (85 bytes).
    /// </summary>
    public static byte[] BuildKeyWrapAad(
        ushort majorVersion,
        ushort minorVersion,
        ushort suiteId,
        Guid fileId,
        Guid generationId,
        ushort keySlotId,
        ushort kdfId,
        ushort kdfVersion,
        uint memoryCost,
        uint timeCost,
        uint parallelism,
        ReadOnlySpan<byte> salt)
    {
        byte[] aad = new byte[85];
        // 1. ASCII "GLK1-KEY-WRAP" (13 bytes)
        GlkConstants.KeyWrapDomainLabel.CopyTo(aad.AsSpan(0, 13));

        // 2. MajorVersion (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(13, 2), majorVersion);

        // 3. MinorVersion (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(15, 2), minorVersion);

        // 4. SuiteId (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(17, 2), suiteId);

        // 5. FileId (16 bytes)
        if (!fileId.TryWriteBytes(aad.AsSpan(19, 16)))
            throw new InvalidOperationException("Failed to serialize FileId.");

        // 6. GenerationId (16 bytes)
        if (!generationId.TryWriteBytes(aad.AsSpan(35, 16)))
            throw new InvalidOperationException("Failed to serialize GenerationId.");

        // 7. KeySlotId (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(51, 2), keySlotId);

        // 8. KdfId (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(53, 2), kdfId);

        // 9. KdfVersion (2 bytes)
        BinaryPrimitives.WriteUInt16BigEndian(aad.AsSpan(55, 2), kdfVersion);

        // 10. MemoryCost (4 bytes), TimeCost (4 bytes), Parallelism (4 bytes)
        BinaryPrimitives.WriteUInt32BigEndian(aad.AsSpan(57, 4), memoryCost);
        BinaryPrimitives.WriteUInt32BigEndian(aad.AsSpan(61, 4), timeCost);
        BinaryPrimitives.WriteUInt32BigEndian(aad.AsSpan(65, 4), parallelism);

        // 11. Salt (16 bytes)
        salt.CopyTo(aad.AsSpan(69, 16));

        return aad;
    }

    public byte[] BuildKeyWrapAad()
    {
        return BuildKeyWrapAad(
            MajorVersion,
            MinorVersion,
            SuiteId,
            FileId,
            GenerationId,
            keySlotId: 1,
            kdfId: 1,
            kdfVersion: 19,
            (uint)KdfParams.MemorySizeKiB,
            (uint)KdfParams.Iterations,
            (uint)KdfParams.DegreeOfParallelism,
            KdfParams.Salt);
    }

    /// <summary>
    /// Writes the full header (Fixed Prefix + Immutable Header + Key Slot = 188 bytes) to output stream.
    /// </summary>
    public void WriteToStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        byte[] buffer = new byte[GlkConstants.TotalHeaderLength];
        var span = buffer.AsSpan();

        // --- 1. Fixed Prefix (24 bytes) ---
        GlkConstants.MagicBytes.CopyTo(span[..8]);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(8, 2), MajorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(10, 2), MinorVersion);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(12, 2), SuiteId);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(14, 2), Flags);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(16, 4), GlkConstants.BaselineHeaderLength); // 164
        span.Slice(20, 4).Clear(); // Reserved 4 bytes

        // --- 2. Immutable Header (64 bytes, offset 24) ---
        var immSpan = span.Slice(24, 64);
        FileId.TryWriteBytes(immSpan[..16]);
        GenerationId.TryWriteBytes(immSpan.Slice(16, 16));
        BinaryPrimitives.WriteUInt32BigEndian(immSpan.Slice(32, 4), ChunkSize);
        NoncePrefix.CopyTo(immSpan.Slice(36, 4));
        BinaryPrimitives.WriteUInt16BigEndian(immSpan.Slice(40, 2), GlkConstants.ContentNonceMode); // 1
        BinaryPrimitives.WriteUInt16BigEndian(immSpan.Slice(42, 2), GlkConstants.KeySlotCount); // 1
        immSpan.Slice(44, 20).Clear(); // Reserved 20 bytes

        // --- 3. Key Slot Record (100 bytes, offset 88) ---
        var slotSpan = span.Slice(88, 100);
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan[..2], 1); // KeySlotId
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan.Slice(2, 2), 1); // KdfId (Argon2id)
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan.Slice(4, 2), 19); // KdfVersion (0x13)
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan.Slice(6, 2), 0); // KdfFlags
        BinaryPrimitives.WriteUInt32BigEndian(slotSpan.Slice(8, 4), (uint)KdfParams.MemorySizeKiB);
        BinaryPrimitives.WriteUInt32BigEndian(slotSpan.Slice(12, 4), (uint)KdfParams.Iterations);
        BinaryPrimitives.WriteUInt32BigEndian(slotSpan.Slice(16, 4), (uint)KdfParams.DegreeOfParallelism);
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan.Slice(20, 2), (ushort)KdfParams.Salt.Length); // 16
        BinaryPrimitives.WriteUInt16BigEndian(slotSpan.Slice(22, 2), (ushort)KeySlot.EncryptedDek.Length); // 32

        KdfParams.Salt.CopyTo(slotSpan.Slice(24, 16));
        KeySlot.Nonce.CopyTo(slotSpan.Slice(40, 12));
        KeySlot.EncryptedDek.CopyTo(slotSpan.Slice(52, 32));
        KeySlot.Tag.CopyTo(slotSpan.Slice(84, 16));

        stream.Write(buffer, 0, buffer.Length);
    }

    /// <summary>
    /// Reads and strictly validates the .glk header from an input stream.
    /// </summary>
    public static GlkHeader ReadFromStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        byte[] buffer = new byte[GlkConstants.TotalHeaderLength];
        int bytesRead = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (bytesRead < buffer.Length)
        {
            throw new InvalidDataException($"Stream is truncated: expected at least {GlkConstants.TotalHeaderLength} header bytes, got {bytesRead}.");
        }

        var span = buffer.AsSpan();

        // 1. Validate Magic
        if (!span[..8].SequenceEqual(GlkConstants.MagicBytes))
        {
            throw new InvalidDataException("Invalid magic identifier: not a valid Green Lock encrypted file.");
        }

        // 2. Validate Versions
        ushort major = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(8, 2));
        ushort minor = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(10, 2));
        if (major != GlkConstants.MajorVersion)
        {
            throw new InvalidDataException($"Unsupported format major version {major}. Supported version is {GlkConstants.MajorVersion}.");
        }

        // 3. Validate Suite
        ushort suiteId = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(12, 2));
        if (suiteId != GlkConstants.SuiteId)
        {
            throw new InvalidDataException($"Unsupported cryptographic suite {suiteId}. Expected {GlkConstants.SuiteId} (AES-256-GCM + Argon2id).");
        }

        ushort flags = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(14, 2));
        uint headerLength = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(16, 4));
        if (headerLength != GlkConstants.BaselineHeaderLength)
        {
            throw new InvalidDataException($"Invalid header length: {headerLength}. Expected {GlkConstants.BaselineHeaderLength}.");
        }

        // Check reserved prefix bytes
        if (!span.Slice(20, 4).SequenceEqual(stackalloc byte[4]))
        {
            throw new InvalidDataException("Reserved prefix bytes must be zero.");
        }

        // 4. Immutable Header
        var immSpan = span.Slice(24, 64);
        Guid fileId = new Guid(immSpan[..16]);
        Guid genId = new Guid(immSpan.Slice(16, 16));
        uint chunkSize = BinaryPrimitives.ReadUInt32BigEndian(immSpan.Slice(32, 4));
        if (chunkSize < 4096 || chunkSize > 67108864) // 4 KiB to 64 MiB
        {
            throw new InvalidDataException($"Invalid chunk size {chunkSize}. Must be between 4 KiB and 64 MiB.");
        }

        byte[] noncePrefix = immSpan.Slice(36, 4).ToArray();
        ushort nonceMode = BinaryPrimitives.ReadUInt16BigEndian(immSpan.Slice(40, 2));
        ushort slotCount = BinaryPrimitives.ReadUInt16BigEndian(immSpan.Slice(42, 2));
        if (nonceMode != 1 || slotCount != 1)
        {
            throw new InvalidDataException($"Unsupported nonce mode ({nonceMode}) or key slot count ({slotCount}).");
        }

        // 5. Key Slot Record
        var slotSpan = span.Slice(88, 100);
        ushort keySlotId = BinaryPrimitives.ReadUInt16BigEndian(slotSpan[..2]);
        ushort kdfId = BinaryPrimitives.ReadUInt16BigEndian(slotSpan.Slice(2, 2));
        ushort kdfVer = BinaryPrimitives.ReadUInt16BigEndian(slotSpan.Slice(4, 2));
        ushort kdfFlags = BinaryPrimitives.ReadUInt16BigEndian(slotSpan.Slice(6, 2));
        if (keySlotId != 1 || kdfId != 1 || kdfVer != 19 || kdfFlags != 0)
        {
            throw new InvalidDataException($"Unsupported Key Slot (ID={keySlotId}, KDF={kdfId}, Version={kdfVer}, Flags={kdfFlags}).");
        }

        uint memKiB = BinaryPrimitives.ReadUInt32BigEndian(slotSpan.Slice(8, 4));
        uint iter = BinaryPrimitives.ReadUInt32BigEndian(slotSpan.Slice(12, 4));
        uint lanes = BinaryPrimitives.ReadUInt32BigEndian(slotSpan.Slice(16, 4));
        ushort saltLen = BinaryPrimitives.ReadUInt16BigEndian(slotSpan.Slice(20, 2));
        ushort keyLen = BinaryPrimitives.ReadUInt16BigEndian(slotSpan.Slice(22, 2));

        if (saltLen != 16 || keyLen != 32)
        {
            throw new InvalidDataException($"Invalid key slot lengths: salt={saltLen}, key={keyLen}.");
        }

        // Validate KDF bounds to prevent DoS before allocating/processing
        KdfParameters.ValidateBounds((int)memKiB, (int)iter, (int)lanes);

        byte[] salt = slotSpan.Slice(24, 16).ToArray();
        var kdfParams = new KdfParameters(salt, (int)memKiB, (int)iter, (int)lanes);

        byte[] wrapNonce = slotSpan.Slice(40, 12).ToArray();
        byte[] encDek = slotSpan.Slice(52, 32).ToArray();
        byte[] wrapTag = slotSpan.Slice(84, 16).ToArray();

        var keySlot = new WrappedKeySlot(wrapNonce, encDek, wrapTag);

        return new GlkHeader(fileId, genId, noncePrefix, chunkSize, kdfParams, keySlot)
        {
            MajorVersion = major,
            MinorVersion = minor,
            SuiteId = suiteId,
            Flags = flags
        };
    }
}
