using System.Text.Json.Serialization;
using ShiftGuard.Api.Endpoints;
using ShiftGuard.Api.Http;
using ShiftGuard.Application;
using ShiftGuard.Infrastructure;
using ShiftGuard.Infrastructure.Seeding;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Malformed requests (missing fields, unreadable JSON, bad route values) are explained by ApiExceptionHandler
// in every environment, not only in Development where ASP.NET throws for them by default.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var api = app.MapGroup("/api");
api.MapEmployeeEndpoints();
api.MapShiftEndpoints();
api.MapWeekEndpoints();
api.MapSettingsEndpoints();
api.MapAuditEndpoints();

await app.Services.InitialiseDatabaseAsync();
await app.RunAsync();

/// <summary>Exposed so the integration tests can host the API with WebApplicationFactory.</summary>
public partial class Program;
