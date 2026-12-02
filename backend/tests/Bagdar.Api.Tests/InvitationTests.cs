using Bagdar.Api.Members;
using Bagdar.Domain.Members;

namespace Bagdar.Api.Tests;

/// <summary>Приглашение по ссылке: одноразовость, отзыв, срок действия и хранение только хеша токена.</summary>
public class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FreshInvitationIsPending()
    {
        Assert.True(NewInvitation().IsPending(Now));
    }

    [Fact]
    public void AcceptedInvitationIsNotPending()
    {
        var invitation = NewInvitation();
        invitation.AcceptedAt = Now;

        Assert.False(invitation.IsPending(Now));
    }

    [Fact]
    public void RevokedInvitationIsNotPending()
    {
        var invitation = NewInvitation();
        invitation.RevokedAt = Now;

        Assert.False(invitation.IsPending(Now));
    }

    [Fact]
    public void ExpiredInvitationIsNotPending()
    {
        var invitation = NewInvitation();

        Assert.False(invitation.IsPending(invitation.ExpiresAt));
        Assert.False(invitation.IsPending(invitation.ExpiresAt.AddSeconds(1)));
    }

    [Fact]
    public void TokenHashIsStableHexAndDiffersFromToken()
    {
        const string token = "nR3ck1D2HKARbScNABage1o7ab_d8T08YujMo6dSbM8";

        var hash = MembersService.HashToken(token);

        Assert.Equal(hash, MembersService.HashToken(token));
        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.NotEqual(hash, MembersService.HashToken(token + "x"));
    }

    private static Invitation NewInvitation() => new()
    {
        Name = "Маркетолог",
        Email = "marketer@example.test",
        Role = BusinessRole.Marketer,
        TokenHash = MembersService.HashToken("token"),
        ExpiresAt = Now.AddHours(72),
    };
}
