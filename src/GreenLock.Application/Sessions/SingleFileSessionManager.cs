using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Application.Monitoring;
using GreenLock.Core.Results;
using GreenLock.Core.Secrets;
using GreenLock.Format;

namespace GreenLock.Application.Sessions;

/// <summary>
/// Represents an active edit session for a single .glk file.
/// </summary>
public sealed class SingleFileSession : IDisposable
{
    public Guid SessionId { get; }
    public string OriginalGlkPath { get; }
    public string WorkingFilePath { get; }
    public string WorkspaceDirectory { get; }
    public PasswordSecret Password { get; }
    public long BaselineLength { get; }
    public DateTime BaselineLastWriteTimeUtc { get; }
    public byte[] BaselineHash { get; }
    private bool _disposed;

    public SingleFileSession(
        Guid sessionId,
        string originalGlkPath,
        string workingFilePath,
        string workspaceDirectory,
        PasswordSecret password,
        long baselineLength,
        DateTime baselineLastWriteTimeUtc,
        byte[] baselineHash)
    {
        SessionId = sessionId;
        OriginalGlkPath = originalGlkPath;
        WorkingFilePath = workingFilePath;
        WorkspaceDirectory = workspaceDirectory;
        Password = password;
        BaselineLength = baselineLength;
        BaselineLastWriteTimeUtc = baselineLastWriteTimeUtc;
        BaselineHash = baselineHash;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Password.Dispose();
        }
    }
}

/// <summary>
/// Manages transparent read/write edit sessions for individual .glk files.
/// Decrypts to an isolated workspace, monitors open handles, and automatically re-encrypts on save/close.
/// </summary>
public sealed class SingleFileSessionManager : IDisposable
{
    private readonly GlkFileReader _fileReader;
    private readonly GlkFileWriter _fileWriter;
    private readonly IFileUseMonitor _fileUseMonitor;

    public SingleFileSessionManager(
        GlkFileReader? fileReader = null,
        GlkFileWriter? fileWriter = null,
        IFileUseMonitor? fileUseMonitor = null)
    {
        _fileReader = fileReader ?? new GlkFileReader();
        _fileWriter = fileWriter ?? new GlkFileWriter();
        _fileUseMonitor = fileUseMonitor ?? new WindowsRestartManagerFileUseMonitor();
    }

    public async Task<SingleFileSession> OpenAsync(
        string encryptedGlkPath,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedGlkPath);
        ArgumentNullException.ThrowIfNull(password);

        string fullGlkPath = Path.GetFullPath(encryptedGlkPath);
        if (!File.Exists(fullGlkPath))
        {
            throw new FileNotFoundException($"Encrypted file not found: '{fullGlkPath}'.", fullGlkPath);
        }

        string originalName = Path.GetFileName(fullGlkPath);
        if (originalName.EndsWith(".glk", StringComparison.OrdinalIgnoreCase))
        {
            originalName = originalName[..^4];
        }

        Guid sessionId = Guid.NewGuid();
        string workspaceDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GreenLock",
            "Workspaces",
            sessionId.ToString("N"));

        Directory.CreateDirectory(workspaceDir);
        string workingFilePath = Path.Combine(workspaceDir, originalName);
        string tempDecryptPath = workingFilePath + ".tmp";

        try
        {
            await using (var srcStream = File.OpenRead(fullGlkPath))
            await using (var dstStream = File.Create(tempDecryptPath))
            {
                await _fileReader.ReadAndDecryptAsync(srcStream, dstStream, password, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempDecryptPath, workingFilePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempDecryptPath))
            {
                try { File.Delete(tempDecryptPath); } catch { }
            }
            if (Directory.Exists(workspaceDir))
            {
                try { Directory.Delete(workspaceDir, recursive: true); } catch { }
            }
            throw;
        }

        var fi = new FileInfo(workingFilePath);
        byte[] hash = ComputeFileHash(workingFilePath);
        var sessionPassword = PasswordSecret.FromUtf8Bytes(password.AsSpan().ToArray(), takeOwnership: true);

        return new SingleFileSession(
            sessionId,
            fullGlkPath,
            workingFilePath,
            workspaceDir,
            sessionPassword,
            fi.Length,
            fi.LastWriteTimeUtc,
            hash);
    }

    public bool HasBeenModified(SingleFileSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!File.Exists(session.WorkingFilePath))
        {
            return true;
        }

        var fi = new FileInfo(session.WorkingFilePath);
        if (fi.Length != session.BaselineLength || fi.LastWriteTimeUtc != session.BaselineLastWriteTimeUtc)
        {
            return true;
        }

        byte[] currentHash = ComputeFileHash(session.WorkingFilePath);
        return !CryptographicOperations.FixedTimeEquals(currentHash, session.BaselineHash);
    }

    public async Task<bool> CommitAsync(SingleFileSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        bool modified = HasBeenModified(session);

        if (modified && File.Exists(session.WorkingFilePath))
        {
            string tempGlk = session.OriginalGlkPath + $".{Guid.NewGuid():N}.tmp";
            try
            {
                await using (var src = File.OpenRead(session.WorkingFilePath))
                await using (var dst = File.Create(tempGlk))
                {
                    await _fileWriter.WriteAsync(src, dst, session.Password, cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                File.Move(tempGlk, session.OriginalGlkPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempGlk))
                {
                    try { File.Delete(tempGlk); } catch { }
                }
                throw;
            }
        }

        CleanupWorkspace(session);
        return modified;
    }

    public void Discard(SingleFileSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        CleanupWorkspace(session);
    }

    public async Task<bool> IsFileLockedAsync(SingleFileSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!File.Exists(session.WorkingFilePath))
        {
            return false;
        }

        var locks = await _fileUseMonitor.CheckFileLocksAsync([session.WorkingFilePath], cancellationToken).ConfigureAwait(false);
        return locks.Count > 0;
    }

    private static void CleanupWorkspace(SingleFileSession session)
    {
        try
        {
            if (File.Exists(session.WorkingFilePath))
            {
                // Best effort zero-wipe before deletion
                try
                {
                    long len = new FileInfo(session.WorkingFilePath).Length;
                    if (len > 0 && len < 100 * 1024 * 1024) // Wipe files under 100 MiB
                    {
                        using var fs = new FileStream(session.WorkingFilePath, FileMode.Open, FileAccess.Write, FileShare.None);
                        byte[] zero = new byte[65536];
                        long remaining = len;
                        while (remaining > 0)
                        {
                            int toWrite = (int)Math.Min(remaining, zero.Length);
                            fs.Write(zero, 0, toWrite);
                            remaining -= toWrite;
                        }
                    }
                }
                catch { }

                File.Delete(session.WorkingFilePath);
            }

            if (Directory.Exists(session.WorkspaceDirectory))
            {
                Directory.Delete(session.WorkspaceDirectory, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private static byte[] ComputeFileHash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return sha.ComputeHash(stream);
    }

    public void Dispose()
    {
        // No unmanaged resources directly owned
    }
}
