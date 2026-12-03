using Bagdar.Domain.Members;
using Microsoft.AspNetCore.Authorization;

namespace Bagdar.Api.Auth;

/// <summary>
/// Политики прав по матрице раздела 3 ТЗ. Сервер проверяет их на каждом эндпоинте (ROLE-02, NFR-07).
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

    private static readonly Dictionary<string, BusinessRole[]> Matrix = new()
    {
        [ManageBusiness] = [BusinessRole.Owner],
        [ManageChannelsUsersLimits] = [BusinessRole.Owner],
        [ManagePlaybooks] = [BusinessRole.Owner],
        [ProposePlaybook] = [BusinessRole.Owner, BusinessRole.Marketer],
        [RunAnalysis] = [BusinessRole.Owner, BusinessRole.Marketer],
        [ApproveAnalysis] = [BusinessRole.Owner, BusinessRole.Marketer],
        [DownloadAnalysis] = [BusinessRole.Owner, BusinessRole.Marketer],
        [ApproveContent] = [BusinessRole.Owner, BusinessRole.Marketer],
        [ReplyToCustomer] = [BusinessRole.Owner, BusinessRole.Marketer, BusinessRole.Seller],
        [MarkSale] = [BusinessRole.Owner, BusinessRole.Marketer, BusinessRole.Seller],
        [OpenIncident] = [BusinessRole.Owner, BusinessRole.Marketer, BusinessRole.Seller],
        [ApproveCrisisResponse] = [BusinessRole.Owner],
        [UseAssistant] = [BusinessRole.Owner, BusinessRole.Marketer],
        [ViewAuditLog] = [BusinessRole.Owner, BusinessRole.Marketer],
        [ManageExpenses] = [BusinessRole.Owner, BusinessRole.Marketer],
    };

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
