namespace ShiftGuard.Domain.Common;

public enum DomainErrorKind
{
    /// <summary>The request asks for something that is never allowed (bad input).</summary>
    Validation,

    /// <summary>The request is fine in general but clashes with the current state (e.g. a published shift).</summary>
    Conflict,
}

/// <summary>
/// Thrown when a domain invariant would be broken. Carries a stable, machine-readable <see cref="Code"/>.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string code, string message, DomainErrorKind kind = DomainErrorKind.Validation)
        : base(message)
    {
        Code = code;
        Kind = kind;
    }

    public string Code { get; }

    public DomainErrorKind Kind { get; }
}
