using System.Security.Claims;

namespace EnterpriseCore.Api.Auth;

/// <summary>
/// Acceso al claim <c>sub</c> del token validado. El sujeto nunca se toma del cuerpo de la petición.
/// </summary>
public static class SubjectPrincipal
{
    public const string SubjectClaim = "sub";

    public static bool TryGetSubjectId(ClaimsPrincipal user, out Guid subjectId)
    {
        ArgumentNullException.ThrowIfNull(user);

        var value = user.FindFirst(SubjectClaim)?.Value;
        if (!string.IsNullOrWhiteSpace(value) && Guid.TryParse(value, out subjectId) && subjectId != Guid.Empty)
        {
            return true;
        }

        subjectId = Guid.Empty;
        return false;
    }
}
