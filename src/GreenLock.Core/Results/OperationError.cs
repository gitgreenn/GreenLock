namespace GreenLock.Core.Results;

/// <summary>
/// Structured operational error holding code, user message key, and retryability flag (APIIS Section 6.2).
/// </summary>
public sealed record OperationError(
    OperationErrorCode Code,
    string UserMessageKey,
    bool IsRetryable = false)
{
    public static OperationError Create(OperationErrorCode code, string messageKey, bool isRetryable = false)
        => new(code, messageKey, isRetryable);
}
