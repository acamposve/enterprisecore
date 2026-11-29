using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using Xunit;

namespace EnterpriseCore.Domain.Tests;

public sealed class EntitlementTests
{
    private static readonly DateTimeOffset Now = new(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private const string FeatureKey = "convenciones.agreements";

    [Fact]
    public void EntitlementVigentePermiteAcceso()
    {
        var entitlement = CreateEntitlement(effectiveFrom: Now.AddDays(-10), effectiveUntil: Now.AddDays(30));

        Assert.Null(entitlement.EvaluateAccess(Now));
        Assert.True(entitlement.AppliesToTenant(entitlement.TenantId!.Value));
        Assert.False(entitlement.IsRevoked);
    }

    [Fact]
    public void EntitlementAcotadoATenantNoAplicaAOtroTenant()
    {
        var ownTenant = Guid.NewGuid();
        var entitlement = CreateEntitlement(tenantId: ownTenant);

        Assert.True(entitlement.AppliesToTenant(ownTenant));
        Assert.False(entitlement.AppliesToTenant(Guid.NewGuid()));
        Assert.Equal(ownTenant, entitlement.TenantId);
    }

    [Fact]
    public void EntitlementDeCuentaCompletaAplicaATodosLosTenants()
    {
        var entitlement = CreateEntitlement(accountWide: true);

        Assert.Null(entitlement.TenantId);
        Assert.True(entitlement.AppliesToTenant(Guid.NewGuid()));
    }

    [Fact]
    public void EntitlementRevocadoDeniegaConMotivoExplicito()
    {
        var entitlement = CreateEntitlement();
        var actor = Guid.NewGuid();

        Assert.True(entitlement.Revoke(actor, RevocationReason.ContractEnded, Now));

        Assert.Equal(DecisionReason.EntitlementRevoked, entitlement.EvaluateAccess(Now));
        Assert.True(entitlement.IsRevoked);
        Assert.Equal(actor, entitlement.RevokedBy);
        Assert.Equal(RevocationReason.ContractEnded, entitlement.RevocationReason);
        Assert.NotNull(entitlement.RevokedAt);
    }

    [Fact]
    public void RevocarDosVecesEsIdempotenteYNoCambiaLaVersion()
    {
        var entitlement = CreateEntitlement();
        var actor = Guid.NewGuid();

        Assert.True(entitlement.Revoke(actor, RevocationReason.Administrative, Now));
        var versionAfterFirstRevocation = entitlement.Version;

        Assert.False(entitlement.Revoke(actor, RevocationReason.NonPayment, Now.AddMinutes(1)));
        Assert.Equal(versionAfterFirstRevocation, entitlement.Version);
        Assert.Equal(RevocationReason.Administrative, entitlement.RevocationReason);
    }

    [Fact]
    public void RevocacionIncrementaLaVersion()
    {
        var entitlement = CreateEntitlement();
        var versionInicial = entitlement.Version;

        entitlement.Revoke(Guid.NewGuid(), RevocationReason.SecurityIncident, Now);

        Assert.Equal(versionInicial.Next(), entitlement.Version);
    }

    [Theory]
    [InlineData(1, 2, DecisionReason.EntitlementNotYetEffective)]
    [InlineData(-10, -1, DecisionReason.EntitlementExpired)]
    [InlineData(-10, 10, DecisionReason.Allowed)]
    public void VigenciaSeEvaluaConElInstanteIndicado(int desdeDias, int hastaDias, DecisionReason esperado)
    {
        var entitlement = CreateEntitlement(
            effectiveFrom: Now.AddDays(desdeDias),
            effectiveUntil: Now.AddDays(hastaDias));

        var reason = entitlement.EvaluateAccess(Now);

        if (esperado == DecisionReason.Allowed)
        {
            Assert.Null(reason);
        }
        else
        {
            Assert.Equal(esperado, reason);
        }
    }

    [Fact]
    public void EntitlementSinClaveDeProductoEsInvalido()
    {
        Assert.Throws<ArgumentException>(() => new Entitlement(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "   ",
            Now,
            null,
            EntitlementVersion.Initial));
    }

    [Fact]
    public void VigenciaInvertidaEsInvalida()
    {
        Assert.Throws<ArgumentException>(() => CreateEntitlement(effectiveFrom: Now, effectiveUntil: Now.AddDays(-1)));
    }

    [Fact]
    public void MarcasDeRevocacionSinFechaDeRevocacionSonIncoherentes()
    {
        Assert.Throws<ArgumentException>(() => new Entitlement(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            FeatureKey,
            Now,
            null,
            EntitlementVersion.Initial,
            revokedAt: null,
            revokedBy: Guid.NewGuid(),
            revocationReason: RevocationReason.Administrative));
    }

    [Fact]
    public void LaRevocacionDelSistemaAdmiteActorNulo()
    {
        var entitlement = new Entitlement(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            FeatureKey,
            Now.AddDays(-1),
            null,
            EntitlementVersion.From(4),
            revokedAt: Now,
            revokedBy: null,
            revocationReason: RevocationReason.ContractEnded);

        Assert.True(entitlement.IsRevoked);
        Assert.Null(entitlement.RevokedBy);
    }

    private static Entitlement CreateEntitlement(
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveUntil = null,
        Guid? tenantId = null,
        bool accountWide = false)
    {
        return new Entitlement(
            Guid.NewGuid(),
            Guid.NewGuid(),
            accountWide ? null : tenantId ?? Guid.NewGuid(),
            FeatureKey,
            effectiveFrom ?? Now.AddDays(-1),
            effectiveUntil,
            EntitlementVersion.From(3));
    }
}
