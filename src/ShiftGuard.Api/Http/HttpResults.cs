using ShiftGuard.Application.Common;

namespace ShiftGuard.Api.Http;

/// <summary>Maps application results to HTTP. The only translation layer between use cases and status codes.</summary>
internal static class HttpResults
{
    public static IResult Match<T>(this Result<T> result, Func<T, IResult> onSuccess)
        => result.IsSuccess ? onSuccess(result.Value) : result.Error!.ToProblem();

    public static IResult Match(this Result result, Func<IResult> onSuccess)
        => result.IsSuccess ? onSuccess() : result.Error!.ToProblem();

    public static IResult ToProblem(this Error error)
    {
        var (status, title) = error.Kind switch
        {
            ErrorKind.Validation => (StatusCodes.Status400BadRequest, "Invalid request"),
            ErrorKind.NotFound => (StatusCodes.Status404NotFound, "Not found"),
            ErrorKind.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
            ErrorKind.RuleViolation => (StatusCodes.Status422UnprocessableEntity, "Roster check failed"),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error"),
        };

        var extensions = new Dictionary<string, object?>(error.Extensions) { ["code"] = error.Code };
        return TypedResults.Problem(detail: error.Message, statusCode: status, title: title, extensions: extensions);
    }
}
