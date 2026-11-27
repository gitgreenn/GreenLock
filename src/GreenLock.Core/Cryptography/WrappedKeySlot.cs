using System;

namespace GreenLock.Core.Cryptography;

/// <summary>
/// Authenticated wrapped key slot containing an encrypted 256-bit DEK (APIIS Section 9 &amp; CDSS Section 5.3).
/// Wrapped using AES-256-GCM under the password-derived KEK.
/// </summary>
public sealed record WrappedKeySlot
{
    public const int NonceLength = 12; // 96-bit AES-GCM nonce
    public const int EncryptedKeyLength = 32; // 256-bit DEK ciphertext
    public const int TagLength = 16; // 128-bit GCM tag
    public const int TotalSerializedLength = NonceLength + EncryptedKeyLength + TagLength; // 60 bytes

    public byte[] Nonce { get; init; }
    public byte[] EncryptedDek { get; init; }
    public byte[] Tag { get; init; }

    public WrappedKeySlot(byte[] nonce, byte[] encryptedDek, byte[] tag)
    {
        ArgumentNullException.ThrowIfNull(nonce);
        ArgumentNullException.ThrowIfNull(encryptedDek);
        ArgumentNullException.ThrowIfNull(tag);

        if (nonce.Length != NonceLength)
            throw new ArgumentException($"Nonce must be {NonceLength} bytes.", nameof(nonce));
        if (encryptedDek.Length != EncryptedKeyLength)
            throw new ArgumentException($"Encrypted DEK must be {EncryptedKeyLength} bytes.", nameof(encryptedDek));
        if (tag.Length != TagLength)
            throw new ArgumentException($"Tag must be {TagLength} bytes.", nameof(tag));

        Nonce = (byte[])nonce.Clone();
        EncryptedDek = (byte[])encryptedDek.Clone();
        Tag = (byte[])tag.Clone();
    }

    /// <summary>
    /// Serializes the wrapped key slot into a contiguous 60-byte buffer: [Nonce: 12][EncryptedDek: 32][Tag: 16].
    /// </summary>
    public byte[] ToByteArray()
    {
        byte[] bytes = new byte[TotalSerializedLength];
        Buffer.BlockCopy(Nonce, 0, bytes, 0, NonceLength);
        Buffer.BlockCopy(EncryptedDek, 0, bytes, NonceLength, EncryptedKeyLength);
        Buffer.BlockCopy(Tag, 0, bytes, NonceLength + EncryptedKeyLength, TagLength);
        return bytes;
    }

    /// <summary>
    /// Deserializes a wrapped key slot from a contiguous 60-byte buffer.
    /// </summary>
    public static WrappedKeySlot FromReadOnlySpan(ReadOnlySpan<byte> span)
    {
        if (span.Length != TotalSerializedLength)
        {
            throw new ArgumentException($"Span must be exactly {TotalSerializedLength} bytes to deserialize a WrappedKeySlot.", nameof(span));
        }

        byte[] nonce = span[..NonceLength].ToArray();
        byte[] encryptedDek = span.Slice(NonceLength, EncryptedKeyLength).ToArray();
        byte[] tag = span.Slice(NonceLength + EncryptedKeyLength, TagLength).ToArray();

        return new WrappedKeySlot(nonce, encryptedDek, tag);
    }
}
