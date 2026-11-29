using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using Xunit;

namespace EnterpriseCore.Domain.Tests;

public sealed class EntitlementVersionTests
{
    [Fact]
    public void VersionInicialEsUno()
    {
        Assert.Equal(1, EntitlementVersion.Initial.Value);
    }

    [Fact]
    public void NextIncrementaEnUno()
    {
        Assert.Equal(2, EntitlementVersion.Initial.Next().Value);
        Assert.Equal(9, EntitlementVersion.From(8).Next().Value);
    }

    [Fact]
    public void FromRechazaVersionesInvalidas()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EntitlementVersion.From(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => EntitlementVersion.From(-3));
    }

    [Fact]
    public void ComparacionEsPorValor()
    {
        var version = EntitlementVersion.From(3);

        Assert.True(version < version.Next());
        Assert.True(version.Next() > version);
        Assert.Equal(version, EntitlementVersion.From(3));
        Assert.NotEqual(version, EntitlementVersion.From(4));
    }
}

public sealed class EntitlementDecisionTests
{
    [Fact]
    public void DenegacionPorDefectoNoTieneEntitlementNiCache()
    {
        var decision = EntitlementDecision.Deny(DecisionReason.EntitlementRevoked);

        Assert.False(decision.IsAllowed);
        Assert.Equal(DecisionReason.EntitlementRevoked, decision.Reason);
        Assert.Null(decision.EntitlementId);
        Assert.Null(decision.Version);
        Assert.Equal(0, decision.CacheMaxAgeSeconds);
    }

    [Fact]
    public void PermisoRequiereEntitlementYVersion()
    {
        var entitlementId = Guid.NewGuid();

        var decision = EntitlementDecision.Allow(entitlementId, EntitlementVersion.From(7), 15);

        Assert.True(decision.IsAllowed);
        Assert.Equal(DecisionReason.Allowed, decision.Reason);
        Assert.Equal(entitlementId, decision.EntitlementId);
        Assert.Equal(7, decision.Version!.Value.Value);
        Assert.Equal(15, decision.CacheMaxAgeSeconds);
    }

    [Fact]
    public void PermisoSinEntitlementEsInvalido()
    {
        Assert.Throws<ArgumentException>(() => EntitlementDecision.Allow(Guid.Empty, EntitlementVersion.Initial, 15));
    }

    [Fact]
    public void DenegacionConMotivoAllowedEsInvalida()
    {
        Assert.Throws<ArgumentException>(() => EntitlementDecision.Deny(DecisionReason.Allowed));
    }

    [Fact]
    public void WithCacheMaxAgeConservaElMotivo()
    {
        var decision = EntitlementDecision.Allow(Guid.NewGuid(), EntitlementVersion.From(2), 30)
            .WithCacheMaxAgeSeconds(0);

        Assert.True(decision.IsAllowed);
        Assert.Equal(0, decision.CacheMaxAgeSeconds);
        Assert.Equal(2, decision.Version!.Value.Value);
    }
}
