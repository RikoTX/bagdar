using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// База для контроллеров модулей из раздела 10 ТЗ. Эндпоинты объявлены по контракту,
/// а пока не реализованы, честно отвечают 501 с кодом not_implemented и ID требований.
/// </summary>
[ApiController]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status501NotImplemented, "application/problem+json")]
public abstract class ModuleControllerBase : ControllerBase
{
    /// <summary>Ответ для эндпоинта, который объявлен по ТЗ, но ещё не реализован.</summary>
    protected ObjectResult NotImplementedYet(params string[] requirements)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status501NotImplemented,
            Title = "Эндпоинт объявлен, но ещё не реализован",
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = "not_implemented";
        problem.Extensions["requirements"] = requirements;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status501NotImplemented,
            ContentTypes = { "application/problem+json" },
        };
    }
}
