namespace EnterpriseCore.Domain.Tenants;

/// <summary>
/// Frontera de seguridad de los datos de un producto para una cuenta de cliente.
/// </summary>
public sealed class Tenant
{
    public Tenant(Guid id, Guid customerAccountId, string name, LifecycleStatus status, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador del tenant es obligatorio.", nameof(id));
        }

        if (customerAccountId == Guid.Empty)
        {
            throw new ArgumentException("El tenant debe pertenecer a una cuenta de cliente.", nameof(customerAccountId));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("El nombre del tenant es obligatorio.", nameof(name));
        }

        Id = id;
        CustomerAccountId = customerAccountId;
        Name = name;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid CustomerAccountId { get; }

    public string Name { get; }

    public LifecycleStatus Status { get; }

    public DateTimeOffset CreatedAt { get; }

    public bool BelongsTo(Guid customerAccountId) => CustomerAccountId == customerAccountId;
}
