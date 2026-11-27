using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Crypto;

namespace GreenLock.Format;

/// <summary>
/// Streams and encrypts files into the .glk format per EFFS v1.1.
/// Implements constant-memory 1 MiB chunk streaming with authenticated completion records.
/// </summary>
public sealed class GlkFileWriter
{
    private readonly IPasswordKeyDerivation _kdf;
    private readonly IKeySlotService _keySlotService;

    public GlkFileWriter(IPasswordKeyDerivation? kdf = null, IKeySlotService? keySlotService = null)
    {
        _kdf = kdf ?? new Argon2idKeyDerivation();
        _keySlotService = keySlotService ?? new KeySlotService();
    }

    public async Task WriteAsync(
        Stream sourceStream,
        Stream destinationStream,
        PasswordSecret password,
        KdfParameters? kdfParams = null,
        uint chunkSize = GlkConstants.DefaultChunkSize,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceStream);
        ArgumentNullException.ThrowIfNull(destinationStream);
        ArgumentNullException.ThrowIfNull(password);

        // 1. Check disk space if writing to file
        if (sourceStream.CanSeek && destinationStream is FileStream destFs)
        {
            try
            {
                long estimatedOutputSize = sourceStream.Length + GlkConstants.TotalHeaderLength + (GlkConstants.AesGcmTagLength * 2) + 1024;
                string destDir = Path.GetDirectoryName(destFs.Name) ?? Directory.GetCurrentDirectory();
                var driveInfo = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destDir)) ?? "C:\\");
                if (driveInfo.IsReady && driveInfo.AvailableFreeSpace < estimatedOutputSize)
                {
                    throw new IOException($"Insufficient disk space on drive {driveInfo.Name}. Required: ~{estimatedOutputSize / 1024 / 1024} MB, Available: {driveInfo.AvailableFreeSpace / 1024 / 1024} MB.");
                }
            }
            catch (IOException) { throw; }
            catch { /* Ignore drive query failures on virtual/UNC paths */ }
        }

        // 2. Generate fresh cryptographic keys and identities
        using var dek = DataEncryptionKey.Generate();
        Guid fileId = Guid.NewGuid();
        Guid generationId = Guid.NewGuid();

        byte[] noncePrefix = new byte[GlkConstants.NoncePrefixLength];
        RandomNumberGenerator.Fill(noncePrefix);

        // 2. KDF & Key Wrapping
        kdfParams ??= KdfParameters.CreateDefault();
        using var kek = await _kdf.DeriveKeyAsync(password, kdfParams, cancellationToken).ConfigureAwait(false);

        byte[] keyWrapAad = GlkHeader.BuildKeyWrapAad(
            GlkConstants.MajorVersion,
            GlkConstants.MinorVersion,
            GlkConstants.SuiteId,
            fileId,
            generationId,
            keySlotId: 1,
            kdfId: 1,
            kdfVersion: 19,
            (uint)kdfParams.MemorySizeKiB,
            (uint)kdfParams.Iterations,
            (uint)kdfParams.DegreeOfParallelism,
            kdfParams.Salt);

        WrappedKeySlot keySlot = _keySlotService.CreateSlot(kek, dek, keyWrapAad);

        // 3. Write Header (188 bytes total)
        var header = new GlkHeader(fileId, generationId, noncePrefix, chunkSize, kdfParams, keySlot);
        header.WriteToStream(destinationStream);

        // 4. Chunk Streaming Loop
        byte[] readBuffer = new byte[chunkSize];
        byte[] ciphertextBuffer = new byte[chunkSize];
        byte[] tagBuffer = new byte[GlkConstants.AesGcmTagLength];
        byte[] nonceBuffer = new byte[AesGcmChunkCrypto.NonceLength];
        byte[] aadBuffer = new byte[AesGcmChunkCrypto.ChunkAadLength];
        byte[] chunkHeaderBytes = new byte[5]; // 1 byte type + 4 bytes length

        ulong chunkIndex = 0;
        ulong totalPlaintextBytes = 0;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int bytesRead = await sourceStream.ReadAtLeastAsync(readBuffer, (int)chunkSize, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                if (bytesRead == 0)
                {
                    break; // EOF reached
                }

                // Construct Nonce & AAD for chunk i
                AesGcmChunkCrypto.ConstructNonce(noncePrefix, chunkIndex, nonceBuffer);
                AesGcmChunkCrypto.ConstructChunkAad(
                    GlkConstants.MajorVersion,
                    GlkConstants.MinorVersion,
                    GlkConstants.SuiteId,
                    fileId,
                    generationId,
                    chunkSize,
                    chunkIndex,
                    (uint)bytesRead,
                    aadBuffer);

                // Encrypt chunk using synchronous helper to avoid span cross-await capture
                EncryptChunkDirect(dek, nonceBuffer, readBuffer, bytesRead, ciphertextBuffer, tagBuffer, aadBuffer);

                // Write Chunk Record: [Type: 0x01][Length: 4][Ciphertext: bytesRead][Tag: 16]
                chunkHeaderBytes[0] = GlkConstants.DataChunkRecordType;
                BinaryPrimitives.WriteUInt32BigEndian(chunkHeaderBytes.AsSpan(1, 4), (uint)bytesRead);

                await destinationStream.WriteAsync(chunkHeaderBytes, 0, 5, cancellationToken).ConfigureAwait(false);
                await destinationStream.WriteAsync(ciphertextBuffer, 0, bytesRead, cancellationToken).ConfigureAwait(false);
                await destinationStream.WriteAsync(tagBuffer, 0, tagBuffer.Length, cancellationToken).ConfigureAwait(false);

                chunkIndex++;
                totalPlaintextBytes += (ulong)bytesRead;
                progress?.Report((long)totalPlaintextBytes);
            }

            // 5. Write Final Completion Record (EFFS Chapter 6)
            byte[] finalPayload = new byte[24];
            BinaryPrimitives.WriteUInt64BigEndian(finalPayload.AsSpan(0, 8), chunkIndex);
            BinaryPrimitives.WriteUInt64BigEndian(finalPayload.AsSpan(8, 8), totalPlaintextBytes);
            GlkConstants.CompletionMarker.CopyTo(finalPayload.AsSpan(16, 8));

            byte[] finalCiphertext = new byte[24];
            byte[] finalTag = new byte[GlkConstants.AesGcmTagLength];
            byte[] finalAad = new byte[AesGcmChunkCrypto.FinalAadLength];

            // Final nonce uses counter value equal to total data chunks
            AesGcmChunkCrypto.ConstructNonce(noncePrefix, chunkIndex, nonceBuffer);
            AesGcmChunkCrypto.ConstructFinalAad(
                GlkConstants.MajorVersion,
                GlkConstants.MinorVersion,
                GlkConstants.SuiteId,
                fileId,
                generationId,
                chunkSize,
                finalAad);

            EncryptFinalDirect(dek, nonceBuffer, finalPayload, finalCiphertext, finalTag, finalAad);

            // Final Record Header: [Type: 0xFF][Length: 2 (24)]
            byte[] finalRecordHeader = new byte[3];
            finalRecordHeader[0] = GlkConstants.FinalRecordType;
            BinaryPrimitives.WriteUInt16BigEndian(finalRecordHeader.AsSpan(1, 2), GlkConstants.FinalCiphertextLength);

            await destinationStream.WriteAsync(finalRecordHeader, 0, 3, cancellationToken).ConfigureAwait(false);
            await destinationStream.WriteAsync(finalCiphertext, 0, 24, cancellationToken).ConfigureAwait(false);
            await destinationStream.WriteAsync(finalTag, 0, 16, cancellationToken).ConfigureAwait(false);

            await destinationStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Zeroize intermediate plaintext and key buffers
            CryptographicOperations.ZeroMemory(readBuffer);
            CryptographicOperations.ZeroMemory(ciphertextBuffer);
        }
    }

    private static void EncryptChunkDirect(
        DataEncryptionKey dek,
        byte[] nonceBuffer,
        byte[] readBuffer,
        int bytesRead,
        byte[] ciphertextBuffer,
        byte[] tagBuffer,
        byte[] aadBuffer)
    {
        AesGcmChunkCrypto.Encrypt(
            dek,
            nonceBuffer,
            readBuffer.AsSpan(0, bytesRead),
            ciphertextBuffer.AsSpan(0, bytesRead),
            tagBuffer,
            aadBuffer);
    }

    private static void EncryptFinalDirect(
        DataEncryptionKey dek,
        byte[] nonceBuffer,
        byte[] finalPayload,
        byte[] finalCiphertext,
        byte[] finalTag,
        byte[] finalAad)
    {
        AesGcmChunkCrypto.Encrypt(
            dek,
            nonceBuffer,
            finalPayload,
            finalCiphertext,
            finalTag,
            finalAad);
    }
}
