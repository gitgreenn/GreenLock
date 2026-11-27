using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GreenLock.Core;

namespace GreenLock.Storage.Manifest;

/// <summary>
/// Canonical binary serializer for protected folder manifests (EMS Chapter 4).
/// Serializes manifest graph in deterministic ascending EntryId order with strict bounds checking.
/// </summary>
public static class ManifestSerializer
{
    public const int MaxEntries = 250000;
    public const int MaxPathLength = 4096;
    public const int MaxManifestSizeBytes = 67108864; // 64 MiB
    private static readonly byte[] EmptyGuidBytes = new byte[16];

    /// <summary>
    /// Serializes a ManifestModel into canonical deterministic bytes.
    /// </summary>
    public static byte[] Serialize(ManifestModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (model.Entries.Count > MaxEntries)
        {
            throw new InvalidDataException($"Entry count exceeds maximum allowed ({model.Entries.Count} > {MaxEntries}).");
        }

        // Validate graph invariants
        ValidateInvariants(model.Entries);

        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        // 1. Header (42 bytes)
        // FormatVersion (2 bytes UInt16 BE)
        WriteUInt16BE(writer, model.FormatVersion);

        // FolderId (16 bytes)
        writer.Write(model.FolderId.ToByteArray());

        // GenerationId (16 bytes)
        writer.Write(model.GenerationId.ToByteArray());

        // GenerationNumber (8 bytes UInt64 BE)
        WriteUInt64BE(writer, model.GenerationNumber);

        // CreatedUtc (8 bytes Unix seconds BE)
        WriteInt64BE(writer, model.CreatedUtc.ToUnixTimeSeconds());

        // PrivacyMode (1 byte)
        writer.Write((byte)model.PrivacyMode);

        // 2. Entries Count (4 bytes UInt32 BE)
        WriteUInt32BE(writer, (uint)model.Entries.Count);

        // 3. Entries sorted in ascending bytewise order of EntryId
        var sortedEntries = model.Entries.OrderBy(e => e.EntryId).ToList();

        foreach (var entry in sortedEntries)
        {
            // EntryId (16 bytes)
            writer.Write(entry.EntryId.ToByteArray());

            // ParentEntryId (16 bytes)
            writer.Write(entry.ParentEntryId.ToByteArray());

            // IsDirectory (1 byte)
            writer.Write((byte)(entry.IsDirectory ? 1 : 0));

            // HasObjectId (1 byte) + ObjectId (16 bytes if present)
            if (entry.ObjectId.HasValue)
            {
                writer.Write((byte)1);
                writer.Write(entry.ObjectId.Value.ToByteArray());
            }
            else
            {
                writer.Write((byte)0);
                writer.Write(EmptyGuidBytes); // Zeroes
            }

            // PlaintextSize (8 bytes Int64 BE)
            WriteInt64BE(writer, entry.PlaintextSize);

            // ModifiedUtc (8 bytes Int64 BE)
            WriteInt64BE(writer, entry.ModifiedUtc.ToUnixTimeSeconds());

            // RelativePath (Length: 2 bytes UInt16 BE + UTF-8 bytes)
            byte[] pathBytes = Encoding.UTF8.GetBytes(entry.RelativePath);
            if (pathBytes.Length > MaxPathLength)
            {
                throw new InvalidDataException($"Path length exceeds maximum {MaxPathLength} bytes: '{entry.RelativePath}'.");
            }

            WriteUInt16BE(writer, (ushort)pathBytes.Length);
            writer.Write(pathBytes);
        }

        writer.Flush();
        byte[] bytes = ms.ToArray();

        if (bytes.Length > MaxManifestSizeBytes)
        {
            throw new InvalidDataException($"Total manifest size exceeds {MaxManifestSizeBytes} bytes.");
        }

        return bytes;
    }

