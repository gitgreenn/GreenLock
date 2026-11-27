using System;
using System.Text;

namespace GreenLock.Format;

/// <summary>
/// Binary format constants defined by Green Lock Encrypted File Format Specification (EFFS v1.1).
/// </summary>
public static class GlkConstants
{
    // Fixed Prefix Constants
    public static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("GLKFILE1"); // 8 bytes
    public const ushort MajorVersion = 1;
    public const ushort MinorVersion = 1;
    public const ushort SuiteId = 0x0001; // AES-256-GCM + Argon2id
    public const ushort DefaultFlags = 0x0000;
    public const uint BaselineHeaderLength = 164; // 64 (Immutable Header) + 100 (Key Slot)
    public const int FixedPrefixLength = 24;
    public const int ImmutableHeaderLength = 64;
    public const int KeySlotLength = 100;
    public const int TotalHeaderLength = FixedPrefixLength + ImmutableHeaderLength + KeySlotLength; // 188 bytes

    // Content Constants
    public const uint DefaultChunkSize = 1048576; // 1 MiB (1,048,576 bytes)
    public const ushort ContentNonceMode = 1; // 4-byte prefix + 64-bit big-endian counter
    public const ushort KeySlotCount = 1;
    public const int NoncePrefixLength = 4; // 32-bit random prefix

    // Record Types
    public const byte DataChunkRecordType = 0x01;
    public const byte FinalRecordType = 0xFF;
    public const ushort FinalCiphertextLength = 24;
    public const int AesGcmTagLength = 16;

    // Completion Marker
    public static readonly byte[] CompletionMarker = Encoding.ASCII.GetBytes("GLKEND01"); // 8 bytes

    // AAD Domain Labels
    public static readonly byte[] KeyWrapDomainLabel = Encoding.ASCII.GetBytes("GLK1-KEY-WRAP"); // 13 bytes
    public static readonly byte[] ChunkDomainLabel = Encoding.ASCII.GetBytes("GLK1-CHUNK"); // 10 bytes
    public static readonly byte[] FinalDomainLabel = Encoding.ASCII.GetBytes("GLK1-FINAL"); // 10 bytes
}
