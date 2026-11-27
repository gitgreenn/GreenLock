namespace GreenLock.Core;

/// <summary>
/// Filename privacy modes defined by PRD Section 3.1 &amp; DBSS Section 5.3.
/// </summary>
public enum FilenamePrivacyMode
{
    /// <summary>
    /// File names may remain visible, but all file contents are authenticated .glk objects.
    /// </summary>
    Standard = 0,

    /// <summary>
    /// File names, relative paths, and directory structures are hidden strictly inside the encrypted manifest.
    /// On-disk file objects use opaque random GUID identifiers.
    /// </summary>
    Privacy = 1
}
