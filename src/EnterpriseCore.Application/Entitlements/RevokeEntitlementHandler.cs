using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Authorizations;
using EnterpriseCore.Application.Capabilities;
using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Entitlements;

/// <summary>
/// Revocación administrativa de un entitlement. Exige la capacidad <c>core.entitlements.admin</c> en la
/// membership local del sujeto; no se admite revocar por el hecho de ver el recurso.
/// </summary>
public sealed class RevokeEntitlementHandler
{
    private readonly MembershipResolver _memberships;
    private readonly IEntitlementStore _entitlements;
    private readonly IClock _clock;

    public RevokeEntitlementHandler(MembershipResolver memberships, IEntitlementStore entitlements, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        ArgumentNullException.ThrowIfNull(entitlements);
        ArgumentNullException.ThrowIfNull(clock);

        _memberships = memberships;
        _entitlements = entitlements;
        _clock = clock;
    }

    public async Task<RevokeEntitlementResult> HandleAsync(
        RevokeEntitlementCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.SubjectId == Guid.Empty ||
            command.CustomerAccountId == Guid.Empty ||
            command.TenantId == Guid.Empty ||
            command.EntitlementId == Guid.Empty)
        {
            return RevokeEntitlementResult.Denied(DecisionReason.ScopeIncomplete);
        }

        var isAdministrator = await _memberships
            .AllowsCoreCapabilityAsync(
                command.SubjectId,
                command.CustomerAccountId,
                command.TenantId,
                command.OrganizationId,
                CoreCapabilities.EntitlementsAdmin,
                cancellationToken)
            .ConfigureAwait(false);

        if (!isAdministrator)
        {
            return RevokeEntitlementResult.Denied(DecisionReason.InsufficientCapability);
        }

        var scope = command.OrganizationId is { } organizationId && organizationId != Guid.Empty
            ? TenantScope.ForOrganization(command.SubjectId, command.CustomerAccountId, command.TenantId, organizationId)
            : TenantScope.ForTenant(command.SubjectId, command.CustomerAccountId, command.TenantId);

        var result = await _entitlements
            .RevokeAsync(scope, command.EntitlementId, command.SubjectId, command.Reason, _clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (result.Revoked && result.Version is { } revokedVersion)
        {
            return RevokeEntitlementResult.RevokedNow(revokedVersion);
        }

        if (result.AlreadyRevoked && result.Version is { } currentVersion)
        {
            return RevokeEntitlementResult.AlreadyRevokedResult(currentVersion);
        }

        return RevokeEntitlementResult.NotFound();
    }
}
