using EnterpriseCore.Domain.Identities;

namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Lectura del espejo de identidad. No hay escritura de credenciales: el Core solo refleja el sujeto OIDC.
/// </summary>
public interface ISubjectStore
{
    Task<Subject?> FindAsync(Guid subjectId, CancellationToken cancellationToken);
}
