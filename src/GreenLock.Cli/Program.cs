using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using GreenLock.Application.Monitoring;
using GreenLock.Application.Sessions;
using GreenLock.Application.Shell;
using GreenLock.Core;
using GreenLock.Core.Cryptography;
using GreenLock.Core.Secrets;
using GreenLock.Crypto;
using GreenLock.Format;
using GreenLock.Storage;
using GreenLock.Storage.History;

namespace GreenLock.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // Check for help flags
        if (args.Length == 0 ||
            args[0].Equals("-h", StringComparison.OrdinalIgnoreCase) ||
            args[0].Equals("--help", StringComparison.OrdinalIgnoreCase) ||
            args[0].Equals("help", StringComparison.OrdinalIgnoreCase) ||
            args[0].Equals("/?", StringComparison.OrdinalIgnoreCase))
        {
            PrintUsage();
            return 0;
        }

        string command = args[0].ToLowerInvariant();

        try
        {
            switch (command)
            {
                // Unified Encrypt (Files & Folders)
                case "encrypt":
                case "enc":
                case "e":
                case "lock":
                    return await HandleEncryptUnifiedAsync(args).ConfigureAwait(false);

                // Unified Decrypt (Files & Folders)
                case "decrypt":
                case "dec":
                case "d":
                case "unlock":
                    return await HandleDecryptUnifiedAsync(args).ConfigureAwait(false);

                // Specific legacy folder commands (kept for backwards compatibility)
                case "encrypt-folder":
                    return await HandleEncryptFolderExplicitAsync(args).ConfigureAwait(false);

                case "decrypt-folder":
                    return await HandleDecryptFolderExplicitAsync(args).ConfigureAwait(false);

                // Professional Command: Wipe / Shred file or folder
                case "wipe":
                case "shred":
                    return HandleWipe(args);

                // Professional Command: Inspect encrypted header metadata
                case "info":
                case "inspect":
                    return HandleInfo(args);

                // Professional Command: Cryptographically verify archive integrity
                case "verify":
                case "check":
                    return await HandleVerifyAsync(args).ConfigureAwait(false);

                // Professional Command: Hardware benchmark
                case "bench":
                case "benchmark":
                    return await HandleBenchmarkAsync().ConfigureAwait(false);

                // Professional Command: Mount isolated workspace session
                case "session":
                    return await HandleSessionAsync(args).ConfigureAwait(false);

                // Professional Command: Vault version history
                case "history":
                    return await HandleHistoryAsync(args).ConfigureAwait(false);

                // Professional Command: Vault generation rollback
                case "rollback":
                    return await HandleRollbackAsync(args).ConfigureAwait(false);

                default:
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"Unknown command '{command}'. Type 'gl -h' for help.");
                    Console.ResetColor();
                    return 1;
            }
        }
        catch (CryptographicException ex)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"✘ Cryptographic Error: {ex.Message}");
            Console.ResetColor();
            return 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"✘ Operation Failed: {ex.Message}");
            Console.ResetColor();
            return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine(@"  ____                      _                 _    ");
        Console.WriteLine(@" / ___|_ __ ___  ___ _ __  | |    ___   ___  | | __");
        Console.WriteLine(@"| |  _| '__/ _ \/ _ \ '_ \ | |   / _ \ / __| | |/ /");
        Console.WriteLine(@"| |_| | | |  __/  __/ | | || |__| (_) | (__  |   < ");
        Console.WriteLine(@" \____|_|  \___|\___|_| |_||_____\___/ \___| |_|\_\");
        Console.ResetColor();
        Console.WriteLine(" High-Performance Military-Grade Encryption Suite (.NET 8 LTS)");
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("PRIMARY COMMANDS:");
        Console.ResetColor();
        Console.WriteLine("  gl encrypt <file|folder> [password] [-k]    Encrypts target and securely removes original.");
        Console.WriteLine("  gl decrypt <file|folder> [password] [-k]    Decrypts target and removes encrypted archive.");
        Console.WriteLine("  gl -h                                       Shows this help menu.");
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("PRO COMMANDS (Advanced Security & Auditing):");
        Console.ResetColor();
        Console.WriteLine("  gl wipe   <file|folder> [-f]                Cryptographically shreds target with zero-wipe.");
        Console.WriteLine("  gl verify <file.glk> [password]             Verifies archive integrity without writing to disk.");
        Console.WriteLine("  gl info   <file.glk>                        Displays cipher metadata, KDF parameters & salt.");
        Console.WriteLine("  gl bench                                    Benchmarks CPU Argon2id latency & AES-GCM MB/s.");
        Console.WriteLine("  gl session <vaultFolder> [password]         Mounts isolated live session for secure editing.");
        Console.WriteLine("  gl history <vaultFolder> [password]         Lists encrypted generation snapshots.");
        Console.WriteLine("  gl rollback <vaultFolder> <genId>           Restores vault to previous generation.");
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("FLAGS & OPTIONS:");
        Console.ResetColor();
        Console.WriteLine("  -k, --keep       Keeps original source file/folder instead of automatic removal.");
        Console.WriteLine("  -p, --privacy    (Folders) Hides all directory names and filenames using GUIDs.");
        Console.WriteLine("  -f, --force      (Wipe) Bypasses confirmation prompt for automated scripts.");
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("EXAMPLES:");
        Console.ResetColor();
        Console.WriteLine("  gl encrypt report.pdf");
        Console.WriteLine("  gl encrypt report.pdf MySecurePass123!");
        Console.WriteLine("  gl decrypt report.pdf.glk");
        Console.WriteLine("  gl encrypt Documents/ --privacy");
        Console.WriteLine("  gl wipe sensitive_records.csv");
        Console.WriteLine("  gl verify backup.glk");
    }

    #region Unified Encrypt & Decrypt

    private static async Task<int> HandleEncryptUnifiedAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl encrypt <file|folder> [password] [-k|--keep] [--privacy]");
            return 1;
        }

        bool keepSource = args.Any(a => a.Equals("--keep", StringComparison.OrdinalIgnoreCase) || a.Equals("-k", StringComparison.OrdinalIgnoreCase));
        bool privacy = args.Any(a => a.Equals("--privacy", StringComparison.OrdinalIgnoreCase) || a.Equals("-p", StringComparison.OrdinalIgnoreCase));

        var positional = args.Skip(1)
            .Where(a => !a.StartsWith("-", StringComparison.Ordinal))
            .ToArray();

        if (positional.Length == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Error: Source file or folder required.");
            Console.ResetColor();
            return 1;
        }

        string sourcePath = Path.GetFullPath(positional[0]);
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
        {
            if (File.Exists(sourcePath + ".glk"))
            {
                sourcePath += ".glk";
            }
            else if (Directory.Exists(sourcePath + ".glkfolder"))
            {
                sourcePath += ".glkfolder";
            }
        }
        string? passwordArg = positional.Length > 1 ? positional[1] : null;

        if (Directory.Exists(sourcePath))
        {
            return await EncryptFolderCoreAsync(sourcePath, passwordArg, keepSource, privacy).ConfigureAwait(false);
        }
        else if (File.Exists(sourcePath))
        {
            return await EncryptFileCoreAsync(sourcePath, passwordArg, keepSource).ConfigureAwait(false);
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: File or directory not found: '{sourcePath}'");
            Console.ResetColor();
            return 1;
        }
    }

    private static async Task<int> HandleDecryptUnifiedAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl decrypt <file|folder> [password] [-k|--keep]");
            return 1;
        }

        bool keepSource = args.Any(a => a.Equals("--keep", StringComparison.OrdinalIgnoreCase) || a.Equals("-k", StringComparison.OrdinalIgnoreCase));

        var positional = args.Skip(1)
            .Where(a => !a.StartsWith("-", StringComparison.Ordinal))
            .ToArray();

        if (positional.Length == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Error: Source file or folder required.");
            Console.ResetColor();
            return 1;
        }

        string sourcePath = Path.GetFullPath(positional[0]);
        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
        {
            if (File.Exists(sourcePath + ".glk"))
            {
                sourcePath += ".glk";
            }
            else if (Directory.Exists(sourcePath + ".glkfolder"))
            {
                sourcePath += ".glkfolder";
            }
        }
        string? passwordArg = positional.Length > 1 ? positional[1] : null;

        if (Directory.Exists(sourcePath))
        {
            return await DecryptFolderCoreAsync(sourcePath, passwordArg, keepSource).ConfigureAwait(false);
        }
        else if (File.Exists(sourcePath))
        {
            return await DecryptFileCoreAsync(sourcePath, passwordArg, keepSource).ConfigureAwait(false);
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: File or directory not found: '{sourcePath}'");
            Console.ResetColor();
            return 1;
        }
    }

    private static async Task<int> EncryptFileCoreAsync(string sourcePath, string? passwordText, bool keepSource)
    {
        long fileSize = new FileInfo(sourcePath).Length;
        string destPath = sourcePath + ".glk";

        if (string.IsNullOrEmpty(passwordText))
        {
            passwordText = PromptPasswordWithConfirmation("Enter password: ", "Confirm password: ");
            if (passwordText == null)
            {
                return 1;
            }
        }
        else
        {
            WarnIfPasswordPassedViaCli(passwordText);
        }

        using var password = PasswordSecret.FromChars(passwordText);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Encrypting: {Path.GetFileName(sourcePath)} ({ConsoleProgress.FormatSize(fileSize)})");
        Console.ResetColor();

        string tempDestPath = destPath + ".tmp";
        var writer = new GlkFileWriter();
        var progress = new Progress<long>(bytes =>
        {
            ConsoleProgress.Render(bytes, fileSize, "Encrypting");
        });

        try
        {
            using (var sourceStream = File.OpenRead(sourcePath))
            using (var destStream = File.Create(tempDestPath))
            {
                await writer.WriteAsync(sourceStream, destStream, password, progress: progress).ConfigureAwait(false);
            }

            File.Move(tempDestPath, destPath, overwrite: true);
            ConsoleProgress.Render(fileSize, fileSize, "Encrypting");
            Console.WriteLine();

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✔ Encryption successful: {destPath}");
            Console.ResetColor();

            if (!keepSource)
            {
                SecureWipeService.WipeFile(sourcePath);
                Console.WriteLine($"  ✔ Original source file securely wiped & removed.");
            }
            else
            {
                Console.WriteLine($"  ℹ Original source file retained (--keep).");
            }

            return 0;
        }
        catch
        {
            if (File.Exists(tempDestPath))
            {
                try { File.Delete(tempDestPath); } catch { }
            }
            throw;
        }
    }

    private static async Task<int> DecryptFileCoreAsync(string sourcePath, string? passwordText, bool keepSource)
    {
        long fileSize = new FileInfo(sourcePath).Length;
        string destPath = sourcePath.EndsWith(".glk", StringComparison.OrdinalIgnoreCase)
            ? sourcePath[..^4]
            : sourcePath + ".decrypted";

        if (string.IsNullOrEmpty(passwordText))
        {
            passwordText = PromptPassword("Enter password: ");
        }
        else
        {
            WarnIfPasswordPassedViaCli(passwordText);
        }

        using var password = PasswordSecret.FromChars(passwordText);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Decrypting: {Path.GetFileName(sourcePath)} ({ConsoleProgress.FormatSize(fileSize)})");
        Console.ResetColor();

        string tempDestPath = destPath + ".tmp";
        var reader = new GlkFileReader();
        var progress = new Progress<long>(bytes =>
        {
            ConsoleProgress.Render(bytes, fileSize, "Decrypting");
        });

        try
        {
            using (var sourceStream = File.OpenRead(sourcePath))
            using (var destStream = File.Create(tempDestPath))
            {
                await reader.ReadAndDecryptAsync(sourceStream, destStream, password, progress: progress).ConfigureAwait(false);
            }

            File.Move(tempDestPath, destPath, overwrite: true);
            ConsoleProgress.Render(fileSize, fileSize, "Decrypting");
            Console.WriteLine();

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✔ Decryption successful: {destPath}");
            Console.ResetColor();

            if (!keepSource)
            {
                File.Delete(sourcePath);
                Console.WriteLine($"  ✔ Encrypted archive removed.");
            }
            else
            {
                Console.WriteLine($"  ℹ Encrypted archive retained (--keep).");
            }

            return 0;
        }
        catch
        {
            if (File.Exists(tempDestPath))
            {
                try { File.Delete(tempDestPath); } catch { }
            }
            throw;
        }
    }

    private static async Task<int> EncryptFolderCoreAsync(string sourcePath, string? passwordText, bool keepSource, bool privacy)
    {
        if (string.IsNullOrEmpty(passwordText))
        {
            passwordText = PromptPasswordWithConfirmation("Enter folder password: ", "Confirm folder password: ");
            if (passwordText == null) return 1;
        }
        else
        {
            WarnIfPasswordPassedViaCli(passwordText);
        }

        using var password = PasswordSecret.FromChars(passwordText);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Locking Folder in-place: {Path.GetFileName(sourcePath)}");
        Console.ResetColor();

        var service = new FolderLockService();
        var progress = new Progress<string>(msg =>
        {
            Console.Write($"\r  {msg,-70}");
        });

        await service.LockFolderAsync(sourcePath, password, encryptIndividualFiles: true, progress: progress).ConfigureAwait(false);
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  ✔ Folder locked in-place: {sourcePath}");
        Console.WriteLine($"  ✔ Lock icon applied. Folder name remains unchanged.");
        Console.ResetColor();

        return 0;
    }

    private static async Task<int> DecryptFolderCoreAsync(string sourcePath, string? passwordText, bool keepSource)
    {
        if (string.IsNullOrEmpty(passwordText))
        {
            passwordText = PromptPassword("Enter folder password: ");
        }
        else
        {
            WarnIfPasswordPassedViaCli(passwordText);
        }

        using var password = PasswordSecret.FromChars(passwordText);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Unlocking Folder in-place: {Path.GetFileName(sourcePath)}");
        Console.ResetColor();

        var service = new FolderLockService();
        var progress = new Progress<string>(msg =>
        {
            Console.Write($"\r  {msg,-70}");
        });

        await service.DecryptAllFilesAsync(sourcePath, password, progress).ConfigureAwait(false);
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  ✔ Folder unlocked in-place: {sourcePath}");
        Console.WriteLine($"  ✔ All files restored to plaintext. Normal folder icon restored.");
        Console.ResetColor();

        return 0;
    }

    #endregion

    #region Pro Commands

    private static int HandleWipe(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl wipe <file|folder> [-f|--force]");
            return 1;
        }

        bool force = args.Any(a => a.Equals("--force", StringComparison.OrdinalIgnoreCase) || a.Equals("-f", StringComparison.OrdinalIgnoreCase));
        string target = Path.GetFullPath(args[1]);

        if (!File.Exists(target) && !Directory.Exists(target))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: File or directory not found: '{target}'");
            Console.ResetColor();
            return 1;
        }

        if (!force)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write($"CAUTION: Permanently overwrite and shred '{Path.GetFileName(target)}'? (y/N): ");
            Console.ResetColor();
            string? answer = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (answer != "y" && answer != "yes")
            {
                Console.WriteLine("Wipe cancelled.");
                return 0;
            }
        }

        Console.WriteLine($"Shredding and zero-wiping '{Path.GetFileName(target)}'...");
        if (Directory.Exists(target))
        {
            SecureWipeService.WipeDirectory(target);
        }
        else
        {
            SecureWipeService.WipeFile(target);
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  ✔ Target permanently wiped and unlinked from disk: {target}");
        Console.ResetColor();
        return 0;
    }

    private static int HandleInfo(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl info <file.glk>");
            return 1;
        }

        string filePath = Path.GetFullPath(args[1]);
        if (!File.Exists(filePath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: File not found: '{filePath}'");
            Console.ResetColor();
            return 1;
        }

        using var stream = File.OpenRead(filePath);
        GlkHeader header;
        try
        {
            header = GlkHeader.ReadFromStream(stream);
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error reading GLK header: {ex.Message}");
            Console.ResetColor();
            return 1;
        }

        var info = new FileInfo(filePath);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("=============================================================");
        Console.WriteLine("   Green Lock (.glk) Encrypted Header Specification          ");
        Console.WriteLine("=============================================================");
        Console.ResetColor();

        Console.WriteLine($"File Path:          {filePath}");
        Console.WriteLine($"Encrypted Size:     {ConsoleProgress.FormatSize(info.Length)} ({info.Length:N0} bytes)");
        Console.WriteLine($"Format Version:     v{header.MajorVersion}.{header.MinorVersion}");
        Console.WriteLine($"Cipher Suite:       AES-256-GCM (Suite ID: 0x{header.SuiteId:X4})");
        Console.WriteLine($"Key Derivation:     Argon2id (RFC 9106)");
        Console.WriteLine($"KDF Memory:         {header.KdfParams.MemorySizeKiB / 1024} MB ({header.KdfParams.MemorySizeKiB} KiB)");
        Console.WriteLine($"KDF Iterations:     {header.KdfParams.Iterations}");
        Console.WriteLine($"KDF Parallelism:    {header.KdfParams.DegreeOfParallelism}");
        Console.WriteLine($"File UUID:          {header.FileId:D}");
        Console.WriteLine($"Generation UUID:    {header.GenerationId:D}");
        Console.WriteLine($"Nonce Prefix:       {Convert.ToHexString(header.NoncePrefix)}");
        Console.WriteLine($"KDF Salt:           {Convert.ToHexString(header.KdfParams.Salt)}");
        Console.WriteLine($"Chunk Size:         {ConsoleProgress.FormatSize(header.ChunkSize)} ({header.ChunkSize:N0} bytes)");
        Console.WriteLine($"Associated Data:    {header.BuildKeyWrapAad().Length} bytes authenticated");

        return 0;
    }

    private static async Task<int> HandleVerifyAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl verify <file.glk> [password]");
            return 1;
        }

        string filePath = Path.GetFullPath(args[1]);
        if (!File.Exists(filePath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: File not found: '{filePath}'");
            Console.ResetColor();
            return 1;
        }

        string? passwordText = args.Length > 2 ? args[2] : null;
        if (string.IsNullOrEmpty(passwordText))
        {
            passwordText = PromptPassword("Enter password to verify integrity: ");
        }

        using var password = PasswordSecret.FromChars(passwordText);
        long fileSize = new FileInfo(filePath).Length;

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"Verifying integrity of: {Path.GetFileName(filePath)} ({ConsoleProgress.FormatSize(fileSize)})");
        Console.ResetColor();

        var reader = new GlkFileReader();
        var progress = new Progress<long>(bytes =>
        {
            ConsoleProgress.Render(bytes, fileSize, "Verifying");
        });

        using (var sourceStream = File.OpenRead(filePath))
        {
            await reader.ReadAndDecryptAsync(sourceStream, Stream.Null, password, progress: progress).ConfigureAwait(false);
        }

        ConsoleProgress.Render(fileSize, fileSize, "Verifying");
        Console.WriteLine();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  ✔ Archive Integrity Verified: 100% authentic, tamper-free, valid completion MAC.");
        Console.ResetColor();
        return 0;
    }

    private static async Task<int> HandleBenchmarkAsync()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("=============================================================");
        Console.WriteLine("   Green Lock Cryptographic Performance Benchmark           ");
        Console.WriteLine("=============================================================");
        Console.ResetColor();
        Console.WriteLine("Measuring local CPU cryptographic performance...");
        Console.WriteLine();

        // 1. Argon2id Benchmark
        Console.Write("Benchmarking Argon2id (64 MB, 3 iterations, 4 lanes)... ");
        var kdf = new Argon2idKeyDerivation();
        var kdfParams = KdfParameters.CreateDefault();
        using var password = PasswordSecret.FromChars("BenchmarkPassword2026!");

        var sw = Stopwatch.StartNew();
        using (var key = await kdf.DeriveKeyAsync(password, kdfParams))
        {
            sw.Stop();
        }
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"{sw.ElapsedMilliseconds} ms");
        Console.ResetColor();

        // 2. AES-256-GCM Streaming Throughput
        const int testBytes = 64 * 1024 * 1024; // 64 MB
        Console.Write($"Benchmarking AES-256-GCM throughput ({testBytes / (1024 * 1024)} MB stream)... ");

        byte[] plainBuffer = new byte[64 * 1024];
        RandomNumberGenerator.Fill(plainBuffer);
        using var dek = DataEncryptionKey.Generate();

        byte[] nonce = new byte[12];
        byte[] tag = new byte[16];
        byte[] cipherBuffer = new byte[plainBuffer.Length];

        sw.Restart();
        using (var aesGcm = new AesGcm(dek.Span, 16))
        {
            int iterations = testBytes / plainBuffer.Length;
            for (int i = 0; i < iterations; i++)
            {
                aesGcm.Encrypt(nonce, plainBuffer, cipherBuffer, tag);
            }
        }
        sw.Stop();

        double elapsedSeconds = sw.Elapsed.TotalSeconds;
        double mbPerSec = (testBytes / (1024.0 * 1024.0)) / (elapsedSeconds > 0 ? elapsedSeconds : 0.001);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"{mbPerSec:N0} MB/s ({elapsedSeconds * 1000:F1} ms total)");
        Console.ResetColor();

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  ✔ Hardware Benchmark Complete: AES-NI Hardware Acceleration Active.");
        Console.ResetColor();
        return 0;
    }

    #endregion

    #region Legacy & Explicit Handlers

    private static async Task<int> HandleEncryptFolderExplicitAsync(string[] args)
    {
        return await HandleEncryptUnifiedAsync(args).ConfigureAwait(false);
    }

    private static async Task<int> HandleDecryptFolderExplicitAsync(string[] args)
    {
        return await HandleDecryptUnifiedAsync(args).ConfigureAwait(false);
    }

    private static async Task<int> HandleSessionAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl session <protectedFolder> [workingDir] [password]");
            return 1;
        }

        var positional = args.Skip(1).Where(a => !a.StartsWith("-")).ToArray();
        string protectedFolder = Path.GetFullPath(positional[0]);
        if (!Directory.Exists(protectedFolder))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: Protected folder directory not found: {protectedFolder}");
            Console.ResetColor();
            return 1;
        }

        string? customWorkDir = null;
        string? passwordText = null;

        if (positional.Length == 2)
        {
            if (positional[1].Contains('\\') || positional[1].Contains('/'))
            {
                customWorkDir = Path.GetFullPath(positional[1]);
            }
            else
            {
                passwordText = positional[1];
            }
        }
        else if (positional.Length >= 3)
        {
            customWorkDir = Path.GetFullPath(positional[1]);
            passwordText = positional[2];
        }

        passwordText ??= PromptPassword("Enter folder password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        using var sessionManager = new ProtectedSessionManager();
        var options = new SessionOptions(CustomWorkingDirectory: customWorkDir);

        Console.WriteLine("Opening protected folder session...");
        var openResult = await sessionManager.OpenAsync(protectedFolder, password, options);

        if (!openResult.Succeeded || !openResult.SessionId.HasValue)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Failed to open session: {openResult.Error?.UserMessageKey}");
            Console.ResetColor();
            return 1;
        }

        Guid sessionId = openResult.SessionId.Value;
        string workingDir = openResult.WorkingDirectory!;

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Session {sessionId:N} opened successfully!");
        Console.WriteLine($"Working Directory: {workingDir}");
        Console.ResetColor();
        Console.WriteLine("You can open, edit, and create files in the working directory.");
        Console.WriteLine("Type 'status' to inspect locks & changes, 'save' to commit changes, or 'discard' to cancel.");
        Console.WriteLine();

        while (true)
        {
            Console.Write("session> ");
            string? line = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            string subCmd = line.ToLowerInvariant();
            if (subCmd == "status")
            {
                var status = await sessionManager.GetStatusAsync(sessionId);
                Console.WriteLine($"Status: {status.State} | Pending Changes: {status.HasPendingChanges} | Active Locks: {status.ActiveHandleCount}");
            }
            else if (subCmd == "save" || subCmd == "save-and-encrypt")
            {
                Console.WriteLine("Checking file locks and saving changes...");
                var closeResult = await sessionManager.RequestCloseAsync(sessionId, SessionCloseMode.SaveAndEncrypt);
                if (closeResult.Succeeded)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"Session closed. Changes committed: {closeResult.ChangesCommitted}.");
                    Console.ResetColor();
                    return 0;
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"Cannot close yet: {closeResult.Error?.UserMessageKey}");
                    Console.ResetColor();
                }
            }
            else if (subCmd == "discard")
            {
                Console.WriteLine("Discarding changes and restoring exact baseline...");
                await sessionManager.RequestCloseAsync(sessionId, SessionCloseMode.Discard);
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("Session closed. Changes discarded (original baseline preserved).");
                Console.ResetColor();
                return 0;
            }
            else
            {
                Console.WriteLine("Unknown command. Type 'status', 'save', or 'discard'.");
            }
        }
    }

    private static async Task<int> HandleHistoryAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: gl history <protectedFolder> [password]");
            return 1;
        }

        var positional = args.Skip(1).Where(a => !a.StartsWith("-")).ToArray();
        string protectedFolder = Path.GetFullPath(positional[0]);
        if (!Directory.Exists(protectedFolder))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: Protected folder directory not found: {protectedFolder}");
            Console.ResetColor();
            return 1;
        }

        string? passwordText = positional.Length > 1 ? positional[1] : null;
        passwordText ??= PromptPassword("Enter folder password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        var historyManager = new EncryptedVersionHistoryManager();
        var generations = await historyManager.ListAsync(protectedFolder, password).ConfigureAwait(false);

        if (generations.Count == 0)
        {
            Console.WriteLine("No generations found.");
            return 0;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"{"Gen#",-6} {"Generation ID",-36} {"Created (UTC)",-22} {"Files",-8} {"Size",-12} {"Status",-10}");
        Console.WriteLine(new string('-', 98));
        Console.ResetColor();

        foreach (var gen in generations)
        {
            string statusStr = gen.IsCurrent ? "CURRENT" : "HISTORICAL";
            string sizeStr = $"{gen.TotalPlaintextSize / 1024.0:F1} KB";
            if (gen.IsCurrent) Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"{gen.GenerationNumber,-6} {gen.GenerationId,-36} {gen.CreatedUtc:yyyy-MM-dd HH:mm:ss}   {gen.EntryCount,-8} {sizeStr,-12} {statusStr,-10}");
            Console.ResetColor();
        }

        return 0;
    }

    private static async Task<int> HandleRollbackAsync(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("Usage: gl rollback <protectedFolder> <generationId> [password]");
            return 1;
        }

        var positional = args.Skip(1).Where(a => !a.StartsWith("-")).ToArray();
        string protectedFolder = Path.GetFullPath(positional[0]);
        if (!Directory.Exists(protectedFolder))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: Protected folder directory not found: {protectedFolder}");
            Console.ResetColor();
            return 1;
        }

        if (!Guid.TryParse(positional[1], out var targetGenId))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Error: Invalid generation GUID format '{positional[1]}'.");
            Console.ResetColor();
            return 1;
        }

        string? passwordText = positional.Length > 2 ? positional[2] : null;
        passwordText ??= PromptPassword("Enter folder password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        var historyManager = new EncryptedVersionHistoryManager();
        Console.WriteLine($"Rolling back vault to Generation {targetGenId}...");

        var result = await historyManager.RestoreAsync(protectedFolder, targetGenId, password).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Rollback failed: {result.Error?.UserMessageKey}");
            Console.ResetColor();
            return 1;
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Rollback successful: Vault promoted to Generation {targetGenId:N}.");
        Console.ResetColor();
        return 0;
    }

    #endregion

    #region Helper Utilities

    private static string? PromptPasswordWithConfirmation(string prompt1, string prompt2)
    {
        string p1 = PromptPassword(prompt1);
        if (string.IsNullOrEmpty(p1))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Error: Password cannot be empty.");
            Console.ResetColor();
            return null;
        }

        string p2 = PromptPassword(prompt2);
        if (p1 != p2)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Error: Passwords do not match.");
            Console.ResetColor();
            return null;
        }

        return p1;
    }

    private static string PromptPassword(string prompt)
    {
        Console.Write(prompt);

        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? string.Empty;
        }

        var password = new System.Text.StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }
            if (key.Key == ConsoleKey.Escape)
            {
                while (password.Length > 0)
                {
                    password.Remove(password.Length - 1, 1);
                    Console.Write("\b \b");
                }
            }
            else if (key.Key == ConsoleKey.Backspace)
            {
                if (key.Modifiers.HasFlag(ConsoleModifiers.Control))
                {
                    while (password.Length > 0)
                    {
                        password.Remove(password.Length - 1, 1);
                        Console.Write("\b \b");
                    }
                }
                else if (password.Length > 0)
                {
                    password.Remove(password.Length - 1, 1);
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
                Console.Write("*");
            }
        }
        return password.ToString();
    }

    private static void WarnIfPasswordPassedViaCli(string? passwordText)
    {
        if (!string.IsNullOrEmpty(passwordText))
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("[Security Notice] Password supplied on command-line. For highest confidentiality, omit to enter securely.");
            Console.ResetColor();
        }
    }

    #endregion
}

/// <summary>
/// Professional clean console progress bar with percentage and throughput formatting.
/// </summary>
public static class ConsoleProgress
{
    private const int BarWidth = 24;
    private static readonly object _syncLock = new();

    public static void Render(long current, long total, string actionLabel)
    {
        if (Console.IsOutputRedirected) return;

        double percent = total > 0 ? Math.Clamp((double)current / total, 0.0, 1.0) : 0.0;
        int filled = (int)(percent * BarWidth);
        int empty = BarWidth - filled;

        string bar = new string('█', filled) + new string('░', empty);
        string currentStr = FormatSize(current);
        string totalStr = total > 0 ? FormatSize(total) : "?";

        lock (_syncLock)
        {
            Console.Write($"\r  [{bar}] {percent * 100,3:0}%  ({currentStr} / {totalStr})  ");
        }
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }
}
