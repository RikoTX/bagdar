using Bagdar.Api.Auth;
using Bagdar.Api.Errors;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// База для контроллеров модулей из раздела 10 ТЗ. Эндпоинты объявлены по контракту,
/// а пока не реализованы, честно отвечают 501 с кодом not_implemented и ID требований.
/// </summary>
[ApiController]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status501NotImplemented, "application/problem+json")]
public abstract class ModuleControllerBase : ControllerBase
{
    /// <summary>Ответ для эндпоинта, который объявлен по ТЗ, но ещё не реализован.</summary>
    protected ObjectResult NotImplementedYet(params string[] requirements)
    {
        var problem = ApiProblems.Create(
            HttpContext,
            StatusCodes.Status501NotImplemented,
            ProblemCodes.NotImplemented,
            "Эндпоинт объявлен, но ещё не реализован");
        problem.Extensions["requirements"] = requirements;
        return ProblemResult(problem);
    }

    /// <summary>Ошибка в формате ProblemDetails с машинным кодом.</summary>
    protected ObjectResult CodedProblem(int status, string code, string title) =>
        ProblemResult(ApiProblems.Create(HttpContext, status, code, title));

    /// <summary>Ошибки валидации входа (FluentValidation) с кодом validation_failed.</summary>
    protected ObjectResult ValidationFailed(ValidationResult validation)
    {
        var problem = new ValidationProblemDetails(validation.ToDictionary())
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Данные запроса не прошли проверку",
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = ProblemCodes.ValidationFailed;
        return ProblemResult(problem);
    }

    /// <summary>Ошибка операции сервиса в формате ProblemDetails.</summary>
    protected ObjectResult Problem(OperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Errors is null)
        {
            return CodedProblem(error.Status, error.Code, error.Title);
        }

        var problem = new ValidationProblemDetails(error.Errors)
        {
            Status = error.Status,
            Title = error.Title,
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = error.Code;
        return ProblemResult(problem);
    }

    /// <summary>Пользователь из сессии. Эндпоинты без входа его не вызывают.</summary>
    protected Guid CurrentUserId => User.GetUserId() ?? throw new InvalidOperationException("В сессии нет пользователя");

    /// <summary>200 со значением или ошибка операции в формате ProblemDetails.</summary>
    protected IActionResult Respond<T>(OperationResult<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Error is { } error ? Problem(error) : Ok(result.Value);
    }

    private static ObjectResult ProblemResult(ProblemDetails problem) => new(problem)
    {
        StatusCode = problem.Status,
        ContentTypes = { "application/problem+json" },
    };
}
