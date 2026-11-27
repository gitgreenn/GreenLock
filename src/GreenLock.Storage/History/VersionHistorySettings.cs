namespace GreenLock.Storage.History;

/// <summary>
/// Retention configuration for encrypted historical versions per APIIS Section 14 and DBSS Chapter 11.
/// Default: Enabled with 1 previous version retained.
/// </summary>
public sealed record VersionHistorySettings(
    bool Enabled = true,
    int PreviousVersionsToRetain = 1)
{
    public static VersionHistorySettings Default => new(Enabled: true, PreviousVersionsToRetain: 1);
}
