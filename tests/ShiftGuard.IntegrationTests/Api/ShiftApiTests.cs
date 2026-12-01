using System.Net;
using System.Net.Http.Json;
using ShiftGuard.Application.Shifts;

namespace ShiftGuard.IntegrationTests.Api;

public class ShiftApiTests
{
    [Fact]
    public async Task A_created_night_shift_reports_when_it_ends_and_can_be_fetched()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/shifts", new { date = "2026-12-31", startTime = "19:00", endTime = "07:30", requiredRole = "Nurse" });

        await response.ExpectAsync(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<ShiftDto>())!;
        Assert.Equal((new DateOnly(2027, 1, 1), true, 12.5m), (created.EndDate, created.CrossesMidnight, created.Hours));
        Assert.Equal((false, (Guid?)null), (created.IsPublished, created.AssignedEmployeeId));
        Assert.Equal(created, await (await client.GetAsync(response.Headers.Location)).ReadOkAsync<ShiftDto>());
    }

    [Fact]
    public async Task Shifts_are_listed_by_the_day_they_start()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        await client.CreateShiftAsync("2026-11-29", "22:00", "06:00");
        var monday = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");
        var sundayNight = await client.CreateShiftAsync("2026-12-06", "22:00", "06:00");

        var listed = await client.ShiftsAsync("2026-11-30", "2026-12-06");

        Assert.Equal([monday.Id, sundayNight.Id], listed.Select(s => s.Id));
    }

    [Fact]
    public async Task The_listing_range_must_be_complete_and_in_order()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var backwards = await (await client.GetAsync("/api/shifts?from=2026-12-06&to=2026-11-30")).ReadProblemAsync(HttpStatusCode.BadRequest);
        var missingEnd = await (await client.GetAsync("/api/shifts?from=2026-11-30")).ReadProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(("date_range.invalid", "request.malformed"), (backwards.Code(), missingEnd.Code()));
    }

    [Fact]
    public async Task An_unassigned_shift_can_be_edited_freely()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");

        var updated = await (await client.PutAsJsonAsync($"/api/shifts/{shift.Id}", new { date = "2026-12-01", startTime = "20:00", endTime = "08:00", requiredRole = "Care Assistant" }))
            .ReadOkAsync<ShiftDto>();

        Assert.Equal((new DateOnly(2026, 12, 1), 12m, "Care Assistant"), (updated.Date, updated.Hours, updated.RequiredRole));
    }

    [Fact]
    public async Task Editing_an_assigned_shift_into_a_clash_is_refused_and_nothing_changes()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "06:00", "14:00")).Id, nurse.Id);
        var tuesday = await client.AssignOkAsync((await client.CreateShiftAsync("2026-12-01", "08:00", "16:00")).Id, nurse.Id);

        // Moving Tuesday's shift onto Monday afternoon would overlap Monday's early shift.
        var problem = await (await client.PutAsJsonAsync($"/api/shifts/{tuesday.Id}", new { date = "2026-11-30", startTime = "13:00", endTime = "21:00", requiredRole = "Nurse" }))
            .ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal("shift.update_breaks_rules", problem.Code());
        Assert.Contains("no-overlapping-shifts", problem.Rules());
        var unchanged = await client.GetOkAsync<ShiftDto>($"/api/shifts/{tuesday.Id}");
        Assert.Equal((new DateOnly(2026, 12, 1), new TimeOnly(8, 0)), (unchanged.Date, unchanged.StartTime));
    }

    [Fact]
    public async Task Unknown_shifts_are_not_found_for_every_operation()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var id = Guid.NewGuid();
        var body = new { date = "2026-11-30", startTime = "08:00", endTime = "16:00", requiredRole = "Nurse" };

        var responses = new[]
        {
            await client.GetAsync($"/api/shifts/{id}"),
            await client.PutAsJsonAsync($"/api/shifts/{id}", body),
            await client.DeleteAsync($"/api/shifts/{id}"),
            await client.DeleteAsync($"/api/shifts/{id}/assignment"),
        };

        foreach (var response in responses)
        {
            Assert.Equal("shift.not_found", (await response.ReadProblemAsync(HttpStatusCode.NotFound)).Code());
        }
    }

    [Fact]
    public async Task A_deleted_shift_is_gone()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");

        await (await client.DeleteAsync($"/api/shifts/{shift.Id}")).ExpectAsync(HttpStatusCode.NoContent);

        await (await client.GetAsync($"/api/shifts/{shift.Id}")).ExpectAsync(HttpStatusCode.NotFound);
        Assert.Empty(await client.AuditAsync());
    }

    [Fact]
    public async Task Deleting_an_assigned_shift_is_audited_as_taking_the_employee_off_it()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var shift = await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "08:00", "16:00")).Id, nurse.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        await (await client.DeleteAsync($"/api/shifts/{shift.Id}")).ExpectAsync(HttpStatusCode.NoContent);

        Assert.Equal(["ShiftUnassigned", "ShiftAssigned"], (await client.AuditAsync(shift.Id)).Select(a => a.Action));
    }

    [Theory]
    [InlineData("08:00", "08:00", "shift.zero_length")]
    [InlineData("25:00", "08:00", "request.malformed")]
    [InlineData("8am", "16:00", "request.malformed")]
    public async Task Impossible_times_are_rejected(string start, string end, string code)
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var problem = await (await client.PostAsJsonAsync("/api/shifts", new { date = "2026-11-30", startTime = start, endTime = end, requiredRole = "Nurse" }))
            .ReadProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(code, problem.Code());
    }
}
