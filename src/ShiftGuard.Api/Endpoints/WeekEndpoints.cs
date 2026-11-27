using ShiftGuard.Api.Http;
using ShiftGuard.Application.Rosters;

namespace ShiftGuard.Api.Endpoints;

/// <summary>Week endpoints take any date and act on the roster week containing it (see the WeekStartsOn setting).</summary>
internal static class WeekEndpoints
{
    public static IEndpointRouteBuilder MapWeekEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/weeks/{date}").WithTags("Roster weeks");

        group.MapGet("/validation", async (DateOnly date, RosterService service, CancellationToken ct)
                => TypedResults.Ok(await service.ValidateWeekAsync(date, ct)))
            .WithSummary("Every rule violation and uncovered shift in the week");

        group.MapPost("/publish", async (DateOnly date, RosterService service, CancellationToken ct)
                => (await service.PublishWeekAsync(date, ct)).Match(published => TypedResults.Ok(published)))
            .WithSummary("Publish the week; only allowed when validation is clean")
            .Produces<PublishedWeekDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/hours", async (DateOnly date, RosterService service, CancellationToken ct)
                => TypedResults.Ok(await service.GetWeeklyHoursAsync(date, ct)))
            .WithSummary("Hours per employee, split into regular and overtime");

        return api;
    }
}
