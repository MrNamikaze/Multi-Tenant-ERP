using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.Audit;

public sealed class ActivityEvent : ITenantOwned
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid TenantId { get; init; }
    public required string ActorId { get; init; }
    public required string Resource { get; init; }
    public required string ResourceId { get; init; }
    public required string Action { get; init; }
    public required string Fields { get; init; }
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
}
