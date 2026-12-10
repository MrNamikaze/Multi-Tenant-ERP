using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.Purchasing;

public sealed class PurchaseRequest : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required string Purpose { get; init; }
    public required string RequestedBy { get; init; }
    public DateTime SubmittedAt { get; init; } = DateTime.UtcNow;
    public List<RequestLine> Lines { get; init; } = [];
}

public sealed class RequestLine : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid RequestId { get; init; }
    public required Guid ProductId { get; init; }
    public required int Quantity { get; init; }
    public required string Unit { get; init; }
}

public sealed class PurchaseOrder : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid RequestId { get; init; }
    public required string Number { get; init; }
    public required Guid SupplierId { get; init; }
    public required Guid WarehouseId { get; init; }
    public required string IssuedBy { get; init; }
    public DateTime IssuedAt { get; init; } = DateTime.UtcNow;
    public List<OrderLine> Lines { get; init; } = [];
}

public sealed class OrderLine : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid OrderId { get; init; }
    public required Guid ProductId { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required string Unit { get; init; }
}

public sealed class GoodsReceipt : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Number { get; init; }
    public required Guid OrderId { get; init; }
    public required Guid ProductId { get; init; }
    public required int Quantity { get; init; }
    public required string ReceivedBy { get; init; }
    public DateTime SubmittedAt { get; init; } = DateTime.UtcNow;
}
