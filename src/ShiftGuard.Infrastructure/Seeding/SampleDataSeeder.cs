using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Rules;
using ShiftGuard.Domain.Shifts;
using ShiftGuard.Infrastructure.Persistence;

namespace ShiftGuard.Infrastructure.Seeding;

/// <summary>
/// Development sample data: six employees in three roles and a week of shifts (next roster week, so
/// everything is in the future and editable) with three left unassigned. Runs only on an empty database.
/// </summary>
public sealed class SampleDataSeeder(
    ShiftGuardDbContext db,
    AssignmentRuleEngine rules,
    TimeProvider timeProvider,
    ILogger<SampleDataSeeder> logger)
{
    private static readonly RoleName Nurse = RoleName.From("Nurse");
    private static readonly RoleName CareAssistant = RoleName.From("Care Assistant");
    private static readonly RoleName Cook = RoleName.From("Cook");

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await db.Employees.AnyAsync(cancellationToken))
        {
            logger.LogInformation("Sample data skipped: the database already has employees.");
            return;
        }

        var settings = await db.RosterSettings.SingleAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var weekStart = RosterCalendar.WeekContaining(today, settings.WeekStartsOn).Start.AddDays(7);

        // Placeholder names only: sample data must never look like real people.
        var nurseA = Employee.Create("Sample Nurse A", Nurse, 37.5m);
        var nurseB = Employee.Create("Sample Nurse B", Nurse, 30m);
        var carerA = Employee.Create("Sample Care Assistant A", CareAssistant, 37.5m);
        var carerB = Employee.Create("Sample Care Assistant B", CareAssistant, 24m);
        var carerC = Employee.Create("Sample Care Assistant C", CareAssistant, 37.5m);
        var cookA = Employee.Create("Sample Cook A", Cook, 30m);
        Employee[] employees = [nurseA, nurseB, carerA, carerB, carerC, cookA];

        // Day index 0 = first day of the week. null = left unassigned on purpose.
        Employee?[] early = [carerA, carerA, carerA, carerA, carerA, carerB, carerB]; // 06:00-14:00 Care Assistant
        Employee?[] late = [carerB, carerC, carerC, null, carerC, carerC, null];      // 14:00-22:00 Care Assistant
        Employee?[] night = [nurseA, nurseA, nurseA, nurseA, nurseB, nurseB, null];   // 22:00-06:00 Nurse (crosses midnight)
        Employee?[] kitchen = [cookA, cookA, cookA, cookA, cookA, null, null];        // 09:00-15:00 Cook, weekdays only

        var plan = new List<(Shift Shift, Employee? Employee)>();
        for (var day = 0; day < 7; day++)
        {
            var date = weekStart.AddDays(day);
            plan.Add((Shift.Create(date, new TimeOnly(6, 0), new TimeOnly(14, 0), CareAssistant, now), early[day]));
            plan.Add((Shift.Create(date, new TimeOnly(14, 0), new TimeOnly(22, 0), CareAssistant, now), late[day]));
            plan.Add((Shift.Create(date, new TimeOnly(22, 0), new TimeOnly(6, 0), Nurse, now), night[day]));
            if (day < 5)
            {
                plan.Add((Shift.Create(date, new TimeOnly(9, 0), new TimeOnly(15, 0), Cook, now), kitchen[day]));
            }
        }

        foreach (var (shift, employee) in plan.Where(p => p.Employee is not null))
        {
            // Same checks as the API, so the sample week never starts out breaking a rule.
            var alreadyAssigned = plan
                .Where(p => p.Shift.AssignedEmployeeId == employee!.Id)
                .Select(p => p.Shift.Slot);
            var violations = rules.Evaluate(new AssignmentContext(employee!, shift.Slot, alreadyAssigned, settings));

            if (violations.Count == 0)
            {
                shift.AssignTo(employee!, now);
            }
            else
            {
                logger.LogWarning(
                    "Sample shift {Shift} left unassigned: {Violations}",
                    shift.Slot.Describe(),
                    string.Join(" ", violations.Select(v => v.Message)));
            }
        }

        // Seeding is not a user action: no audit entries or notifications.
        foreach (var (shift, _) in plan)
        {
            shift.ClearDomainEvents();
        }

        db.Employees.AddRange(employees);
        db.Shifts.AddRange(plan.Select(p => p.Shift));
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Seeded {EmployeeCount} employees and {ShiftCount} shifts for the week starting {WeekStart}.",
            employees.Length,
            plan.Count,
            weekStart);
    }
}
