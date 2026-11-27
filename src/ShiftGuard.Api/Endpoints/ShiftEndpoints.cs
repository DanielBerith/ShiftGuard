using ShiftGuard.Api.Http;
using ShiftGuard.Application.Shifts;

namespace ShiftGuard.Api.Endpoints;

internal static class ShiftEndpoints
{
    public static IEndpointRouteBuilder MapShiftEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/shifts").WithTags("Shifts");

        group.MapGet("/", async (DateOnly from, DateOnly to, ShiftService service, CancellationToken ct)
                => (await service.ListAsync(from, to, ct)).Match(shifts => TypedResults.Ok(shifts)))
            .WithSummary("List shifts starting between two dates (inclusive)")
            .Produces<IReadOnlyList<ShiftDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{id:guid}", async (Guid id, ShiftService service, CancellationToken ct)
                => (await service.GetAsync(id, ct)).Match(shift => TypedResults.Ok(shift)))
            .WithName("GetShift")
            .WithSummary("Get one shift")
            .Produces<ShiftDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (ShiftRequest request, ShiftService service, CancellationToken ct)
                => (await service.CreateAsync(request, ct))
                    .Match(shift => TypedResults.CreatedAtRoute(shift, "GetShift", new { id = shift.Id })))
            .WithSummary("Create an unassigned shift")
            .Produces<ShiftDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", async (Guid id, ShiftRequest request, ShiftService service, CancellationToken ct)
                => (await service.UpdateAsync(id, request, ct)).Match(shift => TypedResults.Ok(shift)))
            .WithSummary("Edit a shift (re-checks the rules if someone is assigned)")
            .Produces<ShiftDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{id:guid}", async (Guid id, ShiftService service, CancellationToken ct)
                => (await service.DeleteAsync(id, ct)).Match(() => TypedResults.NoContent()))
            .WithSummary("Delete a shift")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}/assignment", async (Guid id, AssignEmployeeRequest request, ShiftService service, CancellationToken ct)
                => (await service.AssignAsync(id, request, ct)).Match(shift => TypedResults.Ok(shift)))
            .WithSummary("Assign or reassign an employee; rejected with every broken rule")
            .Produces<ShiftDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{id:guid}/assignment", async (Guid id, ShiftService service, CancellationToken ct)
                => (await service.UnassignAsync(id, ct)).Match(shift => TypedResults.Ok(shift)))
            .WithSummary("Unassign the employee from a shift")
            .Produces<ShiftDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }
}
