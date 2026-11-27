using System;
using System.IO;

namespace GreenLock.Storage;

/// <summary>
/// Path validation and directory traversal defense per EMS Section 8.2 and DBSS Section 7.3.
/// </summary>
public static class PathSafety
{
    private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    /// <summary>
    /// Normalizes and strictly validates a relative path from an encrypted manifest.
    /// Rejects directory traversal (..), rooted paths (C:\ or /), empty segments, and illegal characters.
    /// </summary>
    public static string NormalizeAndValidateRelativePath(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        // Disallow null bytes or invalid path chars
        if (relativePath.IndexOf('\0') >= 0 || relativePath.IndexOfAny(InvalidPathChars) >= 0)
        {
            throw new InvalidDataException($"Unsafe path contains illegal characters: '{relativePath}'.");
        }

        // Standardize forward slashes for internal representation
        string normalized = relativePath.Replace('\\', '/').Trim('/');

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new InvalidDataException("Relative path cannot be empty or root.");
        }

        // Check for drive letters (e.g. C:), rooted paths, or NTFS Alternate Data Streams (ADS)
        if (Path.IsPathRooted(relativePath) || (relativePath.Length >= 2 && relativePath[1] == ':') || relativePath.Contains(':'))
        {
            throw new InvalidDataException($"Rooted, drive-qualified, or alternate data stream paths are prohibited: '{relativePath}'.");
        }

        string[] segments = normalized.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            string rawSegment = segments[i];
            string segment = rawSegment.TrimEnd('.', ' ');
            if (string.IsNullOrWhiteSpace(segment) || segment == "." || segment == "..")
            {
                throw new InvalidDataException($"Directory traversal attempt or invalid segment in path: '{relativePath}'.");
            }

            if (segment.IndexOfAny(InvalidFileNameChars) >= 0)
            {
                throw new InvalidDataException($"Illegal filename character in segment '{segment}' of path '{relativePath}'.");
            }

            segments[i] = segment;
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// Combines a base directory with a validated relative path and asserts that the resolved
    /// canonical destination remains strictly within the base directory boundary.
    /// </summary>
    public static string ResolveSafeDestinationPath(string baseDirectory, string validatedRelativePath)
    {
        string fullBase = Path.GetFullPath(baseDirectory);
        if (!fullBase.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
        {
            fullBase += Path.DirectorySeparatorChar;
        }

        // Convert forward slashes to OS separators
        string osRelative = validatedRelativePath.Replace('/', Path.DirectorySeparatorChar);
        string fullDestination = Path.GetFullPath(Path.Combine(fullBase, osRelative));

        if (!fullDestination.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Path escapes destination boundary: '{validatedRelativePath}' -> '{fullDestination}'.");
        }

        return fullDestination;
    }
}
