using System.Net;
using System.Net.Http.Json;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Application.Shifts;

namespace ShiftGuard.IntegrationTests.Api;

public class RosterWorkflowTests
{
    [Fact]
    public async Task A_week_is_built_checked_published_and_locked_through_the_api()
    {
        await using var factory = new ShiftGuardApiFactory();
        using var client = factory.CreateClient();

        // People in two roles. The care assistant's tiny contract makes overtime visible later.
        var nurseA = await client.CreateEmployeeAsync("Test Nurse A", "Nurse", 37.5m);
        var nurseB = await client.CreateEmployeeAsync("Test Nurse B", "Nurse", 30m);
        var carerA = await client.CreateEmployeeAsync("Test Care Assistant A", "Care Assistant", 4m);

        // Shifts in the week Mon 30 Nov - Sun 6 Dec 2026, which crosses a month end. The first crosses midnight.
        var night = await client.CreateShiftAsync("2026-11-30", "22:00", "06:00", "Nurse");
        var tuesdayLate = await client.CreateShiftAsync("2026-12-01", "14:00", "22:00", "Nurse");
        var careDay = await client.CreateShiftAsync("2026-12-02", "08:00", "16:00", "Care Assistant");

        Assert.Null(night.AssignedEmployeeId);
        Assert.True(night.CrossesMidnight);
        Assert.Equal((new DateOnly(2026, 12, 1), 8m), (night.EndDate, night.Hours));

        // A valid assignment is saved.
        await client.AssignOkAsync(night.Id, nurseA.Id);

        // Only 8h rest after the night shift ends at 06:00 on 1 Dec: rejected, with the broken rule listed.
        var tooLittleRest = await (await client.AssignAsync(tuesdayLate.Id, nurseA.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("assignment.breaks_rules", tooLittleRest.Code());
        Assert.Equal(["minimum-rest"], tooLittleRest.Rules());
        Assert.Contains("only get 8h rest", tooLittleRest.GetProperty("violations")[0].GetProperty("message").GetString());

        // A nurse cannot take a care assistant shift.
        var wrongRole = await (await client.AssignAsync(careDay.Id, nurseA.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(["role-match"], wrongRole.Rules());

        // Rejected assignments were not saved: the week has two uncovered shifts and no violations.
        var draft = await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-12-02/validation");
        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6)), (draft.WeekStart, draft.WeekEnd));
        Assert.False(draft.IsValid);
        Assert.Empty(draft.Violations);
        Assert.Equal(new HashSet<Guid> { tuesdayLate.Id, careDay.Id }, draft.UncoveredShifts.Select(s => s.Id).ToHashSet());

        // Publishing is refused while anything is uncovered.
        var notReady = await (await client.PostAsync("/api/weeks/2026-11-30/publish", null)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(2, notReady.GetProperty("uncoveredShifts").GetArrayLength());

        // Cover the gaps, then the week is clean.
        await client.AssignOkAsync(tuesdayLate.Id, nurseB.Id);
        await client.AssignOkAsync(careDay.Id, carerA.Id);
        Assert.True((await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-11-30/validation")).IsValid);

        // Publish an hour later.
        factory.Clock.Advance(TimeSpan.FromHours(1));
        var published = await (await client.PostAsync("/api/weeks/2026-12-06/publish", null)).ReadOkAsync<PublishedWeekDto>();
        Assert.Equal((3, factory.Clock.GetUtcNow()), (published.ShiftCount, published.PublishedAt));

        // Published shifts are locked, and the week cannot gain shifts or be published twice.
        await (await client.DeleteAsync($"/api/shifts/{night.Id}/assignment")).ExpectAsync(HttpStatusCode.Conflict);
        await (await client.AssignAsync(tuesdayLate.Id, nurseA.Id)).ExpectAsync(HttpStatusCode.Conflict);
        await (await client.PutAsJsonAsync($"/api/shifts/{night.Id}", new { date = "2026-11-30", startTime = "21:00", endTime = "05:00", requiredRole = "Nurse" }))
            .ExpectAsync(HttpStatusCode.Conflict);
        await (await client.DeleteAsync($"/api/shifts/{careDay.Id}")).ExpectAsync(HttpStatusCode.Conflict);
        await (await client.PostAsJsonAsync("/api/shifts", new { date = "2026-12-03", startTime = "08:00", endTime = "16:00", requiredRole = "Nurse" }))
            .ExpectAsync(HttpStatusCode.Conflict);
        await (await client.PostAsync("/api/weeks/2026-11-30/publish", null)).ExpectAsync(HttpStatusCode.Conflict);
        Assert.True((await client.GetOkAsync<ShiftDto>($"/api/shifts/{night.Id}")).IsPublished);

        // Hours: the care assistant worked 8h against a 4h contract.
        var hours = await client.GetOkAsync<WeekHoursDto>("/api/weeks/2026-11-30/hours");
        var carerHours = Assert.Single(hours.Employees, e => e.EmployeeId == carerA.Id);
        Assert.Equal((8m, 4m, 4m), (carerHours.TotalHours, carerHours.RegularHours, carerHours.OvertimeHours));
        Assert.Equal(8m, Assert.Single(hours.Employees, e => e.EmployeeId == nurseA.Id).TotalHours);

        // Audit: one entry per saved assignment and one for the publish, newest first. Rejections leave no trace.
        var audit = await client.AuditAsync();
        Assert.Equal(["RosterPublished", "ShiftAssigned", "ShiftAssigned", "ShiftAssigned"], audit.Select(a => a.Action));
        Assert.Equal(published.Id, audit[0].EntityId);
        Assert.Contains(audit, a => a.Description == "Test Nurse A assigned to Mon 2026-11-30 22:00-06:00.");
    }
}
