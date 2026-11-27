using System;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;

namespace GreenLock.Crypto;

/// <summary>
/// Service contract for creating and unwrapping encrypted DEK key slots (APIIS Section 9 &amp; CDSS Section 5.3).
/// </summary>
public interface IKeySlotService
{
    WrappedKeySlot CreateSlot(
        KeyEncryptionKey kek,
        DataEncryptionKey dek,
        ReadOnlySpan<byte> associatedData);

    DataEncryptionKey UnwrapSlot(
        KeyEncryptionKey kek,
        WrappedKeySlot slot,
        ReadOnlySpan<byte> associatedData);
}
