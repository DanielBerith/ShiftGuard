using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ShiftGuard.Application.Auditing;
using ShiftGuard.Application.Employees;
using ShiftGuard.Application.Shifts;

namespace ShiftGuard.IntegrationTests.Api;

/// <summary>Typed helpers for driving the API. Failures print the response body to make broken tests easy to read.</summary>
internal static class ApiTestExtensions
{
    /// <summary>Matches the API's JSON settings (web defaults, enums as names).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task<T> PostCreatedAsync<T>(this HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        await response.ExpectAsync(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task<T> GetOkAsync<T>(this HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        return await response.ReadOkAsync<T>();
    }

    public static async Task<T> ReadOkAsync<T>(this HttpResponseMessage response)
    {
        await response.ExpectAsync(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task<JsonElement> ReadProblemAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        await response.ExpectAsync(expected);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    public static async Task ExpectAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            Assert.Fail(
                $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} returned {(int)response.StatusCode}, " +
                $"expected {(int)expected}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    public static string? Code(this JsonElement problem) => problem.GetProperty("code").GetString();

    public static List<string?> Rules(this JsonElement problem)
        => problem.GetProperty("violations").EnumerateArray().Select(v => v.GetProperty("rule").GetString()).ToList();

    public static Task<EmployeeDto> CreateEmployeeAsync(
        this HttpClient client,
        string name,
        string role = "Nurse",
        decimal contractedWeeklyHours = 38m)
        => client.PostCreatedAsync<EmployeeDto>("/api/employees", new { name, role, contractedWeeklyHours });

    public static Task<ShiftDto> CreateShiftAsync(
        this HttpClient client,
        string date,
        string startTime,
        string endTime,
        string requiredRole = "Nurse")
        => client.PostCreatedAsync<ShiftDto>("/api/shifts", new { date, startTime, endTime, requiredRole });

    public static Task<HttpResponseMessage> AssignAsync(this HttpClient client, Guid shiftId, Guid employeeId)
        => client.PutAsJsonAsync($"/api/shifts/{shiftId}/assignment", new { employeeId });

    public static async Task<ShiftDto> AssignOkAsync(this HttpClient client, Guid shiftId, Guid employeeId)
        => await (await client.AssignAsync(shiftId, employeeId)).ReadOkAsync<ShiftDto>();

    public static Task<List<ShiftDto>> ShiftsAsync(this HttpClient client, string from, string to)
        => client.GetOkAsync<List<ShiftDto>>($"/api/shifts?from={from}&to={to}");

    public static Task<List<AuditEntryDto>> AuditAsync(this HttpClient client, Guid? entityId = null)
        => client.GetOkAsync<List<AuditEntryDto>>(entityId is null ? "/api/audit" : $"/api/audit?entityId={entityId}");
}