    /// <summary>
    /// Deserializes and validates canonical manifest bytes into a ManifestModel.
    /// </summary>
    public static ManifestModel Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 55) // Minimum header + entry count (2 + 16 + 16 + 8 + 8 + 1 + 4 = 55 bytes)
        {
            throw new InvalidDataException("Manifest data is truncated.");
        }

        if (bytes.Length > MaxManifestSizeBytes)
        {
            throw new InvalidDataException($"Manifest data exceeds maximum size {MaxManifestSizeBytes} bytes.");
        }

        int offset = 0;

        // 1. Header
        ushort version = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2)); offset += 2;
        if (version != 1)
        {
            throw new InvalidDataException($"Unsupported manifest version {version}.");
        }

        Guid folderId = new Guid(bytes.Slice(offset, 16)); offset += 16;
        Guid genId = new Guid(bytes.Slice(offset, 16)); offset += 16;
        ulong genNum = BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(offset, 8)); offset += 8;
        long createdUnix = BinaryPrimitives.ReadInt64BigEndian(bytes.Slice(offset, 8)); offset += 8;
        var createdUtc = DateTimeOffset.FromUnixTimeSeconds(createdUnix);

        byte privacyByte = bytes[offset++];
        var privacyMode = privacyByte == 1 ? FilenamePrivacyMode.Privacy : FilenamePrivacyMode.Standard;

        uint entryCount = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, 4)); offset += 4;
        if (entryCount > MaxEntries)
        {
            throw new InvalidDataException($"Manifest claims {entryCount} entries, exceeding limit {MaxEntries}.");
        }

        var entries = new List<ManifestEntry>((int)entryCount);

        for (int i = 0; i < entryCount; i++)
        {
            if (offset + 16 + 16 + 1 + 1 + 16 + 8 + 8 + 2 > bytes.Length)
            {
                throw new InvalidDataException("Truncated manifest entry record.");
            }

            Guid entryId = new Guid(bytes.Slice(offset, 16)); offset += 16;
            Guid parentId = new Guid(bytes.Slice(offset, 16)); offset += 16;
            bool isDirectory = bytes[offset++] != 0;

            bool hasObjectId = bytes[offset++] != 0;
            Guid rawObjectId = new Guid(bytes.Slice(offset, 16)); offset += 16;
            Guid? objectId = hasObjectId ? rawObjectId : null;

            long size = BinaryPrimitives.ReadInt64BigEndian(bytes.Slice(offset, 8)); offset += 8;
            long modUnix = BinaryPrimitives.ReadInt64BigEndian(bytes.Slice(offset, 8)); offset += 8;
            var modUtc = DateTimeOffset.FromUnixTimeSeconds(modUnix);

            ushort pathLen = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2)); offset += 2;
            if (offset + pathLen > bytes.Length)
            {
                throw new InvalidDataException("Truncated entry path bytes.");
            }

            string relativePath = Encoding.UTF8.GetString(bytes.Slice(offset, pathLen)); offset += pathLen;

            entries.Add(new ManifestEntry(entryId, parentId, isDirectory, relativePath, objectId, size, modUtc));
        }

        // Validate graph structure and uniqueness
        ValidateInvariants(entries);

        return new ManifestModel(folderId, genId, genNum, privacyMode, entries, createdUtc, version);
    }

    private static void ValidateInvariants(IReadOnlyList<ManifestEntry> entries)
    {
        var entryIds = new HashSet<Guid>();
        var objectIds = new HashSet<Guid>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            // Unique EntryId
            if (!entryIds.Add(entry.EntryId))
            {
                throw new InvalidDataException($"Duplicate entry identifier: {entry.EntryId}.");
            }

            // Unique RelativePath
            if (!paths.Add(entry.RelativePath))
            {
                throw new InvalidDataException($"Duplicate path in manifest: '{entry.RelativePath}'.");
            }

            // Files must have unique ObjectId
            if (!entry.IsDirectory)
            {
                if (!entry.ObjectId.HasValue || entry.ObjectId.Value == Guid.Empty)
                {
                    throw new InvalidDataException($"File entry missing valid ObjectId: '{entry.RelativePath}'.");
                }
                if (!objectIds.Add(entry.ObjectId.Value))
                {
                    throw new InvalidDataException($"Duplicate ObjectId in manifest: {entry.ObjectId.Value}.");
                }
            }
        }
    }

    private static void WriteUInt16BE(BinaryWriter writer, ushort value)
    {
        Span<byte> span = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(span, value);
        writer.Write(span);
    }

    private static void WriteUInt32BE(BinaryWriter writer, uint value)
    {
        Span<byte> span = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(span, value);
        writer.Write(span);
    }

    private static void WriteUInt64BE(BinaryWriter writer, ulong value)
    {
        Span<byte> span = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(span, value);
        writer.Write(span);
    }

    private static void WriteInt64BE(BinaryWriter writer, long value)
    {
        Span<byte> span = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(span, value);
        writer.Write(span);
    }
}
