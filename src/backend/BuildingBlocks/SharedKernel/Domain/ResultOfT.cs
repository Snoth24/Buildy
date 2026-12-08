namespace Buildy.BuildingBlocks.SharedKernel.Domain;

public sealed class Result<T>
{
    private Result(bool isSuccess, T? value, Error? error)
    {
        if (isSuccess == (error is not null))
        {
            throw new ArgumentException("A result must contain either a value or an error.");
        }

        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public T? Value { get; }

    public Error? Error { get; }

    public static Result<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Result<T>(true, value, null);
    }

    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<T>(false, default, error);
    }
}
