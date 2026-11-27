using ShiftGuard.Api.Http;
using ShiftGuard.Application.Employees;

namespace ShiftGuard.Api.Endpoints;

internal static class EmployeeEndpoints
{
    public static IEndpointRouteBuilder MapEmployeeEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/employees").WithTags("Employees");

        group.MapGet("/", async (EmployeeService service, CancellationToken ct)
                => TypedResults.Ok(await service.ListAsync(ct)))
            .WithSummary("List employees");

        group.MapGet("/{id:guid}", async (Guid id, EmployeeService service, CancellationToken ct)
                => (await service.GetAsync(id, ct)).Match(employee => TypedResults.Ok(employee)))
            .WithName("GetEmployee")
            .WithSummary("Get one employee")
            .Produces<EmployeeDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (EmployeeRequest request, EmployeeService service, CancellationToken ct) =>
            {
                var employee = await service.CreateAsync(request, ct);
                return TypedResults.CreatedAtRoute(employee, "GetEmployee", new { id = employee.Id });
            })
            .WithSummary("Create an employee")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/{id:guid}", async (Guid id, EmployeeRequest request, EmployeeService service, CancellationToken ct)
                => (await service.UpdateAsync(id, request, ct)).Match(employee => TypedResults.Ok(employee)))
            .WithSummary("Edit an employee")
            .Produces<EmployeeDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }
}
