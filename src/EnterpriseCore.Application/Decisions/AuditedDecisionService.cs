using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Domain.Decisions;

namespace EnterpriseCore.Application.Decisions;

/// <summary>
/// Registra en auditoría toda decisión, permitida o denegada. Si la auditoría no está disponible, la
/// decisión efectiva es denegada: no se entrega un permiso sin rastro.
/// </summary>
public sealed class AuditedDecisionService : IDecisionService
{
    private readonly IDecisionService _inner;
    private readonly IDecisionAuditStore _auditStore;
    private readonly IClock _clock;

    public AuditedDecisionService(IDecisionService inner, IDecisionAuditStore auditStore, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(auditStore);
        ArgumentNullException.ThrowIfNull(clock);

        _inner = inner;
        _auditStore = auditStore;
        _clock = clock;
    }

    public async Task<EntitlementDecision> EvaluateAsync(DecisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var decision = await _inner.EvaluateAsync(request, cancellationToken).ConfigureAwait(false);

        var entry = new DecisionAuditEntry(
            request.SubjectId,
            request.CustomerAccountId,
            request.TenantId,
            request.HasOrganization ? request.OrganizationId : null,
            request.Capability?.Trim() ?? string.Empty,
            decision.IsAllowed,
            decision.Reason,
            decision.Version?.Value,
            decision.EntitlementId,
            _clock.UtcNow);

        try
        {
            await _auditStore.RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (CoreStoreUnavailableException)
        {
            return EntitlementDecision.Deny(DecisionReason.CoreUnavailable);
        }

        return decision;
    }
}
