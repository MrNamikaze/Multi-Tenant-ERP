using Erp.Domain.Modules.Approval;
using Erp.Domain.Modules.MasterData;
using Erp.Domain.Modules.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed partial class ErpDbContext
{
    public DbSet<WorkflowVersion> Workflows => Set<WorkflowVersion>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalDecision> Decisions => Set<ApprovalDecision>();

    private void MapApproval(ModelBuilder model)
    {
        var version = model.Entity<WorkflowVersion>();
        version.ToTable("approval_workflows");
        version.HasKey(x => new { x.TenantId, x.Action, x.Version });
        version.Property(x => x.Action).HasConversion<string>();
        version.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId);
        version.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var request = model.Entity<ApprovalRequest>();
        request.ToTable("approval_requests");
        request.HasKey(x => new { x.TenantId, x.Id });
        request.HasIndex(x => new { x.TenantId, x.Status });
        request.Property(x => x.Id).ValueGeneratedNever();
        request.Property(x => x.Action).HasConversion<string>();
        request.Property(x => x.Status).HasConversion<string>();
        request.Property(x => x.Reference).HasMaxLength(160);
        request.Property(x => x.BaseUnit).HasMaxLength(24);
        request.HasOne<WorkflowVersion>().WithMany().HasForeignKey(x => new { x.TenantId, x.Action, x.Version }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceId }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.TenantId, x.DestinationId }).OnDelete(DeleteBehavior.Restrict);
        request.HasIndex(x => new { x.TenantId, x.SubmittedAt });
        request.HasQueryFilter(x => x.TenantId == CurrentTenantId);

        var decision = model.Entity<ApprovalDecision>();
        decision.ToTable("approval_decisions");
        decision.HasKey(x => new { x.TenantId, x.RequestId, x.Step });
        decision.Property(x => x.Comment).HasMaxLength(500);
        decision.HasOne<ApprovalRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequestId }).OnDelete(DeleteBehavior.Restrict);
        decision.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }
}
