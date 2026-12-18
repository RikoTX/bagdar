using Bagdar.Api.Auth;
using Bagdar.Domain.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Bagdar.Api.Tests;

/// <summary>Профессии (ROLE-06): у каждой свои инструменты, сервер пускает только к ним.</summary>
public class ProfessionsTests
{
    private const BusinessRole O = BusinessRole.Owner;
    private const BusinessRole Mg = BusinessRole.Manager;
    private const BusinessRole Mk = BusinessRole.Marketer;
    private const BusinessRole T = BusinessRole.Targetologist;
    private const BusinessRole S = BusinessRole.Seller;

    public static TheoryData<string, BusinessRole[]> Matrix => new()
    {
        { Policies.ManageBusiness, [O] },
        { Policies.ManageChannelsUsersLimits, [O] },
        { Policies.ManagePlaybooks, [O] },
        { Policies.ProposePlaybook, [O, Mg, Mk] },
        { Policies.RunAnalysis, [O, Mk, T] },
        { Policies.ApproveAnalysis, [O, Mk] },
        { Policies.DownloadAnalysis, [O, Mk, T] },
        { Policies.ApproveContent, [O, Mk] },
        { Policies.ReplyToCustomer, [O, Mg, S] },
        { Policies.MarkSale, [O, Mg, S] },
        { Policies.OpenIncident, [O, Mg, Mk, T, S] },
        { Policies.ApproveCrisisResponse, [O] },
        { Policies.UseAssistant, [O, Mk, T] },
        { Policies.ViewAuditLog, [O] },
        { Policies.ManageExpenses, [O, Mk, T] },
        { Policies.ViewReports, [O, Mg, Mk, T] },
        { Policies.ViewReviewQueue, [O, Mg, Mk] },
        { Policies.ViewTeam, [O, Mg] },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void PolicyAllowsOnlyItsProfessions(string policy, BusinessRole[] allowed)
    {
        var options = new AuthorizationOptions();
        options.AddBagdarPolicies();
        var roles = options.GetPolicy(policy)!.Requirements.OfType<RolesAuthorizationRequirement>().Single().AllowedRoles;

        foreach (var role in Enum.GetValues<BusinessRole>())
        {
            var expected = allowed.Contains(role);
            Assert.True(expected == roles.Contains(role.ToString()), $"{policy}: {role} ожидается {expected}");
            Assert.Equal(expected, Policies.Allows(policy, role));
        }
    }

    [Fact]
    public void OwnerCanDoEverything()
    {
        // Предприниматель — хозяин бизнеса: ни одна политика его не ограничивает
        foreach (var policy in Matrix.Select(row => (string)row[0]))
        {
            Assert.True(Policies.Allows(policy, O), policy);
        }
    }

    [Fact]
    public void EveryProfessionHasWork()
    {
        // Ни одна профессия не остаётся без инструментов
        foreach (var role in Enum.GetValues<BusinessRole>())
        {
            Assert.Contains(Matrix, row => ((BusinessRole[])row[1]).Contains(role) && (string)row[0] != Policies.OpenIncident);
        }
    }
}
