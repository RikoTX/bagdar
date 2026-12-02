using System.Security.Claims;
using Bagdar.Domain.Members;

namespace Bagdar.Api.Auth;

/// <summary>Claims сессии пользователя. Бизнес и роль берутся из membership при входе.</summary>
public static class BagdarClaims
{
    public const string BusinessId = "business_id";

    public static Guid? GetBusinessId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(BusinessId), out var id) ? id : null;

    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static BusinessRole? GetRole(this ClaimsPrincipal principal) =>
        Enum.TryParse<BusinessRole>(principal.FindFirstValue(ClaimTypes.Role), out var role) ? role : null;
}
