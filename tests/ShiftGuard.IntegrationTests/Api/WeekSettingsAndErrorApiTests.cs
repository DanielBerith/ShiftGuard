using System.Net;
using System.Net.Http.Json;
using System.Text;
using ShiftGuard.Application.Rosters;
using ShiftGuard.Application.Settings;

namespace ShiftGuard.IntegrationTests.Api;

public class WeekApiTests
{
    [Fact]
    public async Task Week_endpoints_accept_any_day_of_the_week()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var validation = await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-12-03/validation");
        var hours = await client.GetOkAsync<WeekHoursDto>("/api/weeks/2026-12-06/hours");

        Assert.Equal((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6)), (validation.WeekStart, validation.WeekEnd));
        Assert.Equal((validation.WeekStart, validation.WeekEnd), (hours.WeekStart, hours.WeekEnd));
    }

    [Fact]
    public async Task Changing_the_week_start_moves_the_week_boundaries()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        await (await client.PutAsJsonAsync("/api/settings", Limits(weekStartsOn: "Sunday"))).ExpectAsync(HttpStatusCode.OK);

        var validation = await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-12-03/validation");

        Assert.Equal((new DateOnly(2026, 11, 29), new DateOnly(2026, 12, 5)), (validation.WeekStart, validation.WeekEnd));
    }

    [Fact]
    public async Task Tightened_limits_show_up_as_violations_and_block_publishing()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "08:00", "16:00")).Id, nurse.Id);

        await (await client.PutAsJsonAsync("/api/settings", Limits(maxHoursPerDay: 6m))).ExpectAsync(HttpStatusCode.OK);

        var validation = await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-11-30/validation");
        Assert.Equal(["max-daily-hours"], validation.Violations.Select(v => v.Rule));
        var refused = await (await client.PostAsync("/api/weeks/2026-11-30/publish", null)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(("roster.not_valid", 1), (refused.Code(), refused.GetProperty("violations").GetArrayLength()));
    }

    [Fact]
    public async Task An_empty_week_can_be_published_and_then_takes_no_new_shifts()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var published = await (await client.PostAsync("/api/weeks/2026-11-30/publish", null)).ReadOkAsync<PublishedWeekDto>();
        var refused = await (await client.PostAsJsonAsync("/api/shifts", new { date = "2026-12-02", startTime = "08:00", endTime = "16:00", requiredRole = "Nurse" }))
            .ReadProblemAsync(HttpStatusCode.Conflict);

        Assert.Equal(0, published.ShiftCount);
        Assert.Equal("roster.week_published", refused.Code());
        Assert.True((await client.GetOkAsync<WeekValidationDto>("/api/weeks/2026-11-30/validation")).IsPublished);
        Assert.Equal("RosterPublished", Assert.Single(await client.AuditAsync()).Action);
    }

    [Theory]
    [InlineData("/api/weeks/2026-13-01/validation")]
    [InlineData("/api/weeks/not-a-date/hours")]
    public async Task An_invalid_date_in_the_route_is_a_bad_request(string url)
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        Assert.Equal("request.malformed", (await (await client.GetAsync(url)).ReadProblemAsync(HttpStatusCode.BadRequest)).Code());
    }

    internal static object Limits(decimal maxHoursPerDay = 12m, string weekStartsOn = "Monday")
        => new { maxHoursPerDay, maxHoursPerWeek = 48m, minRestHoursBetweenShifts = 11m, maxConsecutiveWorkingDays = 6, weekStartsOn };
}

public class SettingsAndAuditApiTests
{
    [Fact]
    public async Task Limits_start_at_the_defaults_and_can_be_changed()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var defaults = await client.GetOkAsync<RosterSettingsDto>("/api/settings");
        var changed = await (await client.PutAsJsonAsync("/api/settings", new
        {
            maxHoursPerDay = 10m,
            maxHoursPerWeek = 40m,
            minRestHoursBetweenShifts = 12.5m,
            maxConsecutiveWorkingDays = 5,
            weekStartsOn = "Saturday",
        })).ReadOkAsync<RosterSettingsDto>();

