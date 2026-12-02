using Bagdar.Domain.Common;

namespace Bagdar.Api.Auth;

/// <summary>Бизнес текущего запроса из cookie-сессии. Вне запроса или без входа — null.</summary>
public sealed class HttpBusinessContext : IBusinessContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpBusinessContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? BusinessId => _httpContextAccessor.HttpContext?.User.GetBusinessId();
}
