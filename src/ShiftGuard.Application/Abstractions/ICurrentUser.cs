namespace ShiftGuard.Application.Abstractions;

/// <summary>Who is making the request. Replace the anonymous default when user accounts are added.</summary>
public interface ICurrentUser
{
    /// <summary>A display name or identifier for audit records; null when unknown.</summary>
    string? Name { get; }
}

internal sealed class AnonymousCurrentUser : ICurrentUser
{
    public string? Name => null;
}
