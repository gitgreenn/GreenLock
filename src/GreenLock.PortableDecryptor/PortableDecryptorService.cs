using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage;

namespace GreenLock.PortableDecryptor;

/// <summary>
/// Result of a portable decryption operation.
/// </summary>
public sealed record PortableDecryptResult(
    bool Succeeded,
    string? DestinationPath,
    long BytesWritten,
    OperationError? Error)
{
    public static PortableDecryptResult Success(string destinationPath, long bytesWritten) =>
        new(true, destinationPath, bytesWritten, null);

    public static PortableDecryptResult Failure(OperationError error) =>
        new(false, null, 0, error);
}

/// <summary>
/// Result of an integrity verification without writing plaintext.
/// </summary>
public sealed record PortableVerificationResult(
    bool Succeeded,
    ulong ChunksVerified,
    long PlaintextSize,
    OperationError? Error)
{
    public static PortableVerificationResult Success(ulong chunks, long size) =>
        new(true, chunks, size, null);

    public static PortableVerificationResult Failure(OperationError error) =>
        new(false, 0, 0, error);
}

/// <summary>
/// Standalone decryptor interface aligned with APIIS Section 16.
/// Operates without system installation, network access, or external service dependencies.
/// </summary>
public interface IPortableDecryptor
{
    Task<PortableDecryptResult> DecryptFileAsync(
        string encryptedFilePath,
        PasswordSecret password,
        string destinationPath,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default);

    Task<PortableDecryptResult> DecryptFolderAsync(
        string protectedFolderPath,
        PasswordSecret password,
        string destinationFolderPath,
        IProgress<FolderProgressInfo>? progress = null,
        CancellationToken cancellationToken = default);

    Task<PortableVerificationResult> VerifyFileIntegrityAsync(
        string encryptedFilePath,
        PasswordSecret password,
        CancellationToken cancellationToken = default);
}

public sealed class PortableDecryptorService : IPortableDecryptor
{
    private readonly GlkFileReader _fileReader;
    private readonly ProtectedFolderEngine _folderEngine;

    public PortableDecryptorService(
        GlkFileReader? fileReader = null,
        ProtectedFolderEngine? folderEngine = null)
    {
        _fileReader = fileReader ?? new GlkFileReader();
        _folderEngine = folderEngine ?? new ProtectedFolderEngine();
    }

