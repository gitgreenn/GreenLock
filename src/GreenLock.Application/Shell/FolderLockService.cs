using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage;

namespace GreenLock.Application.Shell;

/// <summary>
/// Provides simple, in-place folder encryption and decryption.
/// 1. Folder is NEVER renamed.
/// 2. NO .exe or launcher files are created in the folder.
/// 3. All files inside the folder are encrypted in-place as .glk files with real filenames.
/// 4. Double-clicking any .glk file prompts for its password, opens in default application, and auto re-encrypts on close.
/// 5. Right-clicking the folder allows encrypting all files or decrypting all files back to plaintext.
/// </summary>
public sealed class FolderLockService
{
    public const string FolderLockClsid = "{87654321-GL01-4960-9876-000000000001}";
    public const string FolderLockExtension = "." + FolderLockClsid;
    public const string DoorLockFileName = ".glkdoor";
    public const string UnlockLauncherFileName = "🔒 Unlock Folder.exe";
    private const string DoorMagicHeader = "GREENLOCK_DOOR_V1";

    private readonly GlkFileWriter _writer;
    private readonly GlkFileReader _reader;

    public FolderLockService(GlkFileWriter? writer = null, GlkFileReader? reader = null)
    {
        _writer = writer ?? new GlkFileWriter();
        _reader = reader ?? new GlkFileReader();
    }

