using System.Text.Json;
using ShiftGuard.Application.Auditing;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Shifts;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Application;

public class AuditHandlerTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InMemoryStore _store = new();

    [Fact]
    public async Task Assignment_is_recorded_with_a_readable_description()
    {
        var nurse = AddEmployee("Employee A");
        var change = Changed(previous: null, next: nurse.Id);

        await AssignmentHandler().HandleAsync(change, None);

        var entry = Assert.Single(_store.AuditEntries);
        Assert.Equal(
            (AuditActions.ShiftAssigned, "Shift", change.ShiftId, "Test Manager", Now),
            (entry.Action, entry.EntityType, entry.EntityId, entry.Actor, entry.OccurredAt));
        Assert.Equal("Employee A assigned to Mon 2026-11-30 22:00-06:00.", entry.Description);
    }

    [Fact]
    public async Task Unassignment_is_recorded()
    {
        var nurse = AddEmployee("Employee A");

        await AssignmentHandler().HandleAsync(Changed(previous: nurse.Id, next: null), None);

        var entry = Assert.Single(_store.AuditEntries);
        Assert.Equal((AuditActions.ShiftUnassigned, "Employee A removed from Mon 2026-11-30 22:00-06:00."), (entry.Action, entry.Description));
    }

    [Fact]
    public async Task Reassignment_names_both_people()
    {
        var (first, second) = (AddEmployee("Employee A"), AddEmployee("Employee B"));

        await AssignmentHandler().HandleAsync(Changed(previous: first.Id, next: second.Id), None);

        var entry = Assert.Single(_store.AuditEntries);
        Assert.Equal(AuditActions.ShiftReassigned, entry.Action);
        Assert.Equal("Mon 2026-11-30 22:00-06:00 reassigned from Employee A to Employee B.", entry.Description);
    }

    [Fact]
    public async Task An_employee_that_cannot_be_found_is_named_by_id()
    {
        var missing = Guid.NewGuid();

        await AssignmentHandler().HandleAsync(Changed(previous: null, next: missing), None);

        Assert.StartsWith(missing.ToString(), Assert.Single(_store.AuditEntries).Description);
    }

    [Fact]
    public async Task Structured_details_are_kept_as_json()
    {
        var nurse = AddEmployee("Employee A");

        await AssignmentHandler().HandleAsync(Changed(previous: null, next: nurse.Id), None);

        using var data = JsonDocument.Parse(Assert.Single(_store.AuditEntries).Data!);
        var root = data.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("previousEmployeeId").ValueKind);
        Assert.Equal(nurse.Id, root.GetProperty("newEmployeeId").GetGuid());
        Assert.Equal(("2026-11-30", "22:00:00", "06:00:00"), (root.GetProperty("date").GetString(), root.GetProperty("startTime").GetString(), root.GetProperty("endTime").GetString()));
    }

    [Fact]
    public async Task Anonymous_changes_have_no_actor()
    {
        var nurse = AddEmployee("Employee A");

        await AssignmentHandler(user: null).HandleAsync(Changed(previous: null, next: nurse.Id), None);

        Assert.Null(Assert.Single(_store.AuditEntries).Actor);
    }

    [Fact]
    public async Task Publishing_is_recorded_against_the_roster_week()
    {
        var (weekId, shiftIds, employeeIds) = (Guid.NewGuid(), new[] { Guid.NewGuid(), Guid.NewGuid() }, new[] { Guid.NewGuid() });
        var published = new RosterPublished(weekId, Date("2026-11-30"), Date("2026-12-06"), shiftIds, employeeIds, "Test Manager", Now);

        await new AuditRosterPublished(new FakeAuditLog(_store), new FixedUser("Test Manager")).HandleAsync(published, None);

        var entry = Assert.Single(_store.AuditEntries);
        Assert.Equal((AuditActions.RosterPublished, "RosterWeek", weekId), (entry.Action, entry.EntityType, entry.EntityId));
        Assert.Equal("Roster for Mon 2026-11-30 to Sun 2026-12-06 published with 2 shift(s).", entry.Description);
        using var data = JsonDocument.Parse(entry.Data!);
        Assert.Equal(shiftIds, data.RootElement.GetProperty("shiftIds").EnumerateArray().Select(e => e.GetGuid()));
        Assert.Equal(employeeIds, data.RootElement.GetProperty("employeeIds").EnumerateArray().Select(e => e.GetGuid()));
    }

    private static ShiftAssignmentChanged Changed(Guid? previous, Guid? next)
        => new(Guid.NewGuid(), Date("2026-11-30"), Time("22:00"), Time("06:00"), previous, next, Now);

    private AuditShiftAssignmentChanged AssignmentHandler(string? user = "Test Manager")
        => new(new FakeAuditLog(_store), new FakeEmployees(_store), new FixedUser(user));

    private Employee AddEmployee(string name)
    {
        var employee = Staff(name);
        _store.Employees.Add(employee);
        return employee;
    }
}

public class AuditServiceTests
{
    private readonly UseCaseHarness _h = new();

    [Theory]
    [InlineData(null, AuditService.DefaultTake)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(50, 50)]
    [InlineData(10_000, AuditService.MaxTake)]
    public async Task Page_size_is_defaulted_and_clamped(int? take, int expected)
    {
        await _h.Audit.ListAsync(entityId: null, take, CancellationToken.None);

        Assert.Equal(expected, _h.AuditLog.LastQuery!.Value.Take);
    }

    [Fact]
    public async Task Entries_can_be_filtered_by_entity_and_their_data_is_returned_as_json()
    {
        var shiftId = Guid.NewGuid();
        _h.Store.AuditEntries.Add(AuditEntry.Record(AuditActions.ShiftAssigned, "Shift", shiftId, "assigned", """{"answer":42}""", null, Now));
        _h.Store.AuditEntries.Add(AuditEntry.Record(AuditActions.ShiftAssigned, "Shift", Guid.NewGuid(), "other", null, null, Now));

        var entries = await _h.Audit.ListAsync(shiftId, take: null, CancellationToken.None);

        var entry = Assert.Single(entries);
        Assert.Equal(42, entry.Data!.Value.GetProperty("answer").GetInt32());
        Assert.Equal(shiftId, _h.AuditLog.LastQuery!.Value.EntityId);
    }
}
