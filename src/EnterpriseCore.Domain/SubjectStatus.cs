namespace EnterpriseCore.Domain;

/// <summary>
/// Estado del espejo de identidad local. El Core no almacena credenciales: solo refleja el sujeto OIDC.
/// </summary>
public enum SubjectStatus
{
    Active = 1,
    Blocked = 2,
}
