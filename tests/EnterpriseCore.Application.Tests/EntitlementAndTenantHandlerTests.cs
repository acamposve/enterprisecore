using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Authorizations;
using EnterpriseCore.Application.Entitlements;
using EnterpriseCore.Application.Tenants;
using EnterpriseCore.Application.Tests.Testing;
using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Authorizations;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Domain.Identities;
using Xunit;

namespace EnterpriseCore.Application.Tests;

public sealed class RevokeEntitlementHandlerTests
{
    private static RevokeEntitlementHandler CreateHandler(TestScenario scenario) =>
        new(new MembershipResolver(scenario.Memberships), scenario.Entitlements, scenario.Clock);

    private static RevokeEntitlementCommand Command() => new(
        TestScenario.SubjectId,
        TestScenario.CustomerAccountId,
        TestScenario.TenantId,
        OrganizationId: null,
        TestScenario.EntitlementId,
        RevocationReason.Administrative);

    [Fact]
    public async Task RevocaCuandoElSujetoEsAdministradorDelAmbito()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.RevocationResult = RevocationWriteResult.RevokedNow(EntitlementVersion.From(4));

        var result = await CreateHandler(scenario).HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.Revoked);
        Assert.False(result.AlreadyRevoked);
        Assert.Null(result.DenialReason);
        Assert.Equal(4, result.Version!.Value.Value);
        Assert.Equal(1, scenario.Entitlements.RevokeCalls);
        Assert.Equal(RevocationReason.Administrative, scenario.Entitlements.LastRevocationReason);
    }

    [Fact]
    public async Task DeniegaSinMembershipYNoTocaElAlmacen()
    {
        var scenario = new TestScenario();
        scenario.Memberships.Memberships.Clear();

        var result = await CreateHandler(scenario).HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.Revoked);
        Assert.Equal(DecisionReason.InsufficientCapability, result.DenialReason);
        Assert.Equal(0, scenario.Entitlements.RevokeCalls);
    }

    [Fact]
    public async Task DeniegaSiElRolNoEsAdministrativo()
    {
        var scenario = new TestScenario();
        var tenantScope = MembershipScope.ForTenant(TestScenario.TenantId);
        scenario.Memberships.Memberships[(TestScenario.SubjectId, tenantScope)] = new Membership(
            TestScenario.MembershipId,
            TestScenario.SubjectId,
            tenantScope,
            MembershipRole.Viewer);

        var result = await CreateHandler(scenario).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(DecisionReason.InsufficientCapability, result.DenialReason);
        Assert.Equal(0, scenario.Entitlements.RevokeCalls);
    }

    [Fact]
    public async Task InformaEntitlementInexistenteSinFingirExito()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.RevocationResult = RevocationWriteResult.NotFound();

        var result = await CreateHandler(scenario).HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.Revoked);
        Assert.False(result.AlreadyRevoked);
        Assert.Equal(DecisionReason.EntitlementNotFound, result.DenialReason);
    }

    [Fact]
    public async Task RevocarAlgoYaRevocadoEsIdempotente()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.RevocationResult = RevocationWriteResult.AlreadyRevokedResult(EntitlementVersion.From(5));

        var result = await CreateHandler(scenario).HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.Revoked);
        Assert.True(result.AlreadyRevoked);
        Assert.Equal(5, result.Version!.Value.Value);
    }

    [Fact]
    public async Task AmbitoIncompletoSeDeniegaAntesDeConsultar()
    {
        var scenario = new TestScenario();

        var result = await CreateHandler(scenario).HandleAsync(
            new RevokeEntitlementCommand(
                Guid.Empty,
                TestScenario.CustomerAccountId,
                TestScenario.TenantId,
                null,
                TestScenario.EntitlementId,
                RevocationReason.Administrative),
            CancellationToken.None);

        Assert.Equal(DecisionReason.ScopeIncomplete, result.DenialReason);
    }
}

public sealed class ListVisibleTenantsHandlerTests
{
    [Fact]
    public async Task DevuelveLosTenantsVisiblesDelSujetoEnLaCuenta()
    {
        var scenario = new TestScenario();
        scenario.Directory.Visible.Add(new VisibleTenant(
            TestScenario.CustomerAccountId,
            TestScenario.TenantId,
            "Tenant A",
            3,
            [TestScenario.Capability]));

        var handler = new ListVisibleTenantsHandler(scenario.Subjects, scenario.Directory);
        var tenants = await handler.HandleAsync(
            TestScenario.SubjectId,
            TestScenario.CustomerAccountId,
            CancellationToken.None);

        Assert.Single(tenants);
        Assert.Equal(TestScenario.TenantId, tenants[0].TenantId);
        Assert.Equal(3, tenants[0].EntitlementVersionValue);
        Assert.Equal([TestScenario.Capability], tenants[0].Capabilities);
    }

    [Fact]
    public async Task SujetoBloqueadoNoVeNingunTenant()
    {
        var scenario = new TestScenario();
        scenario.Directory.Visible.Add(new VisibleTenant(
            TestScenario.CustomerAccountId,
            TestScenario.TenantId,
            "Tenant A",
            3,
            [TestScenario.Capability]));
        scenario.Subjects.Subjects[TestScenario.SubjectId] =
            new Subject(TestScenario.SubjectId, "persona@example.com", "Persona", SubjectStatus.Blocked);

        var handler = new ListVisibleTenantsHandler(scenario.Subjects, scenario.Directory);
        var tenants = await handler.HandleAsync(
            TestScenario.SubjectId,
            TestScenario.CustomerAccountId,
            CancellationToken.None);

        Assert.Empty(tenants);
    }

    [Fact]
    public async Task SinCuentaDeClienteDevuelveListaVacia()
    {
        var scenario = new TestScenario();
        var handler = new ListVisibleTenantsHandler(scenario.Subjects, scenario.Directory);

        var tenants = await handler.HandleAsync(TestScenario.SubjectId, Guid.Empty, CancellationToken.None);

        Assert.Empty(tenants);
    }
}
