using Erp.Application.Inventory;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Sales;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Inventory;
using Erp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Infrastructure.Sales;

public sealed record SalesItem(Guid ProductId, int Quantity, decimal Price);
public sealed record SalesResult(Guid? Id, string? Error, bool NotFound = false);

public sealed class SalesService(ErpDbContext db, TenantContext tenant, StockPostingService stock)
{
    private Guid TenantId => tenant.Company!.Id;
    private static bool ValidNumber(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 40;
    public IQueryable<Warehouse> Warehouses => from w in db.Set<Warehouse>() join b in db.Set<Branch>() on w.BranchId equals b.Id
        where w.IsActive && b.IsActive select w;

    public async Task<SalesResult> CreateAsync(string number, string customer, string address, Guid warehouse,
        IReadOnlyList<SalesItem> items, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.SalesCreate)) throw new UnauthorizedAccessException();
        if (!ValidNumber(number) || string.IsNullOrWhiteSpace(customer) || customer.Trim().Length > 160
            || string.IsNullOrWhiteSpace(address) || address.Trim().Length > 500)
            return new(null, "Enter an order number, customer and delivery address.");
        var ids = items.Select(x => x.ProductId).Distinct().ToArray();
        if (ids.Length == 0 || ids.Length != items.Count || items.Any(x => x.Quantity <= 0 || x.Price < 0
            || x.Price >= 10_000_000_000_000_000m || decimal.Round(x.Price, 2) != x.Price))
            return new(null, "Use distinct products, positive quantities and nonnegative prices with up to two decimals.");
        if (!await Warehouses.AnyAsync(x => x.Id == warehouse, ct)) return new(null, "Select an active warehouse.");
        var products = await db.Set<Product>().Where(x => ids.Contains(x.Id) && x.IsActive).ToDictionaryAsync(x => x.Id, ct);
        if (products.Count != ids.Length) return new(null, "Select active products from this company.");
        var order = new SalesOrder { TenantId = TenantId, Number = number.Trim().ToUpperInvariant(), Customer = customer.Trim(),
            Address = address.Trim(), WarehouseId = warehouse, CreatedBy = actor };
        foreach (var item in items)
            order.Lines.Add(new SalesLine { TenantId = TenantId, OrderId = order.Id, ProductId = item.ProductId,
                ProductName = products[item.ProductId].Code + " · " + products[item.ProductId].Name,
                Unit = products[item.ProductId].BaseUnit, Quantity = item.Quantity, UnitPrice = item.Price });
        db.SalesOrders.Add(order);
        return await SaveAsync(order.Id, ct);
    }

    public async Task<SalesResult> DeliverAsync(Guid orderId, Guid product, int quantity, string number, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.SalesDeliver)) throw new UnauthorizedAccessException();
        if (!ValidNumber(number) || quantity <= 0) return new(null, "Enter a delivery number and positive quantity.");
        number = number.Trim().ToUpperInvariant();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var order = await db.SalesOrders.FromSqlInterpolated(
            $"""SELECT * FROM sales_orders WHERE "TenantId" = {TenantId} AND "Id" = {orderId} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (order is null) return new(null, null, true);
        var line = await db.Set<SalesLine>().SingleOrDefaultAsync(x => x.OrderId == orderId && x.ProductId == product, ct);
        if (line is null) return new(null, null, true);
        var existing = await db.Deliveries.SingleOrDefaultAsync(x => x.Number == number, ct);
        if (existing is not null) return existing.OrderId == orderId && existing.ProductId == product && existing.Quantity == quantity
            && existing.ActorId == actor ? new(existing.Id, null) : new(null, "Delivery number already used.");
        var committed = await db.Deliveries.Where(d => d.OrderId == orderId && d.ProductId == product
            && !db.ApprovalRequests.Any(a => a.Id == d.Id && a.Status == ApprovalStatus.Rejected)).SumAsync(d => (long)d.Quantity, ct);
        if (quantity > line.Quantity - committed) return new(null, "Quantity exceeds the remaining order quantity, including pending deliveries.");
        var delivery = new Delivery { TenantId = TenantId, Number = number, OrderId = orderId, ProductId = product,
            Quantity = quantity, ActorId = actor };
        db.Deliveries.Add(delivery);
        var result = await SaveAsync(delivery.Id, ct);
        if (result.Error is not null) return result;
        var error = await stock.DeliverSaleAsync(new PostStock(delivery.Id, StockAction.Out, product, order.WarehouseId, null,
            quantity, $"Delivery {number} / SO {order.Number}"), actor, line.Unit, ct);
        if (error is not null) return new(null, error);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<SalesResult> InvoiceAsync(Guid deliveryId, string number, string actor, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.InvoiceIssue)) throw new UnauthorizedAccessException();
        if (!ValidNumber(number)) return new(null, "Enter an invoice number of up to 40 characters.");
        number = number.Trim().ToUpperInvariant();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var delivery = await db.Deliveries.FromSqlInterpolated(
            $"""SELECT * FROM sales_deliveries WHERE "TenantId" = {TenantId} AND "Id" = {deliveryId} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (delivery is null) return new(null, null, true);
        var existing = await db.SalesInvoices.SingleOrDefaultAsync(x => x.DeliveryId == deliveryId, ct);
        if (existing is not null) return existing.Number == number ? new(existing.Id, null) : new(null, "This delivery already has an invoice.");
        if (!await db.StockMovements.AnyAsync(x => x.Id == deliveryId, ct))
            return new(null, "Invoice requires a posted delivery.");
        var invoice = new SalesInvoice { TenantId = TenantId, DeliveryId = deliveryId, Number = number, IssuedBy = actor };
        db.SalesInvoices.Add(invoice);
        var result = await SaveAsync(invoice.Id, ct);
        if (result.Error is null) await tx.CommitAsync(ct);
        return result;
    }

    private async Task<SalesResult> SaveAsync(Guid id, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { return new(null, "This document number is already in use."); }
        return new(id, null);
    }
}
