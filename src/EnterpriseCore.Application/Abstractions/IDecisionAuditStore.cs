using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Abstractions;

/// <summary>
/// Registro de auditoría de una decisión. Se guarda tanto el permiso como la denegación, siempre con
/// un <see cref="DecisionReason"/> explícito.
/// </summary>
public sealed record DecisionAuditEntry(
    Guid SubjectId,
    Guid CustomerAccountId,
    Guid TenantId,
    Guid? OrganizationId,
    string Capability,
    bool IsAllowed,
    DecisionReason Reason,
    int? EntitlementVersionValue,
    Guid? EntitlementId,
    DateTimeOffset DecidedAt);

/// <summary>
/// Almacén de auditoría de decisiones. Es append-only desde el punto de vista de la aplicación.
/// </summary>
public interface IDecisionAuditStore
{
    Task RecordAsync(DecisionAuditEntry entry, CancellationToken cancellationToken);
}
