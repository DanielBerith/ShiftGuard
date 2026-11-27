using ShiftGuard.Application.Auditing;
using ShiftGuard.Application.Settings;

namespace ShiftGuard.Api.Endpoints;

internal static class SettingsAndAuditEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/settings").WithTags("Settings");

        group.MapGet("/", async (SettingsService service, CancellationToken ct)
                => TypedResults.Ok(await service.GetAsync(ct)))
            .WithSummary("Current rule limits");

        group.MapPut("/", async (RosterSettingsRequest request, SettingsService service, CancellationToken ct)
                => TypedResults.Ok(await service.UpdateAsync(request, ct)))
            .WithSummary("Change rule limits")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return api;
    }

    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/audit", async (Guid? entityId, int? take, AuditService service, CancellationToken ct)
                => TypedResults.Ok(await service.ListAsync(entityId, take, ct)))
            .WithTags("Audit")
            .WithSummary("Audit entries, newest first; filter by shift or roster week id");

        return api;
    }
}
