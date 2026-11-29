namespace EnterpriseCore.Domain.Authorizations;

/// <summary>
/// Rol de la autorización local del producto. Jerarquía: owner &gt; admin &gt; member &gt; viewer.
/// Solo owner/admin satisfacen las operaciones administrativas; member/viewer solo leen.
/// </summary>
public enum MembershipRole
{
    Owner = 1,
    Admin = 2,
    Member = 3,
    Viewer = 4,
}