    /// <summary>
    /// Checks whether a folder is encrypted (contains .glk files or .glkdoor).
    /// </summary>
    public static bool IsLockedFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string cleanPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(cleanPath))
        {
            return false;
        }

        if (File.Exists(Path.Combine(cleanPath, DoorLockFileName)) ||
            File.Exists(Path.Combine(cleanPath, "manifest.glkm")))
        {
            return true;
        }

        return Directory.EnumerateFiles(cleanPath, "*.glk", SearchOption.AllDirectories).Any();
    }

    /// <summary>
    /// Checks whether a folder contains any unencrypted (plaintext) files that can be encrypted.
    /// </summary>
    public static bool HasPlaintextFiles(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return false;
        }

        string cleanPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Directory.EnumerateFiles(cleanPath, "*", SearchOption.AllDirectories)
            .Any(f =>
            {
                string name = Path.GetFileName(f);
                return !name.Equals(DoorLockFileName, StringComparison.OrdinalIgnoreCase) &&
                       !name.Equals(UnlockLauncherFileName, StringComparison.OrdinalIgnoreCase) &&
                       !name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) &&
                       !name.EndsWith(".glk", StringComparison.OrdinalIgnoreCase) &&
                       !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
            });
    }

    /// <summary>
    /// Encrypts all plaintext files inside the folder in-place to .glk.
    /// The folder itself is NEVER renamed. NO .exe or extra launcher files are created.
    /// </summary>
    public async Task<string> LockFolderAsync(
        string folderPath,
        PasswordSecret password,
        bool encryptIndividualFiles = true,
        KdfParameters? kdfParams = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        ArgumentNullException.ThrowIfNull(password);

        string cleanPath = Path.GetFullPath(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        // If previously renamed with a legacy GUID extension, restore its clean name
        const string legacyClsid = ".{87654321-GL01-4960-9876-000000000001}";
        if (cleanPath.EndsWith(legacyClsid, StringComparison.OrdinalIgnoreCase))
        {
            string restored = cleanPath[..^legacyClsid.Length];
            try
            {
                File.SetAttributes(cleanPath, FileAttributes.Directory);
                Directory.Move(cleanPath, restored);
                cleanPath = restored;
            }
            catch { }
        }

        if (!Directory.Exists(cleanPath))
        {
            throw new DirectoryNotFoundException($"Folder not found: {cleanPath}");
        }

        // Clean up any old launcher or desktop.ini if left over from previous attempts
        CleanOldArtifacts(cleanPath);

        // 1. Recursively encrypt any plaintext files
        var completedEncryptions = new System.Collections.Generic.List<string>();
        if (encryptIndividualFiles)
        {
            try
            {
                var files = Directory.GetFiles(cleanPath, "*", SearchOption.AllDirectories);
                foreach (string file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string fileName = Path.GetFileName(file);
                    if (fileName.Equals(DoorLockFileName, StringComparison.OrdinalIgnoreCase) ||
                        fileName.Equals(UnlockLauncherFileName, StringComparison.OrdinalIgnoreCase) ||
                        fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                        fileName.Equals("manifest.glkm", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith(".glk", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    {
                        continue; // Skip door, already-encrypted files, and temp files
                    }

                    progress?.Report($"Encrypting: {fileName}");

                    string destGlk = file + ".glk";
                    string tempDest = destGlk + ".tmp";

                    try
                    {
                        await using (var src = File.OpenRead(file))
                        await using (var dst = File.Create(tempDest))
                        {
                            await _writer.WriteAsync(src, dst, password, kdfParams, cancellationToken: cancellationToken).ConfigureAwait(false);
                        }

                        File.Move(tempDest, destGlk, overwrite: true);
                        SecureWipeService.WipeFile(file);
                        completedEncryptions.Add(destGlk);

                        // Ensure file has normal, visible attributes
                        try { File.SetAttributes(destGlk, FileAttributes.Normal); } catch { }
                    }
                    catch
                    {
                        if (File.Exists(tempDest))
                        {
                            try { File.Delete(tempDest); } catch { }
                        }
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                // Roll back any encrypted files to prevent half-encrypted corrupted folder state
                foreach (var glkPath in completedEncryptions)
                {
                    string restoredPlain = glkPath[..^4];
                    try
                    {
                        if (File.Exists(glkPath))
                        {
                            using (var src = File.OpenRead(glkPath))
                            using (var dst = File.Create(restoredPlain))
                            {
                                _reader.ReadAndDecryptAsync(src, dst, password).GetAwaiter().GetResult();
                            }
                            File.Delete(glkPath);
                        }
                    }
                    catch
                    {
                        // Best effort rollback
                    }
                }
                throw new InvalidOperationException($"Folder locking failed and was rolled back: {ex.Message}", ex);
            }
        }

        // 2. Write authentication token (.glkdoor) so master password can be verified
        string doorPath = Path.Combine(cleanPath, DoorLockFileName);
        string doorTemp = doorPath + ".tmp";
        string folderName = Path.GetFileName(cleanPath);
        string doorPayload = $"{DoorMagicHeader}|{folderName}|{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        byte[] payloadBytes = Encoding.UTF8.GetBytes(doorPayload);

        try
        {
            using (var src = new MemoryStream(payloadBytes))
            await using (var dst = File.Create(doorTemp))
            {
                await _writer.WriteAsync(src, dst, password, kdfParams, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            File.Move(doorTemp, doorPath, overwrite: true);

            try
            {
                File.SetAttributes(doorPath, FileAttributes.Hidden);
            }
            catch { }
        }
        catch
        {
            if (File.Exists(doorTemp))
            {
                try { File.Delete(doorTemp); } catch { }
            }
            throw;
        }

        ApplyLockFolderIcon(cleanPath);
        ShellIntegrationService.NotifyShell();
        progress?.Report("All files encrypted successfully.");
        return cleanPath;
    }

    /// <summary>
    /// Decrypts all .glk files in the folder back to their original plaintext names.
    /// </summary>
    public async Task<string> DecryptAllFilesAsync(
        string folderPath,
        PasswordSecret password,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        ArgumentNullException.ThrowIfNull(password);

        string cleanPath = Path.GetFullPath(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!Directory.Exists(cleanPath))
        {
            throw new DirectoryNotFoundException($"Folder not found: {cleanPath}");
        }

        // 0. If legacy/repository protected folder format (manifest.glkm + objects/) exists, restore it first
        string manifestPath = Path.Combine(cleanPath, "manifest.glkm");
        if (File.Exists(manifestPath))
        {
            progress?.Report("Restoring protected folder repository...");
            var engine = new ProtectedFolderEngine();
            string tempRestorationDir = Path.Combine(Path.GetTempPath(), "GL_Restore_" + Guid.NewGuid().ToString("N"));
            try
            {
                await engine.DecryptFolderAsync(cleanPath, tempRestorationDir, password, cancellationToken: cancellationToken).ConfigureAwait(false);

                // Delete manifest.glkm and objects directory
                try { File.Delete(manifestPath); } catch { }
                string objectsDir = Path.Combine(cleanPath, "objects");
                if (Directory.Exists(objectsDir))
                {
                    try { Directory.Delete(objectsDir, recursive: true); } catch { }
                }

                // Copy restored directories and files into cleanPath
                foreach (string dir in Directory.GetDirectories(tempRestorationDir, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(tempRestorationDir, dir);
                    Directory.CreateDirectory(Path.Combine(cleanPath, rel));
                }

                foreach (string file in Directory.GetFiles(tempRestorationDir, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(tempRestorationDir, file);
                    string target = Path.Combine(cleanPath, rel);
                    string? parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }
                    File.Move(file, target, overwrite: true);
                }
            }
            finally
            {
                if (Directory.Exists(tempRestorationDir))
                {
                    try { Directory.Delete(tempRestorationDir, recursive: true); } catch { }
                }
            }
        }

        // 1. Verify password against .glkdoor if present
        string doorPath = Path.Combine(cleanPath, DoorLockFileName);
        if (File.Exists(doorPath))
        {
            try
            {
                using var ms = new MemoryStream();
                await using (var fs = File.OpenRead(doorPath))
                {
                    await _reader.ReadAndDecryptAsync(fs, ms, password, cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                string payload = Encoding.UTF8.GetString(ms.ToArray());
                if (!payload.StartsWith(DoorMagicHeader, StringComparison.Ordinal))
                {
                    throw new CryptographicException("Authentication failed: invalid door header.");
                }
            }
            catch (Exception ex) when (ex is not CryptographicException)
            {
                throw new CryptographicException("Authentication failed: incorrect password.", ex);
            }
        }

        // 2. Recursively decrypt all .glk files back to plaintext
        var files = Directory.GetFiles(cleanPath, "*.glk", SearchOption.AllDirectories);
        var completedDecryptions = new System.Collections.Generic.List<string>();

        try
        {
            foreach (string glkFile in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string fileName = Path.GetFileName(glkFile);
                if (fileName.Equals(DoorLockFileName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string restoredPath = glkFile[..^4]; // remove .glk
                string tempRestored = restoredPath + ".tmp";

                progress?.Report($"Decrypting: {Path.GetFileName(restoredPath)}");

                try
                {
                    await using (var src = File.OpenRead(glkFile))
                    await using (var dst = File.Create(tempRestored))
                    {
                        await _reader.ReadAndDecryptAsync(src, dst, password, cancellationToken: cancellationToken).ConfigureAwait(false);
                    }

                    File.Move(tempRestored, restoredPath, overwrite: true);
                    File.Delete(glkFile);
                    completedDecryptions.Add(restoredPath);
                }
                catch
                {
                    if (File.Exists(tempRestored))
                    {
                        try { File.Delete(tempRestored); } catch { }
                    }
                    throw;
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Folder decryption halted: {ex.Message} ({completedDecryptions.Count} files restored).", ex);
        }

        // 3. Clean up door file and any old artifacts
        if (File.Exists(doorPath))
        {
            try { File.Delete(doorPath); } catch { }
        }

        RemoveLockFolderIcon(cleanPath);
        CleanOldArtifacts(cleanPath);

        ShellIntegrationService.NotifyShell();
        progress?.Report("All files decrypted successfully.");
        return cleanPath;
    }

    /// <summary>
    /// Legacy unlock method that maps to DecryptAllFilesAsync.
    /// </summary>
    public Task<string> UnlockFolderAsync(
        string folderPath,
        PasswordSecret password,
        CancellationToken cancellationToken = default)
    {
        return DecryptAllFilesAsync(folderPath, password, cancellationToken: cancellationToken);
    }

    public static void ApplyLockFolderIcon(string folderPath)
    {
        try
        {
            string iniPath = Path.Combine(folderPath, "desktop.ini");
            string sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string imageresPath = Path.Combine(sysRoot, "System32", "imageres.dll");

            // imageres.dll,-59 is the standard Windows security padlock icon
            string iniContent =
                "[.ShellClassInfo]" + Environment.NewLine +
                $"IconResource={imageresPath},-59" + Environment.NewLine +
                $"IconFile={imageresPath}" + Environment.NewLine +
                "IconIndex=-59" + Environment.NewLine +
                "[ViewState]" + Environment.NewLine +
                "FolderType=Generic" + Environment.NewLine;

            if (File.Exists(iniPath))
            {
                File.SetAttributes(iniPath, FileAttributes.Normal);
            }
            File.WriteAllText(iniPath, iniContent, Encoding.Unicode);
            File.SetAttributes(iniPath, FileAttributes.Hidden | FileAttributes.System);

            // In Windows, setting ReadOnly on a folder instructs Explorer to parse its desktop.ini
            var dirInfo = new DirectoryInfo(folderPath);
            dirInfo.Attributes |= FileAttributes.ReadOnly;
        }
        catch { }
    }

    public static void RemoveLockFolderIcon(string folderPath)
    {
        try
        {
            string iniPath = Path.Combine(folderPath, "desktop.ini");
            if (File.Exists(iniPath))
            {
                File.SetAttributes(iniPath, FileAttributes.Normal);
                File.Delete(iniPath);
            }

            var dirInfo = new DirectoryInfo(folderPath);
            dirInfo.Attributes &= ~FileAttributes.ReadOnly;
        }
        catch { }
    }

    private static void CleanOldArtifacts(string folderPath)
    {
        try
        {
            string oldLauncher = Path.Combine(folderPath, UnlockLauncherFileName);
            if (File.Exists(oldLauncher))
            {
                File.Delete(oldLauncher);
            }

            string oldIni = Path.Combine(folderPath, "desktop.ini");
            if (File.Exists(oldIni))
            {
                File.SetAttributes(oldIni, FileAttributes.Normal);
                File.Delete(oldIni);
            }
        }
        catch { }
    }
}
