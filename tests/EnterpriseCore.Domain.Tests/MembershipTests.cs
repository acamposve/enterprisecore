using EnterpriseCore.Domain.Authorizations;
using Xunit;

namespace EnterpriseCore.Domain.Tests;

public sealed class MembershipTests
{
    [Fact]
    public void OwnerYAdminAdministranElAmbito()
    {
        var owner = CreateMembership(MembershipRole.Owner);
        var admin = CreateMembership(MembershipRole.Admin);
        var member = CreateMembership(MembershipRole.Member);
        var viewer = CreateMembership(MembershipRole.Viewer);

        Assert.True(owner.CanAdminister);
        Assert.True(admin.CanAdminister);
        Assert.False(member.CanAdminister);
        Assert.False(viewer.CanAdminister);
    }

    [Fact]
    public void UnaMembershipInactivaNoAdministraAunqueSeaOwner()
    {
        var membership = new Membership(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MembershipScope.ForTenant(Guid.NewGuid()),
            MembershipRole.Owner,
            isActive: false);

        Assert.False(membership.CanAdminister);
        Assert.False(membership.IsActive);
    }

    [Fact]
    public void MembershipExigeSujetoYAmbito()
    {
        Assert.Throws<ArgumentException>(() => new Membership(
            Guid.NewGuid(),
            Guid.Empty,
            MembershipScope.ForTenant(Guid.NewGuid()),
            MembershipRole.Member));

        Assert.Throws<ArgumentException>(() => MembershipScope.ForTenant(Guid.Empty));
    }

    [Fact]
    public void AmbitoSeReconstruyeDesdeValoresPersistidos()
    {
        var scopeId = Guid.NewGuid();

        var scope = MembershipScope.FromPersisted(MembershipScopeType.Organization, scopeId);

        Assert.Equal(MembershipScopeType.Organization, scope.Type);
        Assert.Equal(scopeId, scope.ScopeId);
    }

    [Fact]
    public void AmbitoDesconocidoEsError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MembershipScope.FromPersisted((MembershipScopeType)99, Guid.NewGuid()));
    }

    private static Membership CreateMembership(MembershipRole role) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        MembershipScope.ForTenant(Guid.NewGuid()),
        role);
}
