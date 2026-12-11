using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.Sales;

public sealed class SalesOrder : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required string Customer { get; init; }
    public required string Address { get; init; }
    public required Guid WarehouseId { get; init; }
    public required string CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public List<SalesLine> Lines { get; init; } = [];
}

public sealed class SalesLine : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid OrderId { get; init; }
    public required Guid ProductId { get; init; }
    public required string ProductName { get; init; }
    public required string Unit { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
}

public sealed class Delivery : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required Guid OrderId { get; init; }
    public required Guid ProductId { get; init; }
    public required int Quantity { get; init; }
    public required string ActorId { get; init; }
    public DateTime SubmittedAt { get; init; } = DateTime.UtcNow;
}

public sealed class SalesInvoice : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required Guid DeliveryId { get; init; }
    public required string IssuedBy { get; init; }
    public DateTime IssuedAt { get; init; } = DateTime.UtcNow;
}
