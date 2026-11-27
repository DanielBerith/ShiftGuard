using ShiftGuard.Domain.Employees;

namespace ShiftGuard.Application.Employees;

/// <summary>Body for creating or replacing an employee.</summary>
public sealed record EmployeeRequest
{
    public required string Name { get; init; }

    public required string Role { get; init; }

    public required decimal ContractedWeeklyHours { get; init; }
}

public sealed record EmployeeDto(Guid Id, string Name, string Role, decimal ContractedWeeklyHours)
{
    public static EmployeeDto From(Employee employee)
        => new(employee.Id, employee.Name, employee.Role.Value, employee.ContractedWeeklyHours);
}
