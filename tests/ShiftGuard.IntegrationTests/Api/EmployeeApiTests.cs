using System.Net;
using System.Net.Http.Json;
using ShiftGuard.Application.Employees;

namespace ShiftGuard.IntegrationTests.Api;

public class EmployeeApiTests
{
    [Fact]
    public async Task A_created_employee_can_be_fetched_from_its_location()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var response = await client.PostAsJsonAsync("/api/employees", new { name = "Test Nurse A", role = "Nurse", contractedWeeklyHours = 37.5m });

        await response.ExpectAsync(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<EmployeeDto>())!;
        Assert.Equal(("Test Nurse A", "Nurse", 37.5m), (created.Name, created.Role, created.ContractedWeeklyHours));
        Assert.Equal(created, await (await client.GetAsync(response.Headers.Location)).ReadOkAsync<EmployeeDto>());
    }

    [Fact]
    public async Task Employees_are_listed_by_name()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        await client.CreateEmployeeAsync("Test Nurse C");
        await client.CreateEmployeeAsync("Test Nurse A");
        await client.CreateEmployeeAsync("Test Nurse B");

        var listed = await client.GetOkAsync<List<EmployeeDto>>("/api/employees");

        Assert.Equal(["Test Nurse A", "Test Nurse B", "Test Nurse C"], listed.Select(e => e.Name));
    }

    [Fact]
    public async Task Editing_replaces_the_details()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var employee = await client.CreateEmployeeAsync("Test Nurse A");

        var updated = await (await client.PutAsJsonAsync(
            $"/api/employees/{employee.Id}",
            new { name = "Test Doctor A", role = "Doctor", contractedWeeklyHours = 20m })).ReadOkAsync<EmployeeDto>();

        Assert.Equal(new EmployeeDto(employee.Id, "Test Doctor A", "Doctor", 20m), updated);
        Assert.Equal(updated, await client.GetOkAsync<EmployeeDto>($"/api/employees/{employee.Id}"));
    }

    [Fact]
    public async Task An_unknown_employee_is_not_found()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();
        var id = Guid.NewGuid();

        var get = await (await client.GetAsync($"/api/employees/{id}")).ReadProblemAsync(HttpStatusCode.NotFound);
        var put = await (await client.PutAsJsonAsync($"/api/employees/{id}", new { name = "Test", role = "Nurse", contractedWeeklyHours = 1 }))
            .ReadProblemAsync(HttpStatusCode.NotFound);

        Assert.Equal(("employee.not_found", "employee.not_found"), (get.Code(), put.Code()));
        Assert.Contains(id.ToString(), get.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("", "Nurse", 38, "employee.name_required")]
    [InlineData("Test Nurse A", " ", 38, "role.required")]
    [InlineData("Test Nurse A", "Nurse", 200, "employee.contracted_hours_out_of_range")]
    public async Task Invalid_details_are_rejected_with_a_code(string name, string role, int hours, string code)
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var problem = await (await client.PostAsJsonAsync("/api/employees", new { name, role, contractedWeeklyHours = hours }))
            .ReadProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal(code, problem.Code());
        Assert.Empty(await client.GetOkAsync<List<EmployeeDto>>("/api/employees"));
    }

    [Fact]
    public async Task Missing_fields_are_named_in_the_error()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var problem = await (await client.PostAsJsonAsync("/api/employees", new { name = "Test Nurse A" }))
            .ReadProblemAsync(HttpStatusCode.BadRequest);

        Assert.Equal("request.malformed", problem.Code());
        Assert.Contains("role", problem.GetProperty("detail").GetString());
    }
}
