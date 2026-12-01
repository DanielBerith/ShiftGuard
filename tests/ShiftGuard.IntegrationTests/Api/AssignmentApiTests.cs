using System.Net;

namespace ShiftGuard.IntegrationTests.Api;

/// <summary>Each rule reached through HTTP with the seed limits (12h/day, 48h/week, 11h rest, 6 days in a row).</summary>
public class AssignmentApiTests
{
    [Fact]
    public async Task Double_booking_is_refused()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "22:00", "06:00")).Id, nurse.Id);
        var early = await client.CreateShiftAsync("2026-12-01", "05:00", "09:00");

        var problem = await (await client.AssignAsync(early.Id, nurse.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Contains("no-overlapping-shifts", problem.Rules());
    }

    [Fact]
    public async Task Too_many_hours_in_one_day_are_refused()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "00:00", "07:00")).Id, nurse.Id);
        var evening = await client.CreateShiftAsync("2026-11-30", "18:00", "00:00"); // 11h rest, 13h on the day

        var problem = await (await client.AssignAsync(evening.Id, nurse.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal(["max-daily-hours"], problem.Rules());
    }

    [Fact]
    public async Task Too_many_hours_in_one_week_are_refused()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        foreach (var date in new[] { "2026-11-30", "2026-12-01", "2026-12-02", "2026-12-03" })
        {
            await client.AssignOkAsync((await client.CreateShiftAsync(date, "08:00", "18:00")).Id, nurse.Id);
        }

        var friday = await client.CreateShiftAsync("2026-12-04", "08:00", "18:00");
        var problem = await (await client.AssignAsync(friday.Id, nurse.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal(["max-weekly-hours"], problem.Rules());
        Assert.Contains("50h", problem.GetProperty("violations")[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_seventh_day_in_a_row_across_a_week_and_month_boundary_is_refused()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        foreach (var date in new[] { "2026-11-25", "2026-11-26", "2026-11-27", "2026-11-28", "2026-11-29", "2026-11-30" })
        {
            await client.AssignOkAsync((await client.CreateShiftAsync(date, "08:00", "16:00")).Id, nurse.Id);
        }

        var tuesday = await client.CreateShiftAsync("2026-12-01", "08:00", "16:00");
        var problem = await (await client.AssignAsync(tuesday.Id, nurse.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal(["max-consecutive-days"], problem.Rules());
        Assert.Equal(7, problem.GetProperty("violations")[0].GetProperty("shiftIds").GetArrayLength());
    }

    [Fact]
    public async Task Reassigning_records_both_people_in_the_audit()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var (first, second) = (await client.CreateEmployeeAsync("Test Nurse A"), await client.CreateEmployeeAsync("Test Nurse B"));
        var shift = await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "08:00", "16:00")).Id, first.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var reassigned = await client.AssignOkAsync(shift.Id, second.Id);

        Assert.Equal(second.Id, reassigned.AssignedEmployeeId);
        var latest = (await client.AuditAsync(shift.Id))[0];
        Assert.Equal(("ShiftReassigned", "Mon 2026-11-30 08:00-16:00 reassigned from Test Nurse A to Test Nurse B."), (latest.Action, latest.Description));
    }

    [Fact]
    public async Task Unassigning_frees_the_shift_and_is_audited()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var shift = await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "08:00", "16:00")).Id, nurse.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var freed = await (await client.DeleteAsync($"/api/shifts/{shift.Id}/assignment")).ReadOkAsync<ShiftGuard.Application.Shifts.ShiftDto>();

        Assert.Null(freed.AssignedEmployeeId);
        Assert.Equal("Test Nurse A removed from Mon 2026-11-30 08:00-16:00.", (await client.AuditAsync(shift.Id))[0].Description);
        Assert.Single((await client.GetOkAsync<ShiftGuard.Application.Rosters.WeekValidationDto>("/api/weeks/2026-11-30/validation")).UncoveredShifts);
    }

    [Fact]
    public async Task Assigning_the_same_person_twice_is_harmless()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");

        await client.AssignOkAsync(shift.Id, nurse.Id);
        await client.AssignOkAsync(shift.Id, nurse.Id);

        Assert.Single(await client.AuditAsync());
    }

    [Fact]
    public async Task The_employee_and_the_shift_must_both_exist()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");

        var noShift = await (await client.AssignAsync(Guid.NewGuid(), nurse.Id)).ReadProblemAsync(HttpStatusCode.NotFound);
        var noEmployee = await (await client.AssignAsync(shift.Id, Guid.NewGuid())).ReadProblemAsync(HttpStatusCode.NotFound);

        Assert.Equal(("shift.not_found", "employee.not_found"), (noShift.Code(), noEmployee.Code()));
    }
}
