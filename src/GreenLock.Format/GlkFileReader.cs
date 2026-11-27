using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Secrets;
using GreenLock.Crypto;

namespace GreenLock.Format;

/// <summary>
/// Reads, validates, and decrypts .glk files per EFFS v1.1.
/// Implements fail-closed verification: wrong passwords, tampered chunks, or truncated files
/// immediately throw CryptographicException or InvalidDataException without publishing unauthenticated data.
/// </summary>
public sealed class GlkFileReader
{
    private readonly IPasswordKeyDerivation _kdf;
    private readonly IKeySlotService _keySlotService;

    public GlkFileReader(IPasswordKeyDerivation? kdf = null, IKeySlotService? keySlotService = null)
    {
        _kdf = kdf ?? new Argon2idKeyDerivation();
        _keySlotService = keySlotService ?? new KeySlotService();
    }

    public async Task ReadAndDecryptAsync(
        Stream sourceStream,
        Stream destinationStream,
        PasswordSecret password,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceStream);
        ArgumentNullException.ThrowIfNull(destinationStream);
        ArgumentNullException.ThrowIfNull(password);

        // 1. Read and validate Header
        GlkHeader header = GlkHeader.ReadFromStream(sourceStream);

        // 2. Derive KEK and unwrap DEK
        using var kek = await _kdf.DeriveKeyAsync(password, header.KdfParams, cancellationToken).ConfigureAwait(false);
        byte[] keyWrapAad = header.BuildKeyWrapAad();
        using var dek = _keySlotService.UnwrapSlot(kek, header.KeySlot, keyWrapAad);

        // 3. Process Record Stream
        byte[] nonceBuffer = new byte[AesGcmChunkCrypto.NonceLength];
        byte[] aadBuffer = new byte[AesGcmChunkCrypto.ChunkAadLength];
        byte[] tagBuffer = new byte[GlkConstants.AesGcmTagLength];
        byte[] readBuffer = new byte[header.ChunkSize];
        byte[] plaintextBuffer = new byte[header.ChunkSize];

        ulong parsedChunks = 0;
        ulong parsedPlaintextBytes = 0;
        bool finalRecordSeen = false;

