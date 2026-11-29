using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Traduce una indisponibilidad del almacén en una denegación explícita. Nunca devuelve permiso ante
/// un fallo, y deja propagar la cancelación solicitada por el llamador.
/// </summary>
public sealed class FailClosedDecisionService : IDecisionService
{
    private readonly IDecisionService _inner;

    public FailClosedDecisionService(IDecisionService inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public async Task<EntitlementDecision> EvaluateAsync(DecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            return await _inner.EvaluateAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (CoreStoreUnavailableException)
        {
            return EntitlementDecision.Deny(DecisionReason.CoreUnavailable);
        }
    }
}
