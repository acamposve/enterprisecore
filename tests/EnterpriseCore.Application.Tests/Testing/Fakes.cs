using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Authorizations;
using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain;
using EnterpriseCore.Domain.Authorizations;
using EnterpriseCore.Domain.Entitlements;
using EnterpriseCore.Domain.Identities;
using EnterpriseCore.Domain.Tenants;

namespace EnterpriseCore.Application.Tests.Testing;

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset start) => UtcNow = start;

    public DateTimeOffset UtcNow { get; private set; }

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
}

internal sealed class FakeSubjectStore : ISubjectStore
{
    public Dictionary<Guid, Subject> Subjects { get; } = [];

    public bool Unavailable { get; set; }

    public Task<Subject?> FindAsync(Guid subjectId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de identidad");
        }

        return Task.FromResult(Subjects.TryGetValue(subjectId, out var subject) ? subject : null);
    }
}

internal sealed class FakeTenantDirectory : ITenantDirectory
{
    public Dictionary<Guid, Tenant> Tenants { get; } = [];

    public Dictionary<Guid, Organization> Organizations { get; } = [];

    public List<VisibleTenant> Visible { get; } = [];

    public bool Unavailable { get; set; }

    public Task<Tenant?> FindTenantAsync(TenantScope scope, Guid tenantId, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del directorio");
        }

        return Task.FromResult(Tenants.TryGetValue(tenantId, out var tenant) ? tenant : null);
    }

    public Task<Organization?> FindOrganizationAsync(TenantScope scope, Guid organizationId, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del directorio");
        }

        return Task.FromResult(Organizations.TryGetValue(organizationId, out var organization) ? organization : null);
    }

    public Task<IReadOnlyList<VisibleTenant>> ListVisibleTenantsAsync(
        TenantScope scope,
        Guid customerAccountId,
        CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del directorio");
        }

        return Task.FromResult<IReadOnlyList<VisibleTenant>>(Visible);
    }
}

internal sealed class FakeEntitlementStore : IEntitlementStore
{
    public Entitlement? Entitlement { get; set; }

    public EntitlementVersion? KnownVersion { get; set; }

    public bool Unavailable { get; set; }

    public int FindCalls { get; private set; }

    public int VersionLookups { get; private set; }

    public int RevokeCalls { get; private set; }

    public RevocationReason? LastRevocationReason { get; private set; }

    public RevocationWriteResult RevocationResult { get; set; } = RevocationWriteResult.NotFound();

    public Task<Entitlement?> FindForCapabilityAsync(
        TenantScope scope,
        Guid customerAccountId,
        Guid tenantId,
        string capability,
        CancellationToken cancellationToken)
    {
        FindCalls++;

        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de entitlements");
        }

        var match = Entitlement is not null &&
                    Entitlement.CustomerAccountId == customerAccountId &&
                    Entitlement.AppliesToTenant(tenantId) &&
                    string.Equals(Entitlement.FeatureKey, capability, StringComparison.Ordinal);

        return Task.FromResult(match ? Entitlement : null);
    }

    public Task<EntitlementVersion?> GetVersionAsync(TenantScope scope, Guid entitlementId, CancellationToken cancellationToken)
    {
        VersionLookups++;

        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de entitlements");
        }

        if (Entitlement is null || Entitlement.Id != entitlementId)
        {
            return Task.FromResult<EntitlementVersion?>(null);
        }

        return Task.FromResult(KnownVersion ?? (EntitlementVersion?)Entitlement.Version);
    }

    public Task<RevocationWriteResult> RevokeAsync(
        TenantScope scope,
        Guid entitlementId,
        Guid actorSubjectId,
        RevocationReason reason,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken)
    {
        RevokeCalls++;
        LastRevocationReason = reason;

        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de entitlements");
        }

        return Task.FromResult(RevocationResult);
    }
}

