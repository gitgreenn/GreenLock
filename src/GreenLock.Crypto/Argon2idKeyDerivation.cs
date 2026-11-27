using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using Konscious.Security.Cryptography;

namespace GreenLock.Crypto;

/// <summary>
/// Production Argon2id key derivation implementation conforming to RFC 9106 and Green Lock CDSS Section 4.2.
/// </summary>
public sealed class Argon2idKeyDerivation : IPasswordKeyDerivation
{
    public async Task<KeyEncryptionKey> DeriveKeyAsync(
        PasswordSecret password,
        KdfParameters parameters,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(parameters);

        cancellationToken.ThrowIfCancellationRequested();

        // Pass raw UTF-8 password bytes directly to Argon2id
        byte[] rawPassword = password.AsSpan().ToArray();
        try
        {
            using var argon2 = new Argon2id(rawPassword)
            {
                Salt = parameters.Salt,
                MemorySize = parameters.MemorySizeKiB,
                Iterations = parameters.Iterations,
                DegreeOfParallelism = parameters.DegreeOfParallelism
            };

            // Derive exactly 32 bytes (256-bit KEK)
            byte[] derivedBytes = await argon2.GetBytesAsync(32).ConfigureAwait(false);
            return new KeyEncryptionKey(derivedBytes);
        }
        finally
        {
            // Zeroize intermediate raw password copy immediately
            CryptographicOperations.ZeroMemory(rawPassword);
        }
    }
}
