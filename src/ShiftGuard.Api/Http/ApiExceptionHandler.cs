using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShiftGuard.Domain.Common;

namespace ShiftGuard.Api.Http;

/// <summary>
/// Turns domain invariant failures and malformed requests into problem details.
/// Anything else falls through to the default 500 handling.
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainException { Kind: DomainErrorKind.Conflict } domain
                => Problem(StatusCodes.Status409Conflict, "Conflict", domain.Message, domain.Code),
            DomainException domain
                => Problem(StatusCodes.Status400BadRequest, "Invalid request", domain.Message, domain.Code),
            BadHttpRequestException badRequest
                => Problem(badRequest.StatusCode, "Bad request", Describe(badRequest), "request.malformed"),
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem,
        });
    }

    private static ProblemDetails Problem(int status, string title, string detail, string code)
        => new()
        {
            Status = status,
            Title = title,
            Detail = detail,
            Extensions = { ["code"] = code },
        };

    // The JSON error says which property was missing or malformed, which is what a client needs to fix the request.
    private static string Describe(BadHttpRequestException exception)
        => exception.InnerException is JsonException json ? $"{exception.Message} {json.Message}" : exception.Message;
}