internal sealed class FakeMembershipStore : IMembershipStore
{
    public Dictionary<(Guid SubjectId, MembershipScope Scope), Membership> Memberships { get; } = [];

    public bool Unavailable { get; set; }

    public Task<Membership?> FindAsync(Guid subjectId, MembershipScope scope, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de memberships");
        }

        return Task.FromResult(Memberships.TryGetValue((subjectId, scope), out var membership) ? membership : null);
    }
}

internal sealed class FakeAuditStore : IDecisionAuditStore
{
    public List<DecisionAuditEntry> Entries { get; } = [];

    public bool Unavailable { get; set; }

    public Task RecordAsync(DecisionAuditEntry entry, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new CoreStoreUnavailableException("fallo simulado del almacén de auditoría");
        }

        Entries.Add(entry);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Escenario base válido (sujeto activo, tenant y organización coherentes, membership admin y entitlement
/// vigente). Cada prueba rompe una sola condición.
/// </summary>
internal sealed class TestScenario
{
    public static readonly Guid SubjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid CustomerAccountId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid TenantId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid OrganizationId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid EntitlementId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public static readonly Guid MembershipId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    public static readonly DateTimeOffset Now = new(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

    public const string Capability = "convenciones.agreements";

    public TestScenario()
    {
        Subjects.Subjects[SubjectId] = new Subject(SubjectId, "persona@example.com", "Persona", SubjectStatus.Active);
        Directory.Tenants[TenantId] = new Tenant(TenantId, CustomerAccountId, "Tenant A", LifecycleStatus.Active, Now);
        Directory.Organizations[OrganizationId] = new Organization(
            OrganizationId,
            TenantId,
            "Empresa A",
            OrganizationKind.Company,
            LifecycleStatus.Active,
            Now);

        var tenantScope = MembershipScope.ForTenant(TenantId);
        Memberships.Memberships[(SubjectId, tenantScope)] =
            new Membership(MembershipId, SubjectId, tenantScope, MembershipRole.Admin);
        Entitlements.Entitlement = CreateEntitlement();
    }

    public FakeClock Clock { get; } = new(Now);

    public FakeSubjectStore Subjects { get; } = new();

    public FakeTenantDirectory Directory { get; } = new();

    public FakeEntitlementStore Entitlements { get; } = new();

    public FakeMembershipStore Memberships { get; } = new();

    public FakeAuditStore Audits { get; } = new();

    public DecisionCachePolicy Policy { get; set; } = DecisionCachePolicy.Create();

    public HighRiskFeatures HighRisk { get; set; } = HighRiskFeatures.None;

    public DecisionService Evaluation => new(
        Subjects,
        Directory,
        Entitlements,
        new MembershipResolver(Memberships),
        Policy,
        HighRisk,
        Clock);

    public IDecisionService AuditedEvaluation => new AuditedDecisionService(Evaluation, Audits, Clock);

    public IDecisionService CachedEvaluation => new CachingDecisionService(Evaluation, Entitlements, Policy, Clock);

    public IDecisionService FullPipeline => new AuditedDecisionService(
        new FailClosedDecisionService(CachedEvaluation),
        Audits,
        Clock);

    public static Entitlement CreateEntitlement(
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveUntil = null,
        EntitlementVersion? version = null,
        bool accountWide = false)
    {
        return new Entitlement(
            EntitlementId,
            CustomerAccountId,
            accountWide ? null : TenantId,
            Capability,
            effectiveFrom ?? Now.AddDays(-1),
            effectiveUntil,
            version ?? EntitlementVersion.From(3));
    }

    public static DecisionRequest Request(
        Guid? organizationId = null,
        string capability = Capability,
        Guid? subjectId = null,
        Guid? customerAccountId = null,
        Guid? tenantId = null)
    {
        return new DecisionRequest(
            subjectId ?? SubjectId,
            customerAccountId ?? CustomerAccountId,
            tenantId ?? TenantId,
            organizationId,
            capability);
    }
}
