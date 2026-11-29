namespace EnterpriseCore.Domain.Tenants;

/// <summary>
/// Unidad operativa (empresa o sucursal) dentro de un tenant.
/// <see cref="Kind"/> es opcional: el esquema autorizado no distingue empresa de sucursal.
/// </summary>
public sealed class Organization
{
    public Organization(
        Guid id,
        Guid tenantId,
        string name,
        OrganizationKind? kind,
        LifecycleStatus status,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la organización es obligatorio.", nameof(id));
        }

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("La organización debe pertenecer a un tenant.", nameof(tenantId));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("El nombre de la organización es obligatorio.", nameof(name));
        }

        Id = id;
        TenantId = tenantId;
        Name = name;
        Kind = kind;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid TenantId { get; }

    public string Name { get; }

    public OrganizationKind? Kind { get; }

    public LifecycleStatus Status { get; }

    public DateTimeOffset CreatedAt { get; }

    public bool BelongsTo(Guid tenantId) => TenantId == tenantId;
}
