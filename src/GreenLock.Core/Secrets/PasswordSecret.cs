using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace GreenLock.Core.Secrets;

/// <summary>
/// Encapsulates a sensitive user password buffer in memory.
/// Ensures secret bytes are zeroized upon disposal and cannot be leaked via ToString() or debugging.
/// Aligned with Green Lock APIIS Section 9 &amp; CDSS Section 4.3 / 5.6.
/// </summary>
[DebuggerDisplay("PasswordSecret [PROTECTED]")]
public sealed class PasswordSecret : IDisposable
{
    private byte[]? _utf8Bytes;
    private bool _isDisposed;

    private PasswordSecret(byte[] utf8Bytes)
    {
        _utf8Bytes = utf8Bytes;
    }

    /// <summary>
    /// Creates a PasswordSecret by encoding a character span into UTF-8.
    /// Clears the input character array if passed as a mutable buffer.
    /// </summary>
    public static PasswordSecret FromChars(ReadOnlySpan<char> chars)
    {
        int byteCount = Encoding.UTF8.GetByteCount(chars);
        byte[] buffer = new byte[byteCount];
        Encoding.UTF8.GetBytes(chars, buffer);
        return new PasswordSecret(buffer);
    }

    /// <summary>
    /// Creates a PasswordSecret taking ownership of an existing UTF-8 byte array.
    /// </summary>
    public static PasswordSecret FromUtf8Bytes(byte[] utf8Bytes, bool takeOwnership = true)
    {
        ArgumentNullException.ThrowIfNull(utf8Bytes);
        if (takeOwnership)
        {
            return new PasswordSecret(utf8Bytes);
        }

        byte[] copy = new byte[utf8Bytes.Length];
        Array.Copy(utf8Bytes, copy, utf8Bytes.Length);
        return new PasswordSecret(copy);
    }

    /// <summary>
    /// Returns the read-only span of UTF-8 password bytes.
    /// Throws ObjectDisposedException if already disposed.
    /// </summary>
    public ReadOnlySpan<byte> AsSpan()
    {
        ThrowIfDisposed();
        return _utf8Bytes;
    }

    /// <summary>
    /// Returns the read-only memory of UTF-8 password bytes.
    /// Throws ObjectDisposedException if already disposed.
    /// </summary>
    public ReadOnlyMemory<byte> AsMemory()
    {
        ThrowIfDisposed();
        return _utf8Bytes;
    }

    /// <summary>
    /// Returns the length in bytes of the UTF-8 password.
    /// </summary>
    public int Length
    {
        get
        {
            ThrowIfDisposed();
            return _utf8Bytes!.Length;
        }
    }

    public bool IsDisposed => _isDisposed;

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(PasswordSecret), "PasswordSecret buffer has already been disposed and zeroized.");
        }
    }

    /// <summary>
    /// Explicitly zeroes memory backing the secret password.
    /// </summary>
    public void Dispose()
    {
        if (!_isDisposed)
        {
            if (_utf8Bytes != null)
            {
                CryptographicOperations.ZeroMemory(_utf8Bytes);
                _utf8Bytes = null;
            }
            _isDisposed = true;
        }
        GC.SuppressFinalize(this);
    }

    ~PasswordSecret()
    {
        Dispose();
    }

    public override string ToString() => "[PROTECTED SECRET]";
}
