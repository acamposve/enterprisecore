namespace EnterpriseCore.Api.Contracts;

/// <summary>
/// Respuesta de error del borde HTTP. Nunca incluye detalles internos (SQL, excepciones, identificadores).
/// </summary>
public sealed record ErrorResponse(string Error);

/// <summary>
/// Petición de decisión. El sujeto lo aporta el token; el cuerpo solo identifica el ámbito y la capacidad.
/// </summary>
public sealed record DecisionRequestDto(
    Guid? CustomerAccountId,
    Guid? TenantId,
    Guid? OrganizationId,
    string? Capability);

/// <summary>
/// Resultado de la decisión. El motivo viaja siempre porque forma parte del contrato auditable.
/// </summary>
public sealed record DecisionResponse(
    bool Allowed,
    string Reason,
    int? EntitlementVersion,
    int CacheMaxAgeSeconds);

public sealed record TenantSummary(
    Guid TenantId,
    Guid CustomerAccountId,
    string TenantName,
    int EntitlementVersion,
    IReadOnlyList<string> Capabilities);

/// <summary>
/// Petición de revocación. El motivo debe ser un valor del enum <c>RevocationReason</c>; se rechaza
/// cualquier texto libre.
/// </summary>
public sealed record RevokeEntitlementRequestDto(
    Guid? CustomerAccountId,
    Guid? TenantId,
    Guid? OrganizationId,
    string? Reason);

public sealed record RevokeEntitlementResponse(
    bool Revoked,
    bool AlreadyRevoked,
    int? EntitlementVersion);
