using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Capabilities;
using EnterpriseCore.Application.Tenancy;
using EnterpriseCore.Domain.Authorizations;

namespace EnterpriseCore.Application.Authorizations;

/// <summary>
/// Resuelve la membership aplicable a un ámbito concreto. Orden: organización, luego tenant, luego
/// cuenta de cliente. Devuelve la membership más específica; no combina roles entre niveles.
/// </summary>
public sealed class MembershipResolver
{
    private readonly IMembershipStore _store;

    public MembershipResolver(IMembershipStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public async Task<Membership?> ResolveAsync(
        Guid subjectId,
        Guid customerAccountId,
        Guid tenantId,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (subjectId == Guid.Empty)
        {
            return null;
        }

        if (organizationId is { } organization && organization != Guid.Empty)
        {
            var organizationMembership = await _store
                .FindAsync(subjectId, MembershipScope.ForOrganization(organization), cancellationToken)
                .ConfigureAwait(false);
            if (organizationMembership is not null)
            {
                return organizationMembership;
            }
        }

        if (tenantId != Guid.Empty)
        {
            var tenantMembership = await _store
                .FindAsync(subjectId, MembershipScope.ForTenant(tenantId), cancellationToken)
                .ConfigureAwait(false);
            if (tenantMembership is not null)
            {
                return tenantMembership;
            }
        }

        if (customerAccountId != Guid.Empty)
        {
            return await _store
                .FindAsync(subjectId, MembershipScope.ForCustomerAccount(customerAccountId), cancellationToken)
                .ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>
    /// Comprueba una capacidad administrativa del Core sobre la membership aplicable.
    /// La capacidad se traduce a roles: una capacidad desconocida no la concede ningún rol
    /// (fail-closed). La base de datos vuelve a comprobarlo con <c>core.can_admin_scope()</c>.
    /// </summary>
    public async Task<bool> AllowsCoreCapabilityAsync(
        Guid subjectId,
        Guid customerAccountId,
        Guid tenantId,
        Guid? organizationId,
        string capability,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(capability))
        {
            throw new ArgumentException("La capacidad es obligatoria.", nameof(capability));
        }

        var membership = await ResolveAsync(subjectId, customerAccountId, tenantId, organizationId, cancellationToken)
            .ConfigureAwait(false);

        return membership is not null && RoleGrants(membership.Role, capability);
    }

    /// <summary>
    /// Correspondencia capacidad del Core → roles que la satisfacen. Única regla escrita: owner y admin
    /// administran; member y viewer no. Cualquier capacidad no listada se deniega.
    /// </summary>
    private static bool RoleGrants(MembershipRole role, string capability) => capability switch
    {
        CoreCapabilities.EntitlementsAdmin => role is MembershipRole.Owner or MembershipRole.Admin,
        _ => false,
    };
}
