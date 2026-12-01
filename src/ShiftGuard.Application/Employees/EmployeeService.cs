using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Domain.Employees;

namespace ShiftGuard.Application.Employees;

public sealed class EmployeeService(IEmployeeRepository employees, IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<EmployeeDto>> ListAsync(CancellationToken cancellationToken)
    {
        var all = await employees.ListAsync(cancellationToken);
        return all.Select(EmployeeDto.From).ToList();
    }

    public async Task<Result<EmployeeDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var employee = await employees.GetByIdAsync(id, cancellationToken);
        return employee is null ? Errors.EmployeeNotFound(id) : EmployeeDto.From(employee);
    }

    public Task<EmployeeDto> CreateAsync(EmployeeRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => CreateCoreAsync(request, ct), cancellationToken);

    private async Task<EmployeeDto> CreateCoreAsync(EmployeeRequest request, CancellationToken cancellationToken)
    {
        var employee = Employee.Create(request.Name, RoleName.From(request.Role), request.ContractedWeeklyHours);
        employees.Add(employee);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return EmployeeDto.From(employee);
    }

    /// <summary>
    /// Changing an employee's role or hours does not touch existing assignments; any assignment that
    /// no longer fits shows up when the week is validated, and blocks publishing until fixed.
    /// </summary>
    public Task<Result<EmployeeDto>> UpdateAsync(Guid id, EmployeeRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => UpdateCoreAsync(id, request, ct), cancellationToken);

    private async Task<Result<EmployeeDto>> UpdateCoreAsync(Guid id, EmployeeRequest request, CancellationToken cancellationToken)
    {
        var employee = await employees.GetByIdAsync(id, cancellationToken);
        if (employee is null)
        {
            return Errors.EmployeeNotFound(id);
        }

        employee.Update(request.Name, RoleName.From(request.Role), request.ContractedWeeklyHours);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return EmployeeDto.From(employee);
    }
}
