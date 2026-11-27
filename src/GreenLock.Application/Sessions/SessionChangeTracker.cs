using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GreenLock.Storage;
using GreenLock.Storage.Manifest;

namespace GreenLock.Application.Sessions;

/// <summary>
/// Detects added, modified, and deleted files within a session working directory relative to the baseline manifest.
/// </summary>
public interface ISessionChangeTracker
{
    SessionChanges DetectChanges(string workingDirectory, ManifestModel baselineManifest);
}

public sealed class SessionChangeTracker : ISessionChangeTracker
{
    public SessionChanges DetectChanges(string workingDirectory, ManifestModel baselineManifest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentNullException.ThrowIfNull(baselineManifest);

        if (!Directory.Exists(workingDirectory))
        {
            return new SessionChanges(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        }

        var baselineFiles = baselineManifest.Entries
            .Where(e => !e.IsDirectory)
            .ToDictionary(e => e.RelativePath, e => e, StringComparer.OrdinalIgnoreCase);

        var currentFiles = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        string fullWorkDir = Path.GetFullPath(workingDirectory);

        var dirInfo = new DirectoryInfo(workingDirectory);
        foreach (var file in dirInfo.GetFiles("*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(fullWorkDir, file.FullName);
            string normalized = PathSafety.NormalizeAndValidateRelativePath(rel);
            currentFiles[normalized] = file;
        }

        var added = new List<string>();
        var modified = new List<string>();
        var deleted = new List<string>();

        // Check for added and modified files
        foreach (var (relPath, fileInfo) in currentFiles)
        {
            if (!baselineFiles.TryGetValue(relPath, out var baselineEntry))
            {
                added.Add(relPath);
            }
            else
            {
                // Check if modified (size or timestamp changed)
                bool sizeChanged = fileInfo.Length != baselineEntry.PlaintextSize;
                bool timeChanged = Math.Abs((fileInfo.LastWriteTimeUtc - baselineEntry.ModifiedUtc.UtcDateTime).TotalSeconds) > 1.0;

                if (sizeChanged || timeChanged)
                {
                    modified.Add(relPath);
                }
            }
        }

        // Check for deleted files
        foreach (var (relPath, _) in baselineFiles)
        {
            if (!currentFiles.ContainsKey(relPath))
            {
                deleted.Add(relPath);
            }
        }

        return new SessionChanges(added, modified, deleted);
    }
}
