using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Crypto;

namespace GreenLock.Storage.Manifest;

/// <summary>
/// Encrypts and decrypts protected-folder manifest.glkm files per EMS Chapter 5 &amp; 6.
/// Wraps a dedicated 256-bit Manifest Encryption Key (MEK) and authenticates manifest payload with AES-256-GCM.
/// </summary>
public sealed class ManifestCryptoService
{
    public static readonly byte[] ManifestMagic = Encoding.ASCII.GetBytes("GLKMAN01"); // 8 bytes
    private static readonly byte[] MekWrapAadDomain = Encoding.ASCII.GetBytes("GLKM1-WRAP"); // 10 bytes
    private static readonly byte[] ManifestAadDomain = Encoding.ASCII.GetBytes("GLKM1-MANIFEST"); // 14 bytes

    public const ushort ManifestEnvelopeVersion = 1;
    public const int HeaderFixedLength = 8 + 2 + 16 + 16 + 8 + 4 + 4 + 4 + 16 + 60 + 12 + 8; // 154 bytes

    private readonly IPasswordKeyDerivation _kdf;
    private readonly IKeySlotService _keySlotService;

    public ManifestCryptoService(IPasswordKeyDerivation? kdf = null, IKeySlotService? keySlotService = null)
    {
        _kdf = kdf ?? new Argon2idKeyDerivation();
        _keySlotService = keySlotService ?? new KeySlotService();
    }

    public async Task WriteManifestAsync(
        Stream destinationStream,
        ManifestModel model,
        PasswordSecret password,
        KdfParameters? kdfParams = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destinationStream);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(password);

        // 1. Serialize canonical manifest bytes
        byte[] canonicalPlaintext = ManifestSerializer.Serialize(model);

        // 2. Generate random 256-bit MEK
        using var mek = DataEncryptionKey.Generate();

        // 3. Derive MKEK from password via Argon2id
        kdfParams ??= KdfParameters.CreateDefault();
        using var mkek = await _kdf.DeriveKeyAsync(password, kdfParams, cancellationToken).ConfigureAwait(false);

        // 4. Wrap MEK with MKEK
        byte[] mekWrapAad = BuildMekWrapAad(model.FolderId, model.GenerationId, model.GenerationNumber);
        WrappedKeySlot wrappedMekSlot = _keySlotService.CreateSlot(mkek, mek, mekWrapAad);

        // 5. Encrypt Manifest Payload with AES-256-GCM under MEK
        byte[] manifestNonce = new byte[12];
        RandomNumberGenerator.Fill(manifestNonce);

        byte[] manifestAad = BuildManifestAad(model.FolderId, model.GenerationId, model.GenerationNumber);
        byte[] manifestCiphertext = EncryptPayload(mek.Span, manifestNonce, canonicalPlaintext, manifestAad, out byte[] manifestTag);

        // 6. Write Envelope Header and payload to stream
        byte[] headerBuffer = BuildHeaderBuffer(model, kdfParams, wrappedMekSlot, manifestNonce, (ulong)manifestCiphertext.Length);

        await destinationStream.WriteAsync(headerBuffer, 0, headerBuffer.Length, cancellationToken).ConfigureAwait(false);
        await destinationStream.WriteAsync(manifestCiphertext, 0, manifestCiphertext.Length, cancellationToken).ConfigureAwait(false);
        await destinationStream.WriteAsync(manifestTag, 0, manifestTag.Length, cancellationToken).ConfigureAwait(false);
        await destinationStream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ManifestModel> ReadManifestAsync(
        Stream sourceStream,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourceStream);
        ArgumentNullException.ThrowIfNull(password);

