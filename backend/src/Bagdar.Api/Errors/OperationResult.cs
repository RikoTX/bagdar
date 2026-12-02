namespace Bagdar.Api.Errors;

/// <summary>Ошибка операции сервиса с машинным кодом для ProblemDetails.</summary>
public sealed record OperationError(int Status, string Code, string Title, IDictionary<string, string[]>? Errors = null)
{
    public static OperationError NotFound(string title) => new(StatusCodes.Status404NotFound, ProblemCodes.NotFound, title);

    public static OperationError Invalid(string field, string message) =>
        new(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, "Данные запроса не прошли проверку",
            new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Результат операции: значение или ошибка.</summary>
public sealed record OperationResult<T>(T? Value, OperationError? Error)
{
    public static implicit operator OperationResult<T>(T value) => new(value, null);

    public static implicit operator OperationResult<T>(OperationError error) => new(default, error);
}
