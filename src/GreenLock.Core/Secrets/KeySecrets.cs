using System;
using System.Diagnostics;
using System.Security.Cryptography;

namespace GreenLock.Core.Secrets;

/// <summary>
/// Abstract base class for sensitive cryptographic key material (256-bit / 32-byte).
/// Guarantees zeroization on disposal and prevents logging leaks.
/// </summary>
public abstract class SecretKey : IDisposable
{
    private byte[]? _keyBytes;
    private bool _isDisposed;

    protected SecretKey(byte[] keyBytes)
    {
        ArgumentNullException.ThrowIfNull(keyBytes);
        if (keyBytes.Length != 32)
        {
            throw new ArgumentException("Secret key must be exactly 32 bytes (256 bits) for Green Lock cryptographic operations.", nameof(keyBytes));
        }
        _keyBytes = keyBytes;
    }

    public ReadOnlySpan<byte> Span
    {
        get
        {
            ThrowIfDisposed();
            return _keyBytes;
        }
    }

    public ReadOnlyMemory<byte> Memory
    {
        get
        {
            ThrowIfDisposed();
            return _keyBytes;
        }
    }

    public int Length => 32;

    public bool IsDisposed => _isDisposed;

    protected void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(GetType().Name, "Key material has been zeroized and disposed.");
        }
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            if (_keyBytes != null)
            {
                CryptographicOperations.ZeroMemory(_keyBytes);
                _keyBytes = null;
            }
            _isDisposed = true;
        }
        GC.SuppressFinalize(this);
    }

    ~SecretKey()
    {
        Dispose();
    }

    public sealed override string ToString() => $"[{GetType().Name} PROTECTED]";
}

/// <summary>
/// Per-file Data Encryption Key (DEK). A 256-bit random key unique to each encrypted file or manifest generation.
/// </summary>
[DebuggerDisplay("DataEncryptionKey [PROTECTED 256-bit]")]
public sealed class DataEncryptionKey : SecretKey
{
    public DataEncryptionKey(byte[] keyBytes) : base(keyBytes) { }

    /// <summary>
    /// Generates a new cryptographically secure random 256-bit DEK using the OS CSPRNG.
    /// </summary>
    public static DataEncryptionKey Generate()
    {
        byte[] key = new byte[32];
        RandomNumberGenerator.Fill(key);
        return new DataEncryptionKey(key);
    }
}

/// <summary>
/// Key Encryption Key (KEK). A 256-bit key derived from the user password via Argon2id used to wrap/unwrap DEKs.
/// </summary>
[DebuggerDisplay("KeyEncryptionKey [PROTECTED 256-bit]")]
public sealed class KeyEncryptionKey : SecretKey
{
    public KeyEncryptionKey(byte[] keyBytes) : base(keyBytes) { }
}

/// <summary>
/// Derived key material from a KDF (e.g., Argon2id or HKDF).
/// </summary>
[DebuggerDisplay("DerivedKey [PROTECTED 256-bit]")]
public sealed class DerivedKey : SecretKey
{
    public DerivedKey(byte[] keyBytes) : base(keyBytes) { }
}
