using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Tests.Testing;
using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Authorizations;
using EnterpriseCore.Domain.Decisions;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Domain.Identities;
using EnterpriseCore.Domain.Tenants;
using Xunit;

namespace EnterpriseCore.Application.Tests;

public sealed class DecisionServiceTests
{
    [Fact]
    public async Task PermiteCuandoTodoEsValido()
    {
        var scenario = new TestScenario();

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(decision.IsAllowed);
        Assert.Equal(DecisionReason.Allowed, decision.Reason);
        Assert.Equal(TestScenario.EntitlementId, decision.EntitlementId);
        Assert.Equal(3, decision.Version!.Value.Value);
        Assert.Equal(DecisionCachePolicy.DefaultServerMaxAgeSeconds, decision.CacheMaxAgeSeconds);
    }

    [Fact]
    public async Task PermiteConAmbitoDeOrganizacionCuandoPerteneceAlTenant()
    {
        var scenario = new TestScenario();

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(organizationId: TestScenario.OrganizationId),
            CancellationToken.None);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task PermiteSiLaConcesionEsDeTodaLaCuenta()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.Entitlement = TestScenario.CreateEntitlement(accountWide: true);

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task PermiteConMembershipDeMayorNivelCuandoNoHayUnaMasEspecifica()
    {
        var scenario = new TestScenario();
        scenario.Memberships.Memberships.Clear();
        var accountScope = MembershipScope.ForCustomerAccount(TestScenario.CustomerAccountId);
        scenario.Memberships.Memberships[(TestScenario.SubjectId, accountScope)] =
            new Membership(TestScenario.MembershipId, TestScenario.SubjectId, accountScope, MembershipRole.Member);

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task CapacidadDeAltoRiesgoNoPublicaCache()
    {
        var scenario = new TestScenario
        {
            HighRisk = new HighRiskFeatures([TestScenario.Capability]),
        };

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        Assert.True(decision.IsAllowed);
        Assert.Equal(0, decision.CacheMaxAgeSeconds);
    }

    [Fact]
    public async Task DeniegaSiElSujetoNoExiste()
    {
        var scenario = new TestScenario();
        scenario.Subjects.Subjects.Clear();

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.SubjectNotFound);
    }

    [Fact]
    public async Task DeniegaSiElSujetoEstaBloqueado()
    {
        var scenario = new TestScenario();
        scenario.Subjects.Subjects[TestScenario.SubjectId] =
            new Subject(TestScenario.SubjectId, "persona@example.com", "Persona", SubjectStatus.Blocked);

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.SubjectBlocked);
    }

    [Fact]
    public async Task DeniegaSiElTenantNoExiste()
    {
        var scenario = new TestScenario();
        scenario.Directory.Tenants.Clear();

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.TenantNotFound);
    }

    [Fact]
    public async Task DeniegaSiElTenantNoPerteneceALaCuentaDeCliente()
    {
        var scenario = new TestScenario();
        scenario.Directory.Tenants[TestScenario.TenantId] =
            new Tenant(TestScenario.TenantId, Guid.NewGuid(), "Tenant ajeno", LifecycleStatus.Active, TestScenario.Now);

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.TenantNotBelongingToCustomerAccount);
    }

    [Fact]
    public async Task DeniegaSiLaOrganizacionNoExiste()
    {
        var scenario = new TestScenario();
        scenario.Directory.Organizations.Clear();

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(organizationId: TestScenario.OrganizationId),
            CancellationToken.None);

        AssertDenied(decision, DecisionReason.OrganizationNotFound);
    }

    [Fact]
    public async Task DeniegaSiLaOrganizacionNoPerteneceAlTenant()
    {
        var scenario = new TestScenario();
        scenario.Directory.Organizations[TestScenario.OrganizationId] = new Organization(
            TestScenario.OrganizationId,
            Guid.NewGuid(),
            "Empresa ajena",
            OrganizationKind.Branch,
            LifecycleStatus.Active,
            TestScenario.Now);

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(organizationId: TestScenario.OrganizationId),
            CancellationToken.None);

        AssertDenied(decision, DecisionReason.OrganizationNotBelongingToTenant);
    }

    [Fact]
    public async Task DeniegaSiElSujetoNoTieneMembership()
    {
        var scenario = new TestScenario();
        scenario.Memberships.Memberships.Clear();

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.MembershipMissing);
    }

    [Fact]
    public async Task DeniegaSiLaMembershipEstaInactiva()
    {
        var scenario = new TestScenario();
        var tenantScope = MembershipScope.ForTenant(TestScenario.TenantId);
        scenario.Memberships.Memberships[(TestScenario.SubjectId, tenantScope)] = new Membership(
            TestScenario.MembershipId,
            TestScenario.SubjectId,
            tenantScope,
            MembershipRole.Member,
            isActive: false);

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.MembershipInactive);
    }

    [Fact]
    public async Task DeniegaSiNoHayEntitlement()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.Entitlement = null;

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.EntitlementNotFound);
    }

    [Fact]
    public async Task DeniegaSiElEntitlementEstaRevocado()
    {
        var scenario = new TestScenario();
        var entitlement = TestScenario.CreateEntitlement();
        entitlement.Revoke(TestScenario.SubjectId, RevocationReason.CustomerRequest, TestScenario.Now);
        scenario.Entitlements.Entitlement = entitlement;

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.EntitlementRevoked);
    }

    [Fact]
    public async Task DeniegaSiLaVigenciaTermino()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.Entitlement = TestScenario.CreateEntitlement(effectiveUntil: TestScenario.Now.AddSeconds(-1));

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.EntitlementExpired);
    }

    [Fact]
    public async Task DeniegaSiLaVigenciaNoHaEmpezado()
    {
        var scenario = new TestScenario();
        scenario.Entitlements.Entitlement = TestScenario.CreateEntitlement(effectiveFrom: TestScenario.Now.AddMinutes(5));

        var decision = await scenario.Evaluation.EvaluateAsync(TestScenario.Request(), CancellationToken.None);

        AssertDenied(decision, DecisionReason.EntitlementNotYetEffective);
    }

    [Fact]
    public async Task DeniegaSiLaCapacidadNoEstaContratada()
    {
        var scenario = new TestScenario();

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(capability: "rrhh.payroll"),
            CancellationToken.None);

        AssertDenied(decision, DecisionReason.EntitlementNotFound);
    }

    [Fact]
    public async Task DeniegaSiElAmbitoEstaIncompleto()
    {
        var scenario = new TestScenario();

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(tenantId: Guid.Empty),
            CancellationToken.None);

        AssertDenied(decision, DecisionReason.ScopeIncomplete);
    }

    [Fact]
    public async Task DeniegaSiLaCapacidadSolicitadaEstaVacia()
    {
        var scenario = new TestScenario();

        var decision = await scenario.Evaluation.EvaluateAsync(
            TestScenario.Request(capability: "   "),
            CancellationToken.None);

        AssertDenied(decision, DecisionReason.InvalidRequest);
    }

    private static void AssertDenied(EntitlementDecision decision, DecisionReason expectedReason)
    {
        Assert.False(decision.IsAllowed);
        Assert.Equal(expectedReason, decision.Reason);
        Assert.Equal(0, decision.CacheMaxAgeSeconds);
        Assert.Null(decision.EntitlementId);
    }
}