        try
        {
            while (!finalRecordSeen)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int recordTypeByte = sourceStream.ReadByte();
                if (recordTypeByte == -1)
                {
                    throw new InvalidDataException("Unexpected end of stream: file is truncated before final completion record.");
                }

                byte recordType = (byte)recordTypeByte;

                if (recordType == GlkConstants.DataChunkRecordType)
                {
                    // Read 4-byte chunk plaintext length
                    byte[] lenBytes = new byte[4];
                    int lenRead = await sourceStream.ReadAtLeastAsync(lenBytes, 4, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (lenRead < 4)
                        throw new InvalidDataException("Truncated chunk record length header.");

                    uint chunkLen = BinaryPrimitives.ReadUInt32BigEndian(lenBytes);
                    if (chunkLen == 0 || chunkLen > header.ChunkSize)
                    {
                        throw new InvalidDataException($"Invalid chunk length {chunkLen}: exceeds chunk size {header.ChunkSize} or is zero.");
                    }

                    // Read ciphertext
                    int cipherRead = await sourceStream.ReadAtLeastAsync(readBuffer.AsMemory(0, (int)chunkLen), (int)chunkLen, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (cipherRead < chunkLen)
                        throw new InvalidDataException("Truncated chunk ciphertext.");

                    // Read tag (16 bytes)
                    int tagRead = await sourceStream.ReadAtLeastAsync(tagBuffer, 16, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (tagRead < 16)
                        throw new InvalidDataException("Truncated chunk tag.");

                    // Construct Nonce & AAD
                    AesGcmChunkCrypto.ConstructNonce(header.NoncePrefix, parsedChunks, nonceBuffer);
                    AesGcmChunkCrypto.ConstructChunkAad(
                        header.MajorVersion,
                        header.MinorVersion,
                        header.SuiteId,
                        header.FileId,
                        header.GenerationId,
                        header.ChunkSize,
                        parsedChunks,
                        chunkLen,
                        aadBuffer);

                    // Decrypt & Authenticate chunk using helper to avoid span cross-await capture
                    DecryptChunkDirect(dek, nonceBuffer, readBuffer, (int)chunkLen, tagBuffer, plaintextBuffer, aadBuffer);

                    // Write authenticated plaintext to destination stream
                    await destinationStream.WriteAsync(plaintextBuffer, 0, (int)chunkLen, cancellationToken).ConfigureAwait(false);

                    parsedChunks++;
                    parsedPlaintextBytes += chunkLen;
                    progress?.Report((long)parsedPlaintextBytes);
                }
                else if (recordType == GlkConstants.FinalRecordType)
                {
                    finalRecordSeen = true;

                    // Read 2-byte final record length
                    byte[] finalLenBytes = new byte[2];
                    int finalLenRead = await sourceStream.ReadAtLeastAsync(finalLenBytes, 2, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (finalLenRead < 2)
                        throw new InvalidDataException("Truncated final record length.");

                    ushort finalLen = BinaryPrimitives.ReadUInt16BigEndian(finalLenBytes);
                    if (finalLen != GlkConstants.FinalCiphertextLength)
                    {
                        throw new InvalidDataException($"Invalid final record length {finalLen}. Expected {GlkConstants.FinalCiphertextLength}.");
                    }

                    // Read 24 bytes final ciphertext
                    byte[] finalCiphertext = new byte[24];
                    int finalCipherRead = await sourceStream.ReadAtLeastAsync(finalCiphertext, 24, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (finalCipherRead < 24)
                        throw new InvalidDataException("Truncated final record ciphertext.");

                    // Read 16 bytes final tag
                    int finalTagRead = await sourceStream.ReadAtLeastAsync(tagBuffer, 16, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (finalTagRead < 16)
                        throw new InvalidDataException("Truncated final record tag.");

                    // Construct final nonce and AAD
                    byte[] finalAad = new byte[AesGcmChunkCrypto.FinalAadLength];
                    AesGcmChunkCrypto.ConstructNonce(header.NoncePrefix, parsedChunks, nonceBuffer);
                    AesGcmChunkCrypto.ConstructFinalAad(
                        header.MajorVersion,
                        header.MinorVersion,
                        header.SuiteId,
                        header.FileId,
                        header.GenerationId,
                        header.ChunkSize,
                        finalAad);

                    byte[] finalPayload = new byte[24];
                    DecryptFinalDirect(dek, nonceBuffer, finalCiphertext, tagBuffer, finalPayload, finalAad);

                    ValidateFinalPayload(finalPayload, parsedChunks, parsedPlaintextBytes);

                    // Ensure no trailing bytes exist after final record
                    int trailingByte = sourceStream.ReadByte();
                    if (trailingByte != -1)
                    {
                        throw new InvalidDataException("Illegal trailing bytes detected after final completion record.");
                    }

                    await destinationStream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    throw new InvalidDataException($"Unknown record type: 0x{recordType:X2}.");
                }
            }
        }
        finally
        {
            // Wipe memory buffers on exit
            CryptographicOperations.ZeroMemory(readBuffer);
            CryptographicOperations.ZeroMemory(plaintextBuffer);
        }
    }

    private static void DecryptChunkDirect(
        DataEncryptionKey dek,
        byte[] nonceBuffer,
        byte[] readBuffer,
        int chunkLen,
        byte[] tagBuffer,
        byte[] plaintextBuffer,
        byte[] aadBuffer)
    {
        AesGcmChunkCrypto.Decrypt(
            dek,
            nonceBuffer,
            readBuffer.AsSpan(0, chunkLen),
            tagBuffer,
            plaintextBuffer.AsSpan(0, chunkLen),
            aadBuffer);
    }

    private static void DecryptFinalDirect(
        DataEncryptionKey dek,
        byte[] nonceBuffer,
        byte[] finalCiphertext,
        byte[] tagBuffer,
        byte[] finalPayload,
        byte[] finalAad)
    {
        AesGcmChunkCrypto.Decrypt(
            dek,
            nonceBuffer,
            finalCiphertext,
            tagBuffer,
            finalPayload,
            finalAad);
    }

    private static void ValidateFinalPayload(byte[] finalPayload, ulong parsedChunks, ulong parsedPlaintextBytes)
    {
        ulong authenticatedChunks = BinaryPrimitives.ReadUInt64BigEndian(finalPayload.AsSpan(0, 8));
        ulong authenticatedLength = BinaryPrimitives.ReadUInt64BigEndian(finalPayload.AsSpan(8, 8));
        var markerSpan = finalPayload.AsSpan(16, 8);

        if (!markerSpan.SequenceEqual(GlkConstants.CompletionMarker))
        {
            throw new InvalidDataException("Invalid completion marker in final record.");
        }

        if (authenticatedChunks != parsedChunks)
        {
            throw new InvalidDataException($"Chunk count mismatch: final record claims {authenticatedChunks} chunks, parsed {parsedChunks}.");
        }

        if (authenticatedLength != parsedPlaintextBytes)
        {
            throw new InvalidDataException($"Plaintext length mismatch: final record claims {authenticatedLength} bytes, parsed {parsedPlaintextBytes}.");
        }
    }
}
