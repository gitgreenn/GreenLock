namespace GreenLock.Core.Results;

/// <summary>
/// Error codes defined by Green Lock API &amp; Interface Specification (APIIS Section 6.3).
/// </summary>
public enum OperationErrorCode
{
    None = 0,
    InvalidRequest = 1,
    PasswordRejected = 2,
    FormatInvalid = 3,
    AuthenticationFailed = 4,
    PathRejected = 5,
    ResourceLimitExceeded = 6,
    FileBusy = 7,
    Conflict = 8,
    StorageFailure = 9,
    RecoveryRequired = 10,
    Cancelled = 11,
    InternalFailure = 12
}
