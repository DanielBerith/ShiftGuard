using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Employees;

/// <summary>
/// A job role such as "Nurse" or "Care Assistant". Compared case-insensitively so that
/// "nurse" on a shift matches "Nurse" on an employee.
/// </summary>
public sealed class RoleName : IEquatable<RoleName>
{
    public const int MaxLength = 50;

    private RoleName(string value) => Value = value;

    public string Value { get; }

    public static RoleName From(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("role.required", "A role is required.");
        }

        if (trimmed.Length > MaxLength)
        {
            throw new DomainException("role.too_long", $"A role can be at most {MaxLength} characters.");
        }

        return new RoleName(trimmed);
    }

    public static bool operator ==(RoleName? left, RoleName? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(RoleName? left, RoleName? right) => !(left == right);

    public bool Equals(RoleName? other)
        => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as RoleName);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value;
}
