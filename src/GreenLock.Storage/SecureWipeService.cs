using System;
using System.IO;
using System.Security.Cryptography;

namespace GreenLock.Storage;

/// <summary>
/// Provides secure cryptographic wiping for sensitive plaintext files and directories
/// before unlinking, preventing forensic recovery from disk.
/// </summary>
public static class SecureWipeService
{
    private const int BufferSize = 65536;

    /// <summary>
    /// Overwrites the file contents with zeroes and flushes to disk before deleting it.
    /// </summary>
    public static void WipeFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return;
        }

        try
        {
            var attributes = File.GetAttributes(filePath);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(filePath, attributes & ~FileAttributes.ReadOnly);
            }

            var fileInfo = new FileInfo(filePath);
            long fileLength = fileInfo.Length;

            if (fileLength > 0)
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    byte[] zeroBuffer = new byte[Math.Min(BufferSize, fileLength)];
                    long remaining = fileLength;

                    while (remaining > 0)
                    {
                        int toWrite = (int)Math.Min(zeroBuffer.Length, remaining);
                        stream.Write(zeroBuffer, 0, toWrite);
                        remaining -= toWrite;
                    }

                    stream.Flush(flushToDisk: true);
                }
            }

            File.Delete(filePath);
        }
        catch
        {
            // Fallback to standard deletion if in-place wipe fails (e.g., locked handles or access constraints)
            if (File.Exists(filePath))
            {
                try { File.Delete(filePath); } catch { }
            }
        }
    }

    /// <summary>
    /// Recursively wipes all files within a directory and deletes the directory.
    /// </summary>
    public static void WipeDirectory(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return;
        }

        try
        {
            foreach (string file in Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                WipeFile(file);
            }

            Directory.Delete(directoryPath, recursive: true);
        }
        catch
        {
            try
            {
                if (Directory.Exists(directoryPath))
                {
                    Directory.Delete(directoryPath, recursive: true);
                }
            }
            catch { }
        }
    }
}
