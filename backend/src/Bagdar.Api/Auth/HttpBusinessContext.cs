using Bagdar.Domain.Common;

namespace Bagdar.Api.Auth;

/// <summary>
/// Бизнес текущего запроса из cookie-сессии. Вне запроса или без входа — null.
/// Фоновая обработка (вебхуки каналов) задаёт бизнес явно через <see cref="UseBusiness"/>:
/// у неё нет сессии, бизнес определяется по подключённому номеру.
/// </summary>
public sealed class HttpBusinessContext : IBusinessContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private Guid? _explicitBusinessId;

    public HttpBusinessContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? BusinessId => _explicitBusinessId ?? _httpContextAccessor.HttpContext?.User.GetBusinessId();

    /// <summary>Работать от имени бизнеса до конца области DI. Только для фоновой обработки без сессии.</summary>
    public void UseBusiness(Guid businessId)
    {
        if (_httpContextAccessor.HttpContext?.User.GetBusinessId() is not null)
        {
            throw new InvalidOperationException("Нельзя менять бизнес внутри запроса пользователя.");
        }

        _explicitBusinessId = businessId;
    }
}
