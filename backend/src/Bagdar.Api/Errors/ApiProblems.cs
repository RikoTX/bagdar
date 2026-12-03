using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Errors;

/// <summary>Машинные коды ошибок в поле code ответа ProblemDetails (раздел 10).</summary>
public static class ProblemCodes
{
    public const string NotImplemented = "not_implemented";
    public const string Unauthenticated = "unauthenticated";
    public const string InvalidCredentials = "invalid_credentials";
    public const string ForbiddenRole = "forbidden_role";
    public const string ValidationFailed = "validation_failed";
    public const string NotFound = "not_found";
    public const string TooManyRequests = "too_many_requests";
    public const string EmailTaken = "email_taken";
    public const string NotApproved = "not_approved";
    public const string ApprovalStale = "approval_stale";
    public const string ChecklistIncomplete = "checklist_incomplete";
    public const string PlaceholderUnfilled = "placeholder_unfilled";
    public const string StatementMixed = "statement_mixed";
    public const string StatementForbidden = "statement_forbidden";
    public const string InvalidStatus = "invalid_status";
    public const string SelfChangeForbidden = "self_change_forbidden";
    public const string InvitationInvalid = "invitation_invalid";
    public const string InvalidPassword = "invalid_password";
    public const string InvalidFile = "invalid_file";
    public const string OutsideWindow = "outside_24h_window";
    public const string ChannelNotConfigured = "channel_not_configured";
    public const string ChannelNotConnected = "channel_not_connected";
    public const string ChannelSendFailed = "channel_send_failed";
    public const string ChannelTaken = "channel_taken";
    public const string LimitReached = "limit_reached";
    public const string CodeWordTaken = "code_word_taken";
}

/// <summary>Сборка ответов ProblemDetails с машинным кодом.</summary>
public static class ApiProblems
{
    public static ProblemDetails Create(HttpContext httpContext, int status, string code, string title)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["code"] = code;
        return problem;
    }

    public static async Task WriteAsync(HttpContext httpContext, int status, string code, string title)
    {
        httpContext.Response.StatusCode = status;
        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = Create(httpContext, status, code, title),
        });
    }
}
