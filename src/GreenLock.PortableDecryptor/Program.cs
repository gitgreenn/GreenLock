using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GreenLock.Core.Secrets;
using GreenLock.Storage;

namespace GreenLock.PortableDecryptor;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("=============================================================");
        Console.WriteLine("   Green Lock (Standalone Portable Decryptor)                ");
        Console.WriteLine("   Standard: EFFS v1.1 / EMS v1.0 (Zero Dependencies)        ");
        Console.WriteLine("=============================================================");
        Console.ResetColor();
        Console.WriteLine();

        if (args.Length == 0 || args[0].Equals("--help", StringComparison.OrdinalIgnoreCase) || args[0].Equals("-h", StringComparison.OrdinalIgnoreCase))
        {
            PrintUsage();
            return 0;
        }

        bool verifyMode = args.Any(a => a.Equals("--verify", StringComparison.OrdinalIgnoreCase) || a.Equals("-v", StringComparison.OrdinalIgnoreCase));
        var positional = args.Where(a => !a.StartsWith("--") && !a.StartsWith("-")).ToArray();

        if (positional.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        string sourcePath = Path.GetFullPath(positional[0]);
        var decryptor = new PortableDecryptorService();

        if (verifyMode)
        {
            return await HandleVerifyAsync(decryptor, sourcePath, positional.Length > 1 ? positional[1] : null);
        }

        if (Directory.Exists(sourcePath))
        {
            string defaultDest = sourcePath.EndsWith(".glkfolder", StringComparison.OrdinalIgnoreCase)
                ? sourcePath[..^10]
                : sourcePath + "_extracted";

            string destPath = positional.Length > 1 ? Path.GetFullPath(positional[1]) : defaultDest;
            string? password = positional.Length > 2 ? positional[2] : null;

            return await HandleDecryptFolderAsync(decryptor, sourcePath, destPath, password);
        }

        if (File.Exists(sourcePath))
        {
            string defaultDest = sourcePath.EndsWith(".glk", StringComparison.OrdinalIgnoreCase)
                ? sourcePath[..^4]
                : sourcePath + ".decrypted";

            string destPath = positional.Length > 1 ? Path.GetFullPath(positional[1]) : defaultDest;
            string? password = positional.Length > 2 ? positional[2] : null;

            return await HandleDecryptFileAsync(decryptor, sourcePath, destPath, password);
        }

        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"Error: Input file or folder not found: '{sourcePath}'.");
        Console.ResetColor();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage:");
        Console.WriteLine("  GreenLock.PortableDecryptor <file.glk> [destination] [password]");
        Console.WriteLine("  GreenLock.PortableDecryptor <folder.glkfolder> [destination] [password]");
        Console.WriteLine("  GreenLock.PortableDecryptor --verify <file.glk> [password]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --verify (-v)  Validates headers, key slots, and all chunk AEAD tags");
        Console.WriteLine("                 without writing any decrypted plaintext to disk.");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  GreenLock.PortableDecryptor secret.pdf.glk");
        Console.WriteLine("  GreenLock.PortableDecryptor --verify secret.pdf.glk");
        Console.WriteLine("  GreenLock.PortableDecryptor vault.glkfolder RestoredVault");
    }

    private static async Task<int> HandleDecryptFileAsync(
        IPortableDecryptor decryptor,
        string sourceFile,
        string destPath,
        string? passwordText)
    {
        if (!string.IsNullOrEmpty(passwordText))
        {
            WarnIfPasswordPassedViaCli();
        }

        passwordText ??= PromptPassword("Enter decryption password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        Console.WriteLine($"Decrypting file: {Path.GetFileName(sourceFile)} -> {destPath}");

        var progress = new Progress<long>(bytes =>
        {
            Console.Write($"\rProgress: {bytes:N0} bytes decrypted");
        });

        var result = await decryptor.DecryptFileAsync(sourceFile, password, destPath, progress);

        if (!result.Succeeded)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Decryption failed: {result.Error?.UserMessageKey}");
            Console.ResetColor();
            return 1;
        }

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"File decrypted successfully: {result.DestinationPath} ({result.BytesWritten:N0} bytes)");
        Console.ResetColor();
        return 0;
    }

    private static async Task<int> HandleDecryptFolderAsync(
        IPortableDecryptor decryptor,
        string sourceFolder,
        string destFolder,
        string? passwordText)
    {
        passwordText ??= PromptPassword("Enter folder password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        Console.WriteLine($"Extracting protected folder: {sourceFolder} -> {destFolder}");

        var progress = new Progress<FolderProgressInfo>(p =>
        {
            Console.Write($"\rExtracting: [{p.ItemsCompleted}/{p.TotalItems}] {p.BytesProcessed:N0}/{p.TotalBytes:N0} bytes - {p.CurrentItem}");
        });

        var result = await decryptor.DecryptFolderAsync(sourceFolder, password, destFolder, progress);

        if (!result.Succeeded)
        {
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Folder decryption failed: {result.Error?.UserMessageKey}");
            Console.ResetColor();
            return 1;
        }

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"Protected folder restored successfully: {result.DestinationPath}");
        Console.ResetColor();
        return 0;
    }

    private static async Task<int> HandleVerifyAsync(
        IPortableDecryptor decryptor,
        string sourceFile,
        string? passwordText)
    {
        passwordText ??= PromptPassword("Enter verification password: ");
        using var password = PasswordSecret.FromChars(passwordText);

        Console.WriteLine($"Verifying integrity of: {Path.GetFileName(sourceFile)}");

        var result = await decryptor.VerifyFileIntegrityAsync(sourceFile, password);

        if (!result.Succeeded)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"VERIFICATION FAILED: {result.Error?.UserMessageKey}");
            Console.ResetColor();
            return 1;
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("VERIFICATION SUCCESSFUL: Authenticity & integrity confirmed.");
        Console.WriteLine($"  Chunks authenticated: {result.ChunksVerified}");
        Console.WriteLine($"  Plaintext size:       {result.PlaintextSize:N0} bytes");
        Console.ResetColor();
        return 0;
    }

    private static string PromptPassword(string prompt)
    {
        Console.Write(prompt);

        if (Console.IsInputRedirected)
        {
            string? line = Console.ReadLine();
            return line ?? string.Empty;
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

    private static void WarnIfPasswordPassedViaCli()
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("[Security Notice] Supplying passwords via command-line arguments is visible in system process listings.");
        Console.WriteLine("                  For higher confidentiality, omit password arguments and use interactive masked entry.");
        Console.ResetColor();
    }
}
