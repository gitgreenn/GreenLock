using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;

namespace GreenLock.Crypto;

/// <summary>
/// Password-Based Key Derivation contract (APIIS Section 9 &amp; CDSS Section 4.2).
/// Derives a 256-bit KEK from a user password and salt using Argon2id.
/// </summary>
public interface IPasswordKeyDerivation
{
    Task<KeyEncryptionKey> DeriveKeyAsync(
        PasswordSecret password,
        KdfParameters parameters,
        CancellationToken cancellationToken = default);
}
