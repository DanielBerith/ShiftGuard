using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ShiftGuard.Application.Auditing;
using ShiftGuard.Application.Employees;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Application.Shifts;

namespace ShiftGuard.IntegrationTests;

public class RosterWorkflowTests
{
    [Fact]
    public async Task A_week_is_built_checked_published_and_locked_through_the_api()
    {
        await using var factory = new ShiftGuardApiFactory();
        using var client = factory.CreateClient();

        // People in two roles. The care assistant's tiny contract makes overtime visible later.
        var nurseA = await Created<EmployeeDto>(client, "/api/employees", new { name = "Test Nurse A", role = "Nurse", contractedWeeklyHours = 37.5m });
        var nurseB = await Created<EmployeeDto>(client, "/api/employees", new { name = "Test Nurse B", role = "Nurse", contractedWeeklyHours = 30m });
        var carerA = await Created<EmployeeDto>(client, "/api/employees", new { name = "Test Care Assistant A", role = "Care Assistant", contractedWeeklyHours = 4m });

        // Shifts in the week Mon 30 Nov - Sun 6 Dec 2026, which crosses a month end. The first crosses midnight.
        var night = await Created<ShiftDto>(client, "/api/shifts", new { date = "2026-11-30", startTime = "22:00", endTime = "06:00", requiredRole = "Nurse" });
        var tuesdayLate = await Created<ShiftDto>(client, "/api/shifts", new { date = "2026-12-01", startTime = "14:00", endTime = "22:00", requiredRole = "Nurse" });
        var careDay = await Created<ShiftDto>(client, "/api/shifts", new { date = "2026-12-02", startTime = "08:00", endTime = "16:00", requiredRole = "Care Assistant" });

        Assert.Null(night.AssignedEmployeeId);
        Assert.True(night.CrossesMidnight);
        Assert.Equal((new DateOnly(2026, 12, 1), 8m), (night.EndDate, night.Hours));

        // A valid assignment is saved.
        await Expect(HttpStatusCode.OK, await client.PutAsJsonAsync($"/api/shifts/{night.Id}/assignment", new { employeeId = nurseA.Id }));

        // Only 8h rest after the night shift ends at 06:00 on 1 Dec: rejected, with the broken rule listed.
        var tooLittleRest = await Problem(HttpStatusCode.UnprocessableEntity, await client.PutAsJsonAsync($"/api/shifts/{tuesdayLate.Id}/assignment", new { employeeId = nurseA.Id }));
        Assert.Equal("assignment.breaks_rules", tooLittleRest.GetProperty("code").GetString());
        Assert.Equal(["minimum-rest"], RulesIn(tooLittleRest));
        Assert.Contains("only get 8h rest", tooLittleRest.GetProperty("violations")[0].GetProperty("message").GetString());

        // A nurse cannot take a care assistant shift.
        var wrongRole = await Problem(HttpStatusCode.UnprocessableEntity, await client.PutAsJsonAsync($"/api/shifts/{careDay.Id}/assignment", new { employeeId = nurseA.Id }));
        Assert.Equal(["role-match"], RulesIn(wrongRole));

        // Rejected assignments were not saved: the week has two uncovered shifts and no violations.
        var draft = await Ok<WeekValidationDto>(client, "/api/weeks/2026-12-02/validation");
        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6)), (draft.WeekStart, draft.WeekEnd));
        Assert.False(draft.IsValid);
        Assert.Empty(draft.Violations);
        Assert.Equal(new HashSet<Guid> { tuesdayLate.Id, careDay.Id }, draft.UncoveredShifts.Select(s => s.Id).ToHashSet());

        // Publishing is refused while anything is uncovered.
        var notReady = await Problem(HttpStatusCode.UnprocessableEntity, await client.PostAsync("/api/weeks/2026-11-30/publish", null));
        Assert.Equal(2, notReady.GetProperty("uncoveredShifts").GetArrayLength());

        // Cover the gaps, then the week is clean.
        await Expect(HttpStatusCode.OK, await client.PutAsJsonAsync($"/api/shifts/{tuesdayLate.Id}/assignment", new { employeeId = nurseB.Id }));
        await Expect(HttpStatusCode.OK, await client.PutAsJsonAsync($"/api/shifts/{careDay.Id}/assignment", new { employeeId = carerA.Id }));
        Assert.True((await Ok<WeekValidationDto>(client, "/api/weeks/2026-11-30/validation")).IsValid);

        // Publish an hour later.
        factory.Clock.Advance(TimeSpan.FromHours(1));
        var publishResponse = await client.PostAsync("/api/weeks/2026-12-06/publish", null);
        await Expect(HttpStatusCode.OK, publishResponse);
        var published = (await publishResponse.Content.ReadFromJsonAsync<PublishedWeekDto>())!;
        Assert.Equal((3, factory.Clock.GetUtcNow()), (published.ShiftCount, published.PublishedAt));

        // Published shifts are locked, and the week cannot gain shifts or be published twice.
        await Expect(HttpStatusCode.Conflict, await client.DeleteAsync($"/api/shifts/{night.Id}/assignment"));
        await Expect(HttpStatusCode.Conflict, await client.PutAsJsonAsync($"/api/shifts/{tuesdayLate.Id}/assignment", new { employeeId = nurseA.Id }));
        await Expect(HttpStatusCode.Conflict, await client.PutAsJsonAsync($"/api/shifts/{night.Id}", new { date = "2026-11-30", startTime = "21:00", endTime = "05:00", requiredRole = "Nurse" }));
        await Expect(HttpStatusCode.Conflict, await client.DeleteAsync($"/api/shifts/{careDay.Id}"));
        await Expect(HttpStatusCode.Conflict, await client.PostAsJsonAsync("/api/shifts", new { date = "2026-12-03", startTime = "08:00", endTime = "16:00", requiredRole = "Nurse" }));
        await Expect(HttpStatusCode.Conflict, await client.PostAsync("/api/weeks/2026-11-30/publish", null));
        Assert.True((await Ok<ShiftDto>(client, $"/api/shifts/{night.Id}")).IsPublished);

        // Hours: the care assistant worked 8h against a 4h contract.
        var hours = await Ok<WeekHoursDto>(client, "/api/weeks/2026-11-30/hours");
        var carerHours = Assert.Single(hours.Employees, e => e.EmployeeId == carerA.Id);
        Assert.Equal((8m, 4m, 4m), (carerHours.TotalHours, carerHours.RegularHours, carerHours.OvertimeHours));
        Assert.Equal(8m, Assert.Single(hours.Employees, e => e.EmployeeId == nurseA.Id).TotalHours);

        // Audit: one entry per saved assignment and one for the publish, newest first. Rejections leave no trace.
        var audit = await Ok<List<AuditEntryDto>>(client, "/api/audit");
        Assert.Equal(["RosterPublished", "ShiftAssigned", "ShiftAssigned", "ShiftAssigned"], audit.Select(a => a.Action));
        Assert.Equal(published.Id, audit[0].EntityId);
        Assert.Contains(audit, a => a.Description == "Test Nurse A assigned to Mon 2026-11-30 22:00-06:00.");
    }

    private static async Task<T> Created<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        await Expect(HttpStatusCode.Created, response);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<T> Ok<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        await Expect(HttpStatusCode.OK, response);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<JsonElement> Problem(HttpStatusCode expected, HttpResponseMessage response)
    {
        await Expect(expected, response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    private static async Task Expect(HttpStatusCode expected, HttpResponseMessage response)
    {
        if (response.StatusCode != expected)
        {
            Assert.Fail($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} returned {(int)response.StatusCode}, expected {(int)expected}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    private static List<string?> RulesIn(JsonElement problem)
        => problem.GetProperty("violations").EnumerateArray().Select(v => v.GetProperty("rule").GetString()).ToList();
}
