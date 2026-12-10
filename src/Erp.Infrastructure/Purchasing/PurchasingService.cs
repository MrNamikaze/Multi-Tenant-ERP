using Erp.Application.Inventory;
using Erp.Application.Purchasing;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Purchasing;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Inventory;
using Erp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Infrastructure.Purchasing;

public sealed class PurchasingService(ErpDbContext db, TenantContext tenant, StockPostingService stock)
{
    private Guid TenantId => tenant.Company!.Id;

    public IQueryable<Warehouse> ActiveWarehouses =>
        from w in db.Set<Warehouse>() join b in db.Set<Branch>() on w.BranchId equals b.Id
        where w.IsActive && b.IsActive select w;

    private static string Number(string number) => number.Trim().ToUpperInvariant();
    private static bool ValidNumber(string number) => !string.IsNullOrWhiteSpace(number) && Number(number).Length <= 40;

    public async Task<PurchaseResult> RequestAsync(string number, string purpose, IReadOnlyList<RequestedItem> items, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.PurchaseRequest)) throw new UnauthorizedAccessException();
        if (!ValidNumber(number) || string.IsNullOrWhiteSpace(purpose) || purpose.Trim().Length > 300)
            return PurchaseResult.Invalid("Enter a request number and purpose.");
        var ids = items.Select(x => x.ProductId).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length != items.Count || items.Any(x => x.Quantity <= 0))
            return PurchaseResult.Invalid("Use distinct products and positive whole quantities.");
        var products = await db.Set<Product>().Where(x => ids.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id, ct);
        if (products.Count != ids.Length) return PurchaseResult.Invalid("Select active products from this company.");
        var request = new PurchaseRequest { TenantId = TenantId, Number = Number(number), Purpose = purpose.Trim(), RequestedBy = actor };
        foreach (var item in items)
            request.Lines.Add(new RequestLine { TenantId = TenantId, RequestId = request.Id, ProductId = item.ProductId,
                Quantity = item.Quantity, Unit = products[item.ProductId].BaseUnit });
        db.PurchaseRequests.Add(request);
        return await SaveAsync(request.Id, "This purchase request number already exists.", ct);
    }

    public async Task<PurchaseResult> OrderAsync(Guid requestId, string number, Guid supplierId, Guid warehouseId,
        IReadOnlyList<PricedItem> prices, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.PurchaseOrder)) throw new UnauthorizedAccessException();
        var request = await db.PurchaseRequests.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (request is null) return PurchaseResult.Missing();
        if (!ValidNumber(number) || !await db.Set<Supplier>().AnyAsync(x => x.Id == supplierId && x.IsActive, ct)
            || !await ActiveWarehouses.AnyAsync(x => x.Id == warehouseId, ct))
            return PurchaseResult.Invalid("Enter a PO number and select an active supplier and receiving warehouse.");
        if (!request.Lines.Select(x => x.ProductId).Order().SequenceEqual(prices.Select(x => x.ProductId).Order())
            || prices.Any(x => x.UnitPrice < 0 || x.UnitPrice >= 10_000_000_000_000_000m || decimal.Round(x.UnitPrice, 2) != x.UnitPrice))
            return PurchaseResult.Invalid("Enter one nonnegative price with up to two decimal places for each requested product.");
        var productIds = request.Lines.Select(x => x.ProductId).ToArray();
        var units = await db.Set<Product>().Where(x => productIds.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id, x => x.BaseUnit, ct);
        if (request.Lines.Any(x => !units.TryGetValue(x.ProductId, out var unit) || unit != x.Unit))
            return PurchaseResult.Invalid("A requested product was deactivated or its base unit changed. Submit a new request.");
        var order = new PurchaseOrder { TenantId = TenantId, RequestId = request.Id, Number = Number(number), SupplierId = supplierId,
            WarehouseId = warehouseId, IssuedBy = actor };
        var amounts = prices.ToDictionary(x => x.ProductId, x => x.UnitPrice);
        foreach (var line in request.Lines)
            order.Lines.Add(new OrderLine { TenantId = TenantId, OrderId = order.Id, ProductId = line.ProductId,
                Quantity = line.Quantity, Unit = line.Unit, UnitPrice = amounts[line.ProductId] });
        db.PurchaseOrders.Add(order);
        return await SaveAsync(order.Id, "The request is already ordered or the PO number is in use.", ct);
    }

    public async Task<PurchaseResult> ReceiveAsync(Guid orderId, Guid productId, int quantity, string number, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.PurchaseReceive)) throw new UnauthorizedAccessException();
        if (!ValidNumber(number) || quantity <= 0) return PurchaseResult.Invalid("Enter a receipt number and positive whole quantity.");
        number = Number(number);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var order = await db.PurchaseOrders.FromSqlInterpolated(
            $"""SELECT * FROM purchase_orders WHERE "TenantId" = {TenantId} AND "Id" = {orderId} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (order is null) return PurchaseResult.Missing();
        var line = await db.Set<OrderLine>().SingleOrDefaultAsync(x => x.OrderId == orderId && x.ProductId == productId, ct);
        if (line is null) return PurchaseResult.Missing();
        var previous = await db.GoodsReceipts.SingleOrDefaultAsync(x => x.Number == number, ct);
        if (previous is not null)
            return previous.OrderId == orderId && previous.ProductId == productId && previous.Quantity == quantity && previous.ReceivedBy == actor
                ? PurchaseResult.Saved(previous.Id) : PurchaseResult.Conflict("Receipt number already used for a different delivery.");
        var committed = await db.GoodsReceipts.Where(x => x.OrderId == orderId && x.ProductId == productId
            && !db.ApprovalRequests.Any(a => a.Id == x.Id && a.Status == ApprovalStatus.Rejected)).SumAsync(x => (long)x.Quantity, ct);
        if (quantity > line.Quantity - committed) return PurchaseResult.Conflict("Quantity exceeds the remaining order quantity, including pending receipts.");
        var receipt = new GoodsReceipt { TenantId = TenantId, OrderId = orderId, ProductId = productId, Number = number,
            Quantity = quantity, ReceivedBy = actor };
        db.GoodsReceipts.Add(receipt);
        var saved = await SaveAsync(receipt.Id, "Receipt number already in use.", ct);
        if (saved.Error is not null) return saved;
        var command = new PostStock(receipt.Id, StockAction.In, productId, null, order.WarehouseId, quantity, $"GR {number} / PO {order.Number}");
        var error = await stock.ReceivePurchaseAsync(command, actor, line.Unit, ct);
        if (error is not null) return PurchaseResult.Conflict(error);
        await tx.CommitAsync(ct);
        return saved;
    }

    private async Task<PurchaseResult> SaveAsync(Guid id, string conflict, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { return PurchaseResult.Conflict(conflict); }
        return PurchaseResult.Saved(id);
    }
}
