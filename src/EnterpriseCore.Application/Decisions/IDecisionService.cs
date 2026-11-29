using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Contrato de decisión de acceso. Toda implementación debe ser fail-closed: ante cualquier duda,
/// devuelve una decisión denegada con <see cref="DecisionReason"/> explícito.
/// </summary>
public interface IDecisionService
{
    Task<EntitlementDecision> EvaluateAsync(DecisionRequest request, CancellationToken cancellationToken);
}