        Assert.Equal(new RosterSettingsDto(12m, 48m, 11m, 6, DayOfWeek.Monday), defaults);
        Assert.Equal(new RosterSettingsDto(10m, 40m, 12.5m, 5, DayOfWeek.Saturday), changed);
        Assert.Equal(changed, await client.GetOkAsync<RosterSettingsDto>("/api/settings"));
    }

    [Fact]
    public async Task Days_of_the_week_are_written_as_names()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        Assert.Contains("\"weekStartsOn\":\"Monday\"", await client.GetStringAsync("/api/settings"));
    }

    [Fact]
    public async Task Invalid_limits_are_rejected_and_the_old_ones_kept()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var invalid = await (await client.PutAsJsonAsync("/api/settings", WeekApiTests.Limits(maxHoursPerDay: 0m))).ReadProblemAsync(HttpStatusCode.BadRequest);
        var unknownDay = await (await client.PutAsJsonAsync("/api/settings", WeekApiTests.Limits(weekStartsOn: "Funday"))).ReadProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(("settings.invalid", "request.malformed"), (invalid.Code(), unknownDay.Code()));
        Assert.Equal(12m, (await client.GetOkAsync<RosterSettingsDto>("/api/settings")).MaxHoursPerDay);
    }

    [Fact]
    public async Task New_limits_apply_to_the_next_assignment()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");
        await (await client.PutAsJsonAsync("/api/settings", WeekApiTests.Limits(maxHoursPerDay: 6m))).ExpectAsync(HttpStatusCode.OK);

        var problem = await (await client.AssignAsync(shift.Id, nurse.Id)).ReadProblemAsync(HttpStatusCode.UnprocessableEntity);

        Assert.Equal(["max-daily-hours"], problem.Rules());
    }

    [Fact]
    public async Task The_audit_trail_can_be_filtered_by_shift_and_limited()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");
        var monday = await client.AssignOkAsync((await client.CreateShiftAsync("2026-11-30", "08:00", "16:00")).Id, nurse.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var tuesday = await client.AssignOkAsync((await client.CreateShiftAsync("2026-12-01", "08:00", "16:00")).Id, nurse.Id);

        var forMonday = await client.AuditAsync(monday.Id);
        var latest = await client.GetOkAsync<List<ShiftGuard.Application.Auditing.AuditEntryDto>>("/api/audit?take=1");

        Assert.Equal(monday.Id, Assert.Single(forMonday).EntityId);
        Assert.Equal(tuesday.Id, Assert.Single(latest).EntityId);
        Assert.Equal(api.Clock.GetUtcNow(), latest[0].OccurredAt);
    }
}

public class ErrorHandlingApiTests
{
    [Fact]
    public async Task Unreadable_json_is_explained()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var response = await client.PostAsync("/api/shifts", new StringContent("{ not json", Encoding.UTF8, "application/json"));

        Assert.Equal("request.malformed", (await response.ReadProblemAsync(HttpStatusCode.BadRequest)).Code());
    }

    [Fact]
    public async Task Unknown_routes_get_a_problem_response()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var problem = await (await client.GetAsync("/api/nothing-here")).ReadProblemAsync(HttpStatusCode.NotFound);

        Assert.Equal(404, problem.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Problems_carry_a_trace_id_for_support()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var problem = await (await client.GetAsync($"/api/shifts/{Guid.NewGuid()}")).ReadProblemAsync(HttpStatusCode.NotFound);

        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task The_openapi_document_describes_the_endpoints_in_development()
    {
        await using var api = new ShiftGuardApiFactory(environment: "Development");
        using var client = api.CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json");

        Assert.Contains("/api/shifts/{id}/assignment", document);
        Assert.Contains("/api/weeks/{date}/publish", document);
    }

    [Fact]
    public async Task The_openapi_document_is_not_served_outside_development()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        await (await client.GetAsync("/openapi/v1.json")).ExpectAsync(HttpStatusCode.NotFound);
    }
}
