using System.Security.Claims;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Auth;

/// <summary>Добавляет в сессию бизнес и роль пользователя из membership (ROLE-04).</summary>
public sealed class BagdarClaimsPrincipalFactory : UserClaimsPrincipalFactory<AppUser>
{
    private readonly BagdarDbContext _db;

    public BagdarClaimsPrincipalFactory(
        UserManager<AppUser> userManager,
        IOptions<IdentityOptions> optionsAccessor,
        BagdarDbContext db)
        : base(userManager, optionsAccessor)
    {
        _db = db;
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // До входа бизнес ещё не определён, поэтому фильтр по business_id здесь снимается явно.
        var membership = await _db.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.UserId == user.Id);

        if (membership is not null)
        {
            identity.AddClaim(new Claim(BagdarClaims.BusinessId, membership.BusinessId.ToString()));
            identity.AddClaim(new Claim(ClaimTypes.Role, membership.Role.ToString()));
        }

        return identity;
    }
}
