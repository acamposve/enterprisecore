namespace EnterpriseCore.Domain.Identities;

/// <summary>
/// Espejo local de un sujeto emitido por el proveedor OIDC (Supabase Auth).
/// No contiene contraseñas, hashes ni tokens: el Core nunca es autoridad de credenciales.
/// <c>email</c> y <c>display_name</c> son opcionales porque el espejo puede provisionarse solo con el
/// uuid del sujeto; el Core no bloquea la identidad por un dato que el IdP aún no expuso.
/// </summary>
public sealed class Subject
{
    public Subject(Guid subjectId, string? email, string? displayName, SubjectStatus status)
    {
        if (subjectId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del sujeto es obligatorio.", nameof(subjectId));
        }

        if (email is not null && email.Trim().Length == 0)
        {
            throw new ArgumentException("El correo no puede ser una cadena vacía.", nameof(email));
        }

        if (displayName is not null && displayName.Trim().Length == 0)
        {
            throw new ArgumentException("El nombre visible no puede ser una cadena vacía.", nameof(displayName));
        }

        SubjectId = subjectId;
        Email = email;
        DisplayName = displayName;
        Status = status;
    }

    public Guid SubjectId { get; }

    public string? Email { get; }

    public string? DisplayName { get; }

    public SubjectStatus Status { get; }

    public bool IsBlocked => Status == SubjectStatus.Blocked;
}
