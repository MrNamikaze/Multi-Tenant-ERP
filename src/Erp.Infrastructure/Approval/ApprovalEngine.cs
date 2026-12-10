using Erp.Application.Tenancy;
using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.Tenancy;
using Erp.Infrastructure.Inventory;
using Erp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Approval;

public sealed class ApprovalEngine(ErpDbContext db, TenantContext tenant, StockPostingService posting)
{
    public async Task<string?> PublishAsync(StockAction action, int expectedVersion, bool enabled, int minimumQuantity,
        string emails, string publisher, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.ConfigureWorkflow)) throw new UnauthorizedAccessException();
        if (!Enum.IsDefined(action) || minimumQuantity < 1) return "Choose a movement and a positive minimum quantity.";
        var addresses = emails.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToUpperInvariant()).ToArray();
        if (enabled && addresses.Length == 0) return "Add at least one approver.";
        if (addresses.Distinct().Count() != addresses.Length) return "Each step must have a different approver.";
        var tenantId = tenant.Company!.Id;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = $"workflow:{tenantId}:{action}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var latest = await db.Workflows.Where(x => x.Action == action).MaxAsync(x => (int?)x.Version, ct) ?? 0;
        if (expectedVersion != latest) return "Another version was published. Reload before publishing.";
        var eligible = await (from m in db.TenantMemberships
            join user in db.Users on m.UserId equals user.Id
            where m.TenantId == tenantId && m.IsActive && addresses.Contains(user.NormalizedEmail!) &&
                (m.IsOwner || db.CompanyRoles.Any(r => r.Id == m.RoleId && r.Permissions.Contains(CompanyPermissions.Decide)))
            select new { user.NormalizedEmail, user.Id }).ToDictionaryAsync(x => x.NormalizedEmail!, x => x.Id, ct);
        if (enabled && addresses.Any(a => !eligible.ContainsKey(a)))
            return "Each approver must be an active company member with approval.decide.";
        db.Workflows.Add(new WorkflowVersion
        {
            TenantId = tenantId, Action = action, Version = latest + 1, Enabled = enabled, MinimumQuantity = minimumQuantity,
            Approvers = enabled ? addresses.Select(a => eligible[a]).ToArray() : [], PublisherId = publisher
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return null;
    }

    public IQueryable<ApprovalRequest> VisibleTo(string userId) =>
        from request in db.ApprovalRequests
        join rule in db.Workflows on new { request.Action, request.Version } equals new { rule.Action, rule.Version }
        where tenant.Company!.IsOwner || request.RequesterId == userId || rule.Approvers.Contains(userId)
        select request;

    public async Task<(int Status, string? Error)> DecideAsync(Guid id, int step, string actor, bool approve, string comment, CancellationToken ct)
    {
        if (!tenant.Allows(CompanyPermissions.Decide)) return (403, null);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var tenantId = tenant.Company!.Id;
        var request = await db.ApprovalRequests.FromSqlInterpolated(
            $"""SELECT * FROM approval_requests WHERE "TenantId" = {tenantId} AND "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (request is null) return (404, null);
        var rule = await db.Workflows.SingleAsync(x => x.Action == request.Action && x.Version == request.Version, ct);
        if (!tenant.Company.IsOwner && actor != request.RequesterId && !rule.Approvers.Contains(actor)) return (404, null);
        if (request.Status != ApprovalStatus.Pending || request.Step != step) return (409, "This step has already changed.");
        if (actor == request.RequesterId || rule.Approvers[step - 1] != actor) return (403, null);
        comment = comment.Trim();
        if (comment.Length > 500 || (!approve && comment.Length == 0))
            return (400, "Provide a rejection reason. Comments may contain up to 500 characters.");
        if (approve && step == rule.Approvers.Length)
        {
            var error = await posting.PostApprovedAsync(request, ct);
            if (error is not null) return (409, error);
        }
        request.Decide(approve, rule.Approvers.Length);
        db.Decisions.Add(new ApprovalDecision
        {
            TenantId = tenantId, RequestId = id, Step = step, ActorId = actor, Approved = approve, Comment = comment
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (200, null);
    }
}
