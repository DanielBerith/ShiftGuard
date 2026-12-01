using ShiftGuard.Application.Common;
using ShiftGuard.Application.Employees;
using ShiftGuard.Application.Settings;
using ShiftGuard.Domain.Common;

namespace ShiftGuard.UnitTests.Application;

public class EmployeeServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly UseCaseHarness _h = new();

    [Fact]
    public async Task Creating_an_employee_trims_the_input_and_saves()
    {
        var created = await _h.Employees.CreateAsync(Request("  Employee A  ", " Care Assistant ", 37.5m), None);

        Assert.Equal(("Employee A", "Care Assistant", 37.5m), (created.Name, created.Role, created.ContractedWeeklyHours));
        Assert.Equal(created.Id, Assert.Single(_h.Store.Employees).Id);
        Assert.Equal((1, 1), (_h.UnitOfWork.Saves, _h.UnitOfWork.Commits));
    }

    [Theory]
    [InlineData("", "Nurse", 38, "employee.name_required")]
    [InlineData("Employee A", "", 38, "role.required")]
    [InlineData("Employee A", "Nurse", -1, "employee.contracted_hours_out_of_range")]
    [InlineData("Employee A", "Nurse", 169, "employee.contracted_hours_out_of_range")]
    public async Task Invalid_employees_are_rejected(string name, string role, int hours, string code)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => _h.Employees.CreateAsync(Request(name, role, hours), None));

        Assert.Equal(code, error.Code);
        Assert.Empty(_h.Store.Employees);
    }

    [Fact]
    public async Task Getting_returns_the_employee_or_not_found()
    {
        var employee = _h.AddEmployee();

        Assert.Equal(employee.Id, ResultAssert.Succeeded(await _h.Employees.GetAsync(employee.Id, None)).Id);
        ResultAssert.Failed(await _h.Employees.GetAsync(Guid.NewGuid(), None), ErrorKind.NotFound, "employee.not_found");
    }

    [Fact]
    public async Task Updating_replaces_every_field()
    {
        var employee = _h.AddEmployee("Employee A", "Nurse", 38m);

        var updated = ResultAssert.Succeeded(await _h.Employees.UpdateAsync(employee.Id, Request("Employee B", "Doctor", 20m), None));

        Assert.Equal(("Employee B", "Doctor", 20m), (updated.Name, updated.Role, updated.ContractedWeeklyHours));
        Assert.Equal("Doctor", employee.Role.Value);
    }

    [Fact]
    public async Task Updating_an_unknown_employee_is_not_found_and_saves_nothing()
    {
        var result = await _h.Employees.UpdateAsync(Guid.NewGuid(), Request("Employee A", "Nurse", 38m), None);

        ResultAssert.Failed(result, ErrorKind.NotFound, "employee.not_found");
        Assert.Equal(0, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Listing_returns_everyone_by_name()
    {
        _h.AddEmployee("Employee C");
        _h.AddEmployee("Employee A");
        _h.AddEmployee("Employee B");

        var listed = await _h.Employees.ListAsync(None);

        Assert.Equal(["Employee A", "Employee B", "Employee C"], listed.Select(e => e.Name));
    }

    private static EmployeeRequest Request(string name, string role, decimal hours)
        => new() { Name = name, Role = role, ContractedWeeklyHours = hours };
}

public class SettingsServiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly UseCaseHarness _h = new();

    [Fact]
    public async Task Defaults_are_returned_until_changed()
    {
        var settings = await _h.Settings.GetAsync(None);

        Assert.Equal(new RosterSettingsDto(12m, 48m, 11m, 6, DayOfWeek.Monday), settings);
    }

    [Fact]
    public async Task Updating_saves_the_new_limits()
    {
        var updated = await _h.Settings.UpdateAsync(Request(10m, 40m, 12m, 5, DayOfWeek.Sunday), None);

        Assert.Equal(new RosterSettingsDto(10m, 40m, 12m, 5, DayOfWeek.Sunday), updated);
        Assert.Equal(DayOfWeek.Sunday, _h.Store.Settings.WeekStartsOn);
        Assert.Equal(1, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Invalid_limits_are_rejected_and_the_old_ones_kept()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => _h.Settings.UpdateAsync(Request(30m, 20m, -1m, 0, DayOfWeek.Monday), None));

        Assert.Equal("settings.invalid", error.Code);
        Assert.Contains("Maximum hours per day", error.Message);
        Assert.Contains("Minimum rest", error.Message);
        Assert.Equal(12m, _h.Store.Settings.MaxHoursPerDay);
        Assert.Equal(0, _h.UnitOfWork.Saves);
    }

    private static RosterSettingsRequest Request(decimal maxDay, decimal maxWeek, decimal minRest, int maxConsecutive, DayOfWeek weekStartsOn)
        => new()
        {
            MaxHoursPerDay = maxDay,
            MaxHoursPerWeek = maxWeek,
            MinRestHoursBetweenShifts = minRest,
            MaxConsecutiveWorkingDays = maxConsecutive,
            WeekStartsOn = weekStartsOn,
        };
}
