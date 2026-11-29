using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Authorizations;
using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Evaluación de una decisión de acceso. Aplica en este orden las comprobaciones de fail-closed:
/// sujeto, tenant/organización, membership y entitlement (revocación, vigencia, ámbito y clave de producto).
/// </summary>
public sealed class DecisionService : IDecisionService
{
    private readonly ISubjectStore _subjects;
    private readonly ITenantDirectory _tenantDirectory;
    private readonly IEntitlementStore _entitlements;
    private readonly MembershipResolver _memberships;
    private readonly DecisionCachePolicy _cachePolicy;
    private readonly HighRiskFeatures _highRiskFeatures;
    private readonly IClock _clock;

    public DecisionService(
        ISubjectStore subjects,
        ITenantDirectory tenantDirectory,
        IEntitlementStore entitlements,
        MembershipResolver memberships,
        DecisionCachePolicy cachePolicy,
        HighRiskFeatures highRiskFeatures,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        ArgumentNullException.ThrowIfNull(tenantDirectory);
        ArgumentNullException.ThrowIfNull(entitlements);
        ArgumentNullException.ThrowIfNull(memberships);
        ArgumentNullException.ThrowIfNull(cachePolicy);
        ArgumentNullException.ThrowIfNull(highRiskFeatures);
        ArgumentNullException.ThrowIfNull(clock);

        _subjects = subjects;
        _tenantDirectory = tenantDirectory;
        _entitlements = entitlements;
        _memberships = memberships;
        _cachePolicy = cachePolicy;
        _highRiskFeatures = highRiskFeatures;
        _clock = clock;
    }

    public async Task<EntitlementDecision> EvaluateAsync(DecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.SubjectId == Guid.Empty || request.CustomerAccountId == Guid.Empty || request.TenantId == Guid.Empty)
        {
            return EntitlementDecision.Deny(DecisionReason.ScopeIncomplete);
        }

        var featureKey = request.Capability?.Trim();
        if (string.IsNullOrEmpty(featureKey))
        {
            return EntitlementDecision.Deny(DecisionReason.InvalidRequest);
        }

        var subject = await _subjects.FindAsync(request.SubjectId, cancellationToken).ConfigureAwait(false);
        if (subject is null)
        {
            return EntitlementDecision.Deny(DecisionReason.SubjectNotFound);
        }

        if (subject.IsBlocked)
        {
            return EntitlementDecision.Deny(DecisionReason.SubjectBlocked);
        }

        var scope = request.CreateTenantScope();

        var tenant = await _tenantDirectory.FindTenantAsync(scope, request.TenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return EntitlementDecision.Deny(DecisionReason.TenantNotFound);
        }

        if (!tenant.BelongsTo(request.CustomerAccountId))
        {
            return EntitlementDecision.Deny(DecisionReason.TenantNotBelongingToCustomerAccount);
        }

        if (request.HasOrganization && request.OrganizationId is { } organizationId)
        {
            var organization = await _tenantDirectory
                .FindOrganizationAsync(scope, organizationId, cancellationToken)
                .ConfigureAwait(false);
            if (organization is null)
            {
                return EntitlementDecision.Deny(DecisionReason.OrganizationNotFound);
            }

            if (!organization.BelongsTo(request.TenantId))
            {
                return EntitlementDecision.Deny(DecisionReason.OrganizationNotBelongingToTenant);
            }
        }

        var membership = await _memberships
            .ResolveAsync(request.SubjectId, request.CustomerAccountId, request.TenantId, request.OrganizationId, cancellationToken)
            .ConfigureAwait(false);
        if (membership is null)
        {
            return EntitlementDecision.Deny(DecisionReason.MembershipMissing);
        }

        if (!membership.IsActive)
        {
            return EntitlementDecision.Deny(DecisionReason.MembershipInactive);
        }

        var entitlement = await _entitlements
            .FindForCapabilityAsync(scope, request.CustomerAccountId, request.TenantId, featureKey, cancellationToken)
            .ConfigureAwait(false);
        if (entitlement is null)
        {
            return EntitlementDecision.Deny(DecisionReason.EntitlementNotFound);
        }

        var denial = entitlement.EvaluateAccess(_clock.UtcNow);
        if (denial is not null)
        {
            return EntitlementDecision.Deny(denial.Value);
        }

        if (entitlement.CustomerAccountId != request.CustomerAccountId || !entitlement.AppliesToTenant(request.TenantId))
        {
            return EntitlementDecision.Deny(DecisionReason.EntitlementNotApplicableToTenant);
        }

        if (!string.Equals(entitlement.FeatureKey, featureKey, StringComparison.Ordinal))
        {
            return EntitlementDecision.Deny(DecisionReason.EntitlementNotFound);
        }

        var cacheMaxAgeSeconds = _highRiskFeatures.IsHighRisk(featureKey) ? 0 : _cachePolicy.ServerMaxAgeSeconds;
        return EntitlementDecision.Allow(entitlement.Id, entitlement.Version, cacheMaxAgeSeconds);
    }
}
