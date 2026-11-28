namespace SmartSupport.Domain.Common;

public readonly record struct Error(string Code, string Message)
{
    public static readonly Error None = new(string.Empty, string.Empty);
    public static Error NotFound(string what) => new("not_found", $"{what} não encontrado.");
    public static Error Validation(string message) => new("validation", message);
}

/// <summary>Result pattern: fluxos de negócio esperados não usam exceções.</summary>
public sealed class Result<T>
{
    private Result(T? value, Error error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }
    public Error Error { get; }
    public bool IsSuccess => Error == Error.None;

    public static Result<T> Success(T value) => new(value, Error.None);
    public static Result<T> Failure(Error error) => new(default, error);

    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure(error);
}
