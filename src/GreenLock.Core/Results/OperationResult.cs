using System.Diagnostics.CodeAnalysis;

namespace GreenLock.Core.Results;

/// <summary>
/// Operational result representing success or typed failure with diagnostics (APIIS Section 6.2).
/// </summary>
public record OperationResult(
    bool Succeeded,
    OperationError? Error = null,
    string? DiagnosticId = null)
{
    public static OperationResult Success(string? diagnosticId = null)
        => new(true, null, diagnosticId);

    public static OperationResult Failure(OperationError error, string? diagnosticId = null)
        => new(false, error, diagnosticId);

    public static OperationResult Failure(OperationErrorCode code, string messageKey, bool retryable = false, string? diagnosticId = null)
        => new(false, new OperationError(code, messageKey, retryable), diagnosticId);
}

/// <summary>
/// Generic operational result returning typed payload on success or typed failure with diagnostics.
/// </summary>
public sealed record OperationResult<T>(
    bool Succeeded,
    T? Value = default,
    OperationError? Error = null,
    string? DiagnosticId = null)
    : OperationResult(Succeeded, Error, DiagnosticId)
{
    [MemberNotNullWhen(true, nameof(Value))]
    public new bool Succeeded => base.Succeeded;

    public static OperationResult<T> Success(T value, string? diagnosticId = null)
        => new(true, value, null, diagnosticId);

    public static new OperationResult<T> Failure(OperationError error, string? diagnosticId = null)
        => new(false, default, error, diagnosticId);

    public static new OperationResult<T> Failure(OperationErrorCode code, string messageKey, bool retryable = false, string? diagnosticId = null)
        => new(false, default, new OperationError(code, messageKey, retryable), diagnosticId);
}