        // 1. Read Envelope Header
        byte[] headerBuffer = new byte[HeaderFixedLength];
        int read = await sourceStream.ReadAtLeastAsync(headerBuffer, HeaderFixedLength, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        if (read < HeaderFixedLength)
        {
            throw new InvalidDataException("Manifest file header is truncated.");
        }

        ParsedHeader header = ParseHeaderBuffer(headerBuffer);

        // 2. Read Ciphertext and Tag
        byte[] ciphertext = new byte[(int)header.CipherLen];
        int cipherRead = await sourceStream.ReadAtLeastAsync(ciphertext, (int)header.CipherLen, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        if (cipherRead < (int)header.CipherLen)
        {
            throw new InvalidDataException("Manifest ciphertext is truncated.");
        }

        byte[] tag = new byte[16];
        int tagRead = await sourceStream.ReadAtLeastAsync(tag, 16, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
        if (tagRead < 16)
        {
            throw new InvalidDataException("Manifest authentication tag is truncated.");
        }

        // 3. Derive MKEK and unwrap MEK
        using var mkek = await _kdf.DeriveKeyAsync(password, header.KdfParams, cancellationToken).ConfigureAwait(false);
        byte[] mekWrapAad = BuildMekWrapAad(header.FolderId, header.GenerationId, header.GenerationNumber);
        using var mek = _keySlotService.UnwrapSlot(mkek, header.WrappedMekSlot, mekWrapAad);

        // 4. Decrypt and authenticate manifest payload
        byte[] canonicalPlaintext = new byte[(int)header.CipherLen];
        byte[] manifestAad = BuildManifestAad(header.FolderId, header.GenerationId, header.GenerationNumber);

        try
        {
            DecryptPayload(mek.Span, header.ManifestNonce, ciphertext, tag, manifestAad, canonicalPlaintext);

            // 5. Parse canonical manifest model
            return ManifestSerializer.Deserialize(canonicalPlaintext);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(canonicalPlaintext);
            throw new CryptographicException("Failed to authenticate manifest: ciphertext or metadata has been tampered with.");
        }
    }

    private static byte[] EncryptPayload(ReadOnlySpan<byte> mekSpan, byte[] nonce, byte[] plaintext, byte[] aad, out byte[] tag)
    {
        byte[] ciphertext = new byte[plaintext.Length];
        tag = new byte[16];
        using var aesGcm = new AesGcm(mekSpan, 16);
        aesGcm.Encrypt(nonce, plaintext, ciphertext, tag, aad);
        return ciphertext;
    }

    private static void DecryptPayload(ReadOnlySpan<byte> mekSpan, byte[] nonce, byte[] ciphertext, byte[] tag, byte[] aad, byte[] plaintext)
    {
        using var aesGcm = new AesGcm(mekSpan, 16);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);
    }

    private static byte[] BuildHeaderBuffer(
        ManifestModel model,
        KdfParameters kdfParams,
        WrappedKeySlot wrappedMekSlot,
        byte[] manifestNonce,
        ulong cipherLen)
    {
        byte[] headerBuffer = new byte[HeaderFixedLength];
        var span = headerBuffer.AsSpan();

        ManifestMagic.CopyTo(span[..8]);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(8, 2), ManifestEnvelopeVersion);
        model.FolderId.TryWriteBytes(span.Slice(10, 16));
        model.GenerationId.TryWriteBytes(span.Slice(26, 16));
        BinaryPrimitives.WriteUInt64BigEndian(span.Slice(42, 8), model.GenerationNumber);

        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(50, 4), (uint)kdfParams.MemorySizeKiB);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(54, 4), (uint)kdfParams.Iterations);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(58, 4), (uint)kdfParams.DegreeOfParallelism);
        kdfParams.Salt.CopyTo(span.Slice(62, 16));

        wrappedMekSlot.Nonce.CopyTo(span.Slice(78, 12));
        wrappedMekSlot.EncryptedDek.CopyTo(span.Slice(90, 32));
        wrappedMekSlot.Tag.CopyTo(span.Slice(122, 16));

        manifestNonce.CopyTo(span.Slice(138, 12));
        BinaryPrimitives.WriteUInt64BigEndian(span.Slice(150, 8), cipherLen);

        return headerBuffer;
    }

    private static ParsedHeader ParseHeaderBuffer(byte[] headerBuffer)
    {
        var span = headerBuffer.AsSpan();

        if (!span[..8].SequenceEqual(ManifestMagic))
        {
            throw new InvalidDataException("Invalid manifest magic identifier: not a valid Green Lock manifest.");
        }

        ushort version = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(8, 2));
        if (version != ManifestEnvelopeVersion)
        {
            throw new InvalidDataException($"Unsupported manifest envelope version: {version}.");
        }

        Guid folderId = new Guid(span.Slice(10, 16));
        Guid genId = new Guid(span.Slice(26, 16));
        ulong genNum = BinaryPrimitives.ReadUInt64BigEndian(span.Slice(42, 8));

        uint memKiB = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(50, 4));
        uint iter = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(54, 4));
        uint lanes = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(58, 4));
        byte[] salt = span.Slice(62, 16).ToArray();

        KdfParameters.ValidateBounds((int)memKiB, (int)iter, (int)lanes);
        var kdfParams = new KdfParameters(salt, (int)memKiB, (int)iter, (int)lanes);

        byte[] wrapNonce = span.Slice(78, 12).ToArray();
        byte[] encMek = span.Slice(90, 32).ToArray();
        byte[] wrapTag = span.Slice(122, 16).ToArray();
        var wrappedKeySlot = new WrappedKeySlot(wrapNonce, encMek, wrapTag);

        byte[] manifestNonce = span.Slice(138, 12).ToArray();
        ulong cipherLen = BinaryPrimitives.ReadUInt64BigEndian(span.Slice(150, 8));

        if (cipherLen > ManifestSerializer.MaxManifestSizeBytes)
        {
            throw new InvalidDataException($"Manifest ciphertext length {cipherLen} exceeds limit {ManifestSerializer.MaxManifestSizeBytes}.");
        }

        return new ParsedHeader(folderId, genId, genNum, kdfParams, wrappedKeySlot, manifestNonce, cipherLen);
    }

    private static byte[] BuildMekWrapAad(Guid folderId, Guid generationId, ulong genNum)
    {
        byte[] aad = new byte[10 + 16 + 16 + 8];
        MekWrapAadDomain.CopyTo(aad.AsSpan(0, 10));
        folderId.TryWriteBytes(aad.AsSpan(10, 16));
        generationId.TryWriteBytes(aad.AsSpan(26, 16));
        BinaryPrimitives.WriteUInt64BigEndian(aad.AsSpan(42, 8), genNum);
        return aad;
    }

    private static byte[] BuildManifestAad(Guid folderId, Guid generationId, ulong genNum)
    {
        byte[] aad = new byte[14 + 16 + 16 + 8];
        ManifestAadDomain.CopyTo(aad.AsSpan(0, 14));
        folderId.TryWriteBytes(aad.AsSpan(14, 16));
        generationId.TryWriteBytes(aad.AsSpan(30, 16));
        BinaryPrimitives.WriteUInt64BigEndian(aad.AsSpan(46, 8), genNum);
        return aad;
    }

    private readonly record struct ParsedHeader(
        Guid FolderId,
        Guid GenerationId,
        ulong GenerationNumber,
        KdfParameters KdfParams,
        WrappedKeySlot WrappedMekSlot,
        byte[] ManifestNonce,
        ulong CipherLen);
}
