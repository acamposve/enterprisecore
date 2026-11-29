namespace EnterpriseCore.Domain.Entitlements;

/// <summary>
/// Motivo de revocación. Es un enum cerrado: no se admiten motivos de texto libre.
/// </summary>
public enum RevocationReason
{
    Administrative = 1,
    ContractEnded = 2,
    NonPayment = 3,
    SecurityIncident = 4,
    CustomerRequest = 5,
}
