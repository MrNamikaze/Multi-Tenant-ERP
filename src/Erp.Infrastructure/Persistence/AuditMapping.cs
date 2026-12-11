using System.Text.Json;
using Erp.Domain.Modules.Audit;
using Erp.Domain.Modules.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Erp.Infrastructure.Persistence;

public sealed partial class ErpDbContext
{
    public DbSet<ActivityEvent> ActivityEvents => Set<ActivityEvent>();

    private void MapAudit(ModelBuilder model)
    {
        var entry = model.Entity<ActivityEvent>();
        entry.ToTable("activity_events");
        entry.HasKey(x => new { x.TenantId, x.Id });
        entry.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        entry.HasIndex(x => new { x.TenantId, x.OccurredAt, x.Id });
        entry.HasQueryFilter(x => x.TenantId == CurrentTenantId);
    }

    private List<ActivityEvent> CaptureActivity()
    {
        var changes = ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        var events = new List<ActivityEvent>();
        foreach (var entry in changes)
        {
            if (entry.Entity is ActivityEvent)
            {
                if (entry.State != EntityState.Added) throw new InvalidOperationException("Activity history is immutable.");
                continue;
            }
            var tenantId = entry.Entity switch
            {
                ITenantOwned owned => (Guid?)owned.TenantId,
                TenantMembership member => member.TenantId,
                Tenant company => company.Id,
                _ => null
            };
            if (tenantId is null) continue;
            var key = entry.Metadata.FindPrimaryKey()!.Properties.Where(p => p.Name != "TenantId")
                .ToDictionary(p => p.Name, p => entry.Property(p.Name).CurrentValue?.ToString());
            events.Add(new ActivityEvent
            {
                TenantId = tenantId.Value, ActorId = auditActor.Id, Resource = entry.Metadata.ClrType.Name,
                ResourceId = JsonSerializer.Serialize(key), Action = entry.State.ToString(),
                Fields = string.Join(", ", entry.Properties.Where(p => entry.State != EntityState.Modified || p.IsModified)
                    .Select(p => p.Metadata.Name).Order(StringComparer.Ordinal))
            });
        }
        ActivityEvents.AddRange(events);
        return events;
    }
}
