using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.Inventory;

public enum StockAction { In, Out, Transfer }

public sealed class StockBalance(Guid tenantId, Guid productId, Guid warehouseId) : ITenantOwned
{
    public Guid TenantId { get; private set; } = tenantId;
    public Guid ProductId { get; private set; } = productId;
    public Guid WarehouseId { get; private set; } = warehouseId;
    public long OnHand { get; private set; }

    public bool TryDebit(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (OnHand < quantity) return false;
        OnHand -= quantity;
        return true;
    }

    public void Credit(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        OnHand = checked(OnHand + quantity);
    }
}

public sealed class StockMovement : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid Id { get; init; }
    public required Guid ProductId { get; init; }
    public required StockAction Action { get; init; }
    public Guid? SourceId { get; init; }
    public Guid? DestinationId { get; init; }
    public required int Quantity { get; init; }
    public required string Reference { get; init; }
    public required string ActorId { get; init; }
    public DateTime PostedAt { get; init; } = DateTime.UtcNow;
}
