namespace Erp.Application.Purchasing;

public sealed record RequestedItem(Guid ProductId, int Quantity);
public sealed record PricedItem(Guid ProductId, decimal UnitPrice);
public sealed record PurchaseResult(Guid? Id, int Status, string? Error = null)
{
    public static PurchaseResult Saved(Guid id) => new(id, 200);
    public static PurchaseResult Invalid(string error) => new(null, 400, error);
    public static PurchaseResult Missing() => new(null, 404);
    public static PurchaseResult Conflict(string error) => new(null, 409, error);
}
