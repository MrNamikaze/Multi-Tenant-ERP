using Erp.Application.Inventory;
using Erp.Domain.Modules.Approval;
using Erp.Application.Tenancy;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Inventory;

public sealed class StockPostingService(ErpDbContext db, TenantContext tenant)
{
    public async Task<string?> PostAsync(PostStock command, string actorId, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.InventoryPost) || string.IsNullOrWhiteSpace(actorId))
            throw new UnauthorizedAccessException();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var error = await SubmitAsync(command, actorId, null, ct);
        if (error is null) await transaction.CommitAsync(ct);
        return error;
    }

    internal Task<string?> ReceivePurchaseAsync(PostStock command, string actorId, string orderedUnit, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.PurchaseReceive) || db.Database.CurrentTransaction is null || command.Action != StockAction.In)
            throw new InvalidOperationException("Goods receipt requires an authorized purchase transaction.");
        return SubmitAsync(command, actorId, orderedUnit, ct);
    }

    internal Task<string?> DeliverSaleAsync(PostStock command, string actorId, string orderedUnit, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.SalesDeliver) || db.Database.CurrentTransaction is null || command.Action != StockAction.Out)
            throw new InvalidOperationException("Delivery requires an authorized sales transaction.");
        return SubmitAsync(command, actorId, orderedUnit, ct);
    }

    private async Task<string?> SubmitAsync(PostStock command, string actorId, string? orderedUnit, CancellationToken ct)
    {
        var key = $"inventory:{tenant.Company!.Id}:{command.RequestId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var pending = await db.ApprovalRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == command.RequestId, ct);
        if (pending is not null)
            return pending.Action == command.Action && pending.ProductId == command.ProductId && pending.Quantity == command.Quantity
                && pending.SourceId == command.SourceId && pending.DestinationId == command.DestinationId
                && pending.Reference == command.Reference.Trim() && pending.RequesterId == actorId
                ? null : "This form has already been used for another request.";
        return await ProcessAsync(command, actorId, null, ct, orderedUnit);
    }

    internal Task<string?> PostApprovedAsync(ApprovalRequest request, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.Decide) || db.Database.CurrentTransaction is null ||
            request.TenantId != tenant.Company!.Id || request.Status != ApprovalStatus.Pending)
            throw new InvalidOperationException("Final approval requires a pending request in a decision transaction.");
        var command = new PostStock(request.Id, request.Action, request.ProductId, request.SourceId, request.DestinationId,
            request.Quantity, request.Reference);
        return ProcessAsync(command, request.RequesterId, request.BaseUnit, ct);
    }

    private async Task<string?> ProcessAsync(PostStock command, string actorId, string? approvedUnit, CancellationToken ct, string? orderedUnit = null)
    {
        var tenantId = tenant.Company!.Id;
        if (command.RequestId == Guid.Empty || command.Quantity <= 0 || string.IsNullOrWhiteSpace(command.Reference)
            || command.Reference.Trim().Length > 160)
            return "Enter a positive whole quantity and a reference of up to 160 characters.";

        var validWarehouses = command.Action switch
        {
            StockAction.In => command.SourceId is null && command.DestinationId.HasValue,
            StockAction.Out => command.SourceId.HasValue && command.DestinationId is null,
            StockAction.Transfer => command.SourceId.HasValue && command.DestinationId.HasValue && command.SourceId != command.DestinationId,
            _ => false
        };
        if (!validWarehouses) return "Select the warehouses required for this movement. Transfer warehouses must differ.";

        // Every posting for the same tenant and SKU takes this lock before reading its balances.
        var product = await db.Set<Product>().FromSqlInterpolated(
            $"SELECT * FROM products WHERE tenant_id = {tenantId} AND id = {command.ProductId} FOR UPDATE")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (product is null) return "Select an active product from this company.";
        var existing = await db.StockMovements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == command.RequestId, ct);
        if (existing is not null)
        {
            return existing.ProductId == command.ProductId && existing.Action == command.Action && existing.ActorId == actorId
                && existing.Quantity == command.Quantity && existing.Reference == command.Reference.Trim()
                && existing.SourceId == command.SourceId && existing.DestinationId == command.DestinationId
                ? null : "This form has already been used for another movement. Open a new form.";
        }
        if (!product.IsActive) return "Select an active product from this company.";
        if (orderedUnit is not null && product.BaseUnit != orderedUnit) return "The product base unit differs from the order.";
        if (approvedUnit is not null && product.BaseUnit != approvedUnit) return "The product base unit has changed. Reject and resubmit.";
        var warehouses = from w in db.Set<Warehouse>() join b in db.Set<Branch>() on w.BranchId equals b.Id
                         where w.IsActive && b.IsActive && (w.Id == command.SourceId || w.Id == command.DestinationId)
                         select w.Id;
        if (await warehouses.CountAsync(ct) != (command.Action == StockAction.Transfer ? 2 : 1))
            return "Select active warehouses in active branches of this company.";

        if (approvedUnit is null)
        {
            var rule = await db.Workflows.Where(x => x.Action == command.Action).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
            if (rule is { Enabled: true } && command.Quantity >= rule.MinimumQuantity)
            {
                if (rule.Approvers.Contains(actorId)) return "A requester cannot approve their own movement. Contact the workflow owner.";
                db.ApprovalRequests.Add(new ApprovalRequest
                {
                    TenantId = tenantId, Id = command.RequestId, Action = command.Action, Version = rule.Version,
                    RequesterId = actorId, ProductId = product.Id, BaseUnit = product.BaseUnit, Quantity = command.Quantity,
                    SourceId = command.SourceId, DestinationId = command.DestinationId, Reference = command.Reference.Trim()
                });
                await db.SaveChangesAsync(ct);
                return null;
            }
        }

        var balances = await db.StockBalances.Where(x => x.ProductId == product.Id &&
            (x.WarehouseId == command.SourceId || x.WarehouseId == command.DestinationId)).ToDictionaryAsync(x => x.WarehouseId, ct);
        if (command.SourceId is Guid source && (!balances.TryGetValue(source, out var debit) || !debit.TryDebit(command.Quantity)))
            return "Insufficient stock in the source warehouse.";
        if (command.DestinationId is Guid destination)
        {
            if (!balances.TryGetValue(destination, out var credit))
            {
                credit = new StockBalance(tenantId, product.Id, destination);
                db.StockBalances.Add(credit);
            }
            credit.Credit(command.Quantity);
        }

        db.StockMovements.Add(new StockMovement
        {
            TenantId = tenantId, Id = command.RequestId, Action = command.Action, ProductId = product.Id,
            Quantity = command.Quantity, SourceId = command.SourceId, DestinationId = command.DestinationId,
            Reference = command.Reference.Trim(), ActorId = actorId
        });
        await db.SaveChangesAsync(ct);
        return null;
    }
}
