using Oki.Application;

namespace Oki.Api.Endpoints;

public static class ResultExtensions
{
    public static IResult ToHttp<T>(this Result<T> r, Func<T, IResult>? ok = null) => r.Kind switch
    {
        ResultKind.Ok => ok is null ? Results.Ok(r.Value) : ok(r.Value!),
        ResultKind.NotFound => Results.NotFound(),
        ResultKind.Invalid => Results.ValidationProblem(r.Errors!),
        ResultKind.Conflict => Results.Conflict(new { error = r.Error }),
        ResultKind.Forbidden => Results.Json(new { error = r.Error }, statusCode: StatusCodes.Status403Forbidden),
        ResultKind.Unavailable => Results.StatusCode(StatusCodes.Status502BadGateway),
        _ => throw new InvalidOperationException(),
    };

    public static IResult ToNoContent(this Result<None> r) => r.ToHttp(_ => Results.NoContent());
}
