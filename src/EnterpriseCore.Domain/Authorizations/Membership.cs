namespace EnterpriseCore.Domain.Authorizations;

/// <summary>
/// Autorización local del producto: vincula un sujeto con un ámbito y un rol.
/// Es independiente del entitlement (qué se contrató) y de la identidad (quién es el sujeto).
/// </summary>
public sealed class Membership
{
    public Membership(Guid id, Guid subjectId, MembershipScope scope, MembershipRole role, bool isActive = true)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la membership es obligatorio.", nameof(id));
        }

        if (subjectId == Guid.Empty)
        {
            throw new ArgumentException("La membership debe referenciar un sujeto.", nameof(subjectId));
        }

        Id = id;
        SubjectId = subjectId;
        Scope = scope;
        Role = role;
        IsActive = isActive;
    }

    public Guid Id { get; }

    public Guid SubjectId { get; }

    public MembershipScope Scope { get; }

    public MembershipRole Role { get; }

    public bool IsActive { get; }

    /// <summary>Owner y admin administran el ámbito; member y viewer no.</summary>
    public bool CanAdminister => IsActive && Role is MembershipRole.Owner or MembershipRole.Admin;
}
