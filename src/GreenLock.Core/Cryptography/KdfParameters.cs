using System;
using System.Security.Cryptography;

namespace GreenLock.Core.Cryptography;

/// <summary>
/// Password-Based Key Derivation Function parameters for Argon2id.
/// Includes strict bounds checking per Green Lock CDSS Section 4.2 &amp; EFFS Section 4.2 to prevent DoS attacks.
/// </summary>
public sealed record KdfParameters
{
    public const int DefaultMemorySizeKiB = 65536; // 64 MiB
    public const int DefaultIterations = 3;
    public const int DefaultDegreeOfParallelism = 4;
    public const int SaltLength = 16; // 128-bit salt

    // Bounds to protect against Denial of Service / resource exhaustion from untrusted files
    public const int MinMemorySizeKiB = 16384;   // 16 MiB
    public const int MaxMemorySizeKiB = 524288;  // 512 MiB
    public const int MinIterations = 1;
    public const int MaxIterations = 16;
    public const int MinDegreeOfParallelism = 1;
    public const int MaxDegreeOfParallelism = 16;

    public byte[] Salt { get; init; }
    public int MemorySizeKiB { get; init; }
    public int Iterations { get; init; }
    public int DegreeOfParallelism { get; init; }

    public KdfParameters(byte[] salt, int memorySizeKiB = DefaultMemorySizeKiB, int iterations = DefaultIterations, int degreeOfParallelism = DefaultDegreeOfParallelism)
    {
        ArgumentNullException.ThrowIfNull(salt);
        if (salt.Length != SaltLength)
        {
            throw new ArgumentException($"Argon2id salt must be exactly {SaltLength} bytes (128 bits).", nameof(salt));
        }

        ValidateBounds(memorySizeKiB, iterations, degreeOfParallelism);

        Salt = (byte[])salt.Clone();
        MemorySizeKiB = memorySizeKiB;
        Iterations = iterations;
        DegreeOfParallelism = degreeOfParallelism;
    }

    /// <summary>
    /// Creates default KDF parameters with a cryptographically secure 16-byte random salt.
    /// </summary>
    public static KdfParameters CreateDefault()
    {
        byte[] salt = new byte[SaltLength];
        RandomNumberGenerator.Fill(salt);
        return new KdfParameters(salt, DefaultMemorySizeKiB, DefaultIterations, DefaultDegreeOfParallelism);
    }

    public static void ValidateBounds(int memorySizeKiB, int iterations, int degreeOfParallelism)
    {
        if (memorySizeKiB < MinMemorySizeKiB || memorySizeKiB > MaxMemorySizeKiB)
        {
            throw new ArgumentOutOfRangeException(nameof(memorySizeKiB), memorySizeKiB,
                $"Memory size must be between {MinMemorySizeKiB} KiB ({MinMemorySizeKiB / 1024} MiB) and {MaxMemorySizeKiB} KiB ({MaxMemorySizeKiB / 1024} MiB).");
        }

        if (iterations < MinIterations || iterations > MaxIterations)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations), iterations,
                $"Iterations must be between {MinIterations} and {MaxIterations}.");
        }

        if (degreeOfParallelism < MinDegreeOfParallelism || degreeOfParallelism > MaxDegreeOfParallelism)
        {
            throw new ArgumentOutOfRangeException(nameof(degreeOfParallelism), degreeOfParallelism,
                $"Degree of parallelism must be between {MinDegreeOfParallelism} and {MaxDegreeOfParallelism}.");
        }
    }
}
