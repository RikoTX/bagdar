using Bagdar.Domain.Members;
using Microsoft.AspNetCore.Authorization;

namespace Bagdar.Api.Auth;

/// <summary>
/// Политики прав по матрице раздела 3 ТЗ, расширенной профессиями (ROLE-06). Сервер проверяет их на каждом эндпоинте (ROLE-02, NFR-07).
/// Владелец (предприниматель) может всё. Остальные — только инструменты своей профессии.
/// Агент — не пользователь с паролем и в эти политики не входит.
/// </summary>
public static class Policies
{
    /// <summary>Профиль бизнеса, товары, цены, график: изменение.</summary>
    public const string ManageBusiness = "business.manage";

    /// <summary>Подключение каналов, пользователи, лимиты.</summary>
    public const string ManageChannelsUsersLimits = "channels-users-limits.manage";

    /// <summary>Инструкции продаж и кризиса: редактировать и утверждать версию.</summary>
    public const string ManagePlaybooks = "playbooks.manage";

    /// <summary>Инструкции: предложить новую версию (маркетолог предлагает правки, таблица 3).</summary>
    public const string ProposePlaybook = "playbooks.propose";

    /// <summary>Запуск инструментов анализа.</summary>
    public const string RunAnalysis = "analysis.run";

    /// <summary>Подтверждение результата анализа.</summary>
    public const string ApproveAnalysis = "analysis.approve";

    /// <summary>Скачивание подтверждённого результата.</summary>
    public const string DownloadAnalysis = "analysis.download";

    /// <summary>Контент-план и карточки публикаций: утвердить.</summary>
    public const string ApproveContent = "content.approve";

    /// <summary>Ручной ответ клиенту, пауза агента в диалоге.</summary>
    public const string ReplyToCustomer = "conversations.reply";

    /// <summary>Отметка оплаты, записи или отказа.</summary>
    public const string MarkSale = "sales.mark";

    /// <summary>Кризис: открыть инцидент.</summary>
    public const string OpenIncident = "incidents.open";

    /// <summary>Кризис: утвердить ответ.</summary>
    public const string ApproveCrisisResponse = "incidents.approve-response";

    /// <summary>Помощник: вопросы агенту от команды.</summary>
    public const string UseAssistant = "assistant.use";

    /// <summary>Журнал действий и расходы: просмотр.</summary>
    public const string ViewAuditLog = "audit-log.view";

    /// <summary>Расходы на публикации и кампании: внести и удалить ошибочный (6.12).</summary>
    public const string ManageExpenses = "expenses.manage";

    /// <summary>Недельный отчёт и таблица CPA: просмотр (6.12).</summary>
    public const string ViewReports = "reports.view";

    /// <summary>Очередь проверки: открыть (каждый видит в ней то, что может утвердить).</summary>
    public const string ViewReviewQueue = "review-queue.view";

    /// <summary>Список команды: менеджеру — чтобы видеть диалоги по продавцам.</summary>
    public const string ViewTeam = "team.view";

    private const BusinessRole Owner = BusinessRole.Owner;
    private const BusinessRole Manager = BusinessRole.Manager;
    private const BusinessRole Marketer = BusinessRole.Marketer;
    private const BusinessRole Targetologist = BusinessRole.Targetologist;
    private const BusinessRole Seller = BusinessRole.Seller;

    private static readonly Dictionary<string, BusinessRole[]> Matrix = new()
    {
        [ManageBusiness] = [Owner],
        [ManageChannelsUsersLimits] = [Owner],
        [ManagePlaybooks] = [Owner],
        [ProposePlaybook] = [Owner, Manager, Marketer],
        [RunAnalysis] = [Owner, Marketer, Targetologist],
        [ApproveAnalysis] = [Owner, Marketer],
        [DownloadAnalysis] = [Owner, Marketer, Targetologist],
        [ApproveContent] = [Owner, Marketer],
        [ReplyToCustomer] = [Owner, Manager, Seller],
        [MarkSale] = [Owner, Manager, Seller],
        [OpenIncident] = [Owner, Manager, Marketer, Targetologist, Seller],
        [ApproveCrisisResponse] = [Owner],
        [UseAssistant] = [Owner, Marketer, Targetologist],
        [ViewAuditLog] = [Owner],
        [ManageExpenses] = [Owner, Marketer, Targetologist],
        [ViewReports] = [Owner, Manager, Marketer, Targetologist],
        [ViewReviewQueue] = [Owner, Manager, Marketer],
        [ViewTeam] = [Owner, Manager],
    };

    /// <summary>Разрешает ли политика роль. Для сервисов, которые собирают ответ из частей по правам (главная, очередь проверки).</summary>
    public static bool Allows(string policy, BusinessRole role) =>
        Matrix.TryGetValue(policy, out var roles)
            ? roles.Contains(role)
            : throw new ArgumentException($"Неизвестная политика {policy}", nameof(policy));

    public static void AddBagdarPolicies(this AuthorizationOptions options)
    {
        // Любой эндпоинт без явного [AllowAnonymous] требует вход и бизнес в сессии.
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(BagdarClaims.BusinessId)
            .Build();

        foreach (var (name, roles) in Matrix)
        {
            options.AddPolicy(name, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(BagdarClaims.BusinessId)
                .RequireRole(roles.Select(r => r.ToString())));
        }
    }
}
