namespace EnterpriseCore.Domain.Accounts;

/// <summary>
/// Cliente comercial del proveedor. Raíz de la jerarquía CustomerAccount -> Tenant -> Organization.
/// </summary>
public sealed class CustomerAccount
{
    public CustomerAccount(Guid id, string name, LifecycleStatus status, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la cuenta de cliente es obligatorio.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("El nombre de la cuenta de cliente es obligatorio.", nameof(name));
        }

        Id = id;
        Name = name;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public string Name { get; }

    public LifecycleStatus Status { get; }

    public DateTimeOffset CreatedAt { get; }

    public bool IsOperational => Status == LifecycleStatus.Active;
}
