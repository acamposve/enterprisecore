using EnterpriseCore.Domain.Authorizations;

namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Autorización local del producto: memberships que vinculan sujeto, ámbito y capacidades.
/// </summary>
public interface IMembershipStore
{
    Task<Membership?> FindAsync(Guid subjectId, MembershipScope scope, CancellationToken cancellationToken);
}
