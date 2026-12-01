using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Employees;

public sealed class Employee : AggregateRoot
{
    public const int MaxNameLength = 200;
    public const decimal MaxContractedWeeklyHours = 168m;

    // For EF Core.
    private Employee()
    {
        Name = string.Empty;
        Role = null!;
    }

    private Employee(Guid id, string name, RoleName role, decimal contractedWeeklyHours)
    {
        Id = id;
        Name = name;
        Role = role;
        ContractedWeeklyHours = contractedWeeklyHours;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public RoleName Role { get; private set; }

    public decimal ContractedWeeklyHours { get; private set; }

    public static Employee Create(string name, RoleName role, decimal contractedWeeklyHours)
        => new(Guid.CreateVersion7(), ValidateName(name), role, ValidateHours(contractedWeeklyHours));

    public void Update(string name, RoleName role, decimal contractedWeeklyHours)
    {
        // Validate everything before changing anything, so a rejected update leaves the employee as it was.
        var validName = ValidateName(name);
        var validHours = ValidateHours(contractedWeeklyHours);

        Name = validName;
        Role = role ?? throw new ArgumentNullException(nameof(role));
        ContractedWeeklyHours = validHours;
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("employee.name_required", "An employee name is required.");
        }

        if (trimmed.Length > MaxNameLength)
        {
            throw new DomainException("employee.name_too_long", $"An employee name can be at most {MaxNameLength} characters.");
        }

        return trimmed;
    }

    private static decimal ValidateHours(decimal hours)
    {
        if (hours is < 0 or > MaxContractedWeeklyHours)
        {
            throw new DomainException(
                "employee.contracted_hours_out_of_range",
                $"Contracted weekly hours must be between 0 and {MaxContractedWeeklyHours}.");
        }

        return hours;
    }
}