    public async Task<PortableDecryptResult> DecryptFileAsync(
        string encryptedFilePath,
        PasswordSecret password,
        string destinationPath,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(password);

        if (!File.Exists(encryptedFilePath))
        {
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.PathRejected, $"Encrypted source file not found: '{encryptedFilePath}'."));
        }

        string tempDest = destinationPath + $".{Guid.NewGuid():N}.tmp";

        try
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            long bytesWritten;
            await using (var sourceStream = new FileStream(encryptedFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true))
            await using (var destStream = new FileStream(tempDest, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                await _fileReader.ReadAndDecryptAsync(sourceStream, destStream, password, progress, cancellationToken).ConfigureAwait(false);
                bytesWritten = destStream.Length;
            }

            // Atomic promotion after complete authentication
            File.Move(tempDest, destinationPath, overwrite: true);
            return PortableDecryptResult.Success(destinationPath, bytesWritten);
        }
        catch (CryptographicException ex)
        {
            TryDeleteFile(tempDest);
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.AuthenticationFailed, $"Authentication failed: {ex.Message}"));
        }
        catch (InvalidDataException ex)
        {
            TryDeleteFile(tempDest);
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.FormatInvalid, $"Format error: {ex.Message}"));
        }
        catch (Exception ex)
        {
            TryDeleteFile(tempDest);
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.InternalFailure, $"Decryption failed: {ex.Message}"));
        }
    }

    public async Task<PortableDecryptResult> DecryptFolderAsync(
        string protectedFolderPath,
        PasswordSecret password,
        string destinationFolderPath,
        IProgress<FolderProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedFolderPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolderPath);
        ArgumentNullException.ThrowIfNull(password);

        if (!Directory.Exists(protectedFolderPath))
        {
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.PathRejected, $"Protected folder not found: '{protectedFolderPath}'."));
        }

        try
        {
            string manifestPath = Path.Combine(protectedFolderPath, "manifest.glkm");
            if (File.Exists(manifestPath))
            {
                await _folderEngine.DecryptFolderAsync(protectedFolderPath, destinationFolderPath, password, progress, cancellationToken).ConfigureAwait(false);
                return PortableDecryptResult.Success(destinationFolderPath, 0);
            }
            else
            {
                // Decrypt in-place protected folder
                long bytesDecrypted = await DecryptInPlaceFolderAsync(protectedFolderPath, destinationFolderPath, password, progress, cancellationToken).ConfigureAwait(false);
                return PortableDecryptResult.Success(destinationFolderPath, bytesDecrypted);
            }
        }
        catch (CryptographicException ex)
        {
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.AuthenticationFailed, $"Folder authentication failed: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return PortableDecryptResult.Failure(
                OperationError.Create(OperationErrorCode.InternalFailure, $"Folder extraction failed: {ex.Message}"));
        }
    }

    public async Task<PortableVerificationResult> VerifyFileIntegrityAsync(
        string encryptedFilePath,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedFilePath);
        ArgumentNullException.ThrowIfNull(password);

        if (!File.Exists(encryptedFilePath))
        {
            return PortableVerificationResult.Failure(
                OperationError.Create(OperationErrorCode.PathRejected, $"File not found: '{encryptedFilePath}'."));
        }

        try
        {
            // Read to counting null stream to verify AEAD authentication and record exact plaintext length
            await using var sourceStream = new FileStream(encryptedFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            await using var countingStream = new CountingNullStream();

            await _fileReader.ReadAndDecryptAsync(sourceStream, countingStream, password, null, cancellationToken).ConfigureAwait(false);

            long totalBytes = countingStream.BytesWritten;
            ulong chunkCount = (ulong)Math.Ceiling((double)totalBytes / GlkConstants.DefaultChunkSize);
            return PortableVerificationResult.Success(chunkCount == 0 ? 1 : chunkCount, totalBytes);
        }
        catch (CryptographicException ex)
        {
            return PortableVerificationResult.Failure(
                OperationError.Create(OperationErrorCode.AuthenticationFailed, $"Verification failed: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return PortableVerificationResult.Failure(
                OperationError.Create(OperationErrorCode.FormatInvalid, $"Integrity check failed: {ex.Message}"));
        }
    }

    private async Task<long> DecryptInPlaceFolderAsync(
        string protectedFolderPath,
        string destinationFolderPath,
        PasswordSecret password,
        IProgress<FolderProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        string fullSource = Path.GetFullPath(protectedFolderPath);
        string fullDest = Path.GetFullPath(destinationFolderPath);
        Directory.CreateDirectory(fullDest);

        var glkFiles = Directory.GetFiles(fullSource, "*.glk", SearchOption.AllDirectories);
        var targetFiles = new System.Collections.Generic.List<(string GlkPath, string RelativePlain)>();

        foreach (var file in glkFiles)
        {
            string fileName = Path.GetFileName(file);
            if (fileName.Equals(".glkdoor", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string relGlk = Path.GetRelativePath(fullSource, file);
            string relPlain = relGlk[..^4]; // remove .glk
            targetFiles.Add((file, relPlain));
        }

        int totalItems = targetFiles.Count;
        int completed = 0;
        long totalBytesWritten = 0;

        foreach (var (glkPath, relPlain) in targetFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string targetPlainPath = Path.Combine(fullDest, relPlain);
            string? dir = Path.GetDirectoryName(targetPlainPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempFile = targetPlainPath + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var src = File.OpenRead(glkPath))
                await using (var dst = File.Create(tempFile))
                {
                    await _fileReader.ReadAndDecryptAsync(src, dst, password, cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                File.Move(tempFile, targetPlainPath, overwrite: true);
                var fi = new FileInfo(targetPlainPath);
                totalBytesWritten += fi.Length;
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
            }

            completed++;
            progress?.Report(new FolderProgressInfo(relPlain, completed, totalItems, totalBytesWritten, totalBytesWritten));
        }

        return totalBytesWritten;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private sealed class CountingNullStream : Stream
    {
        public long BytesWritten { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => BytesWritten;
        public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => BytesWritten += count;
        public override void Write(ReadOnlySpan<byte> buffer) => BytesWritten += buffer.Length;
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            BytesWritten += buffer.Length;
            return ValueTask.CompletedTask;
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            BytesWritten += count;
            return Task.CompletedTask;
        }
    }
}
