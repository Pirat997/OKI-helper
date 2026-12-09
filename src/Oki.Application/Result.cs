namespace Oki.Application;

public enum ResultKind { Ok, NotFound, Invalid, Conflict, Forbidden, Unavailable }

public class Result<T>
{
    public ResultKind Kind { get; private init; }
    public T? Value { get; private init; }
    public string? Error { get; private init; }
    public Dictionary<string, string[]>? Errors { get; private init; }

    public static Result<T> Ok(T value) => new() { Kind = ResultKind.Ok, Value = value };
    public static Result<T> NotFound() => new() { Kind = ResultKind.NotFound };
    public static Result<T> Invalid(Dictionary<string, string[]> errors) => new() { Kind = ResultKind.Invalid, Errors = errors };
    public static Result<T> Conflict(string error) => new() { Kind = ResultKind.Conflict, Error = error };
    public static Result<T> Forbidden(string error) => new() { Kind = ResultKind.Forbidden, Error = error };
    public static Result<T> Unavailable(string error) => new() { Kind = ResultKind.Unavailable, Error = error };
}

public readonly record struct None;

