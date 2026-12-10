using Erp.Domain.Modules.Inventory;
using Erp.Domain.Modules.Tenancy;

namespace Erp.Domain.Modules.Approval;

public enum ApprovalStatus { Pending, Approved, Rejected }

public sealed class WorkflowVersion : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required StockAction Action { get; init; }
    public required int Version { get; init; }
    public required bool Enabled { get; init; }
    public required int MinimumQuantity { get; init; }
    public required string[] Approvers { get; init; }
    public required string PublisherId { get; init; }
    public DateTime PublishedAt { get; init; } = DateTime.UtcNow;
}

public sealed class ApprovalRequest : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid Id { get; init; }
    public required StockAction Action { get; init; }
    public required int Version { get; init; }
    public required string RequesterId { get; init; }
    public required Guid ProductId { get; init; }
    public required string BaseUnit { get; init; }
    public required int Quantity { get; init; }
    public Guid? SourceId { get; init; }
    public Guid? DestinationId { get; init; }
    public required string Reference { get; init; }
    public DateTime SubmittedAt { get; init; } = DateTime.UtcNow;
    public int Step { get; private set; } = 1;
    public ApprovalStatus Status { get; private set; } = ApprovalStatus.Pending;

    public void Decide(bool approved, int stepCount)
    {
        if (Status != ApprovalStatus.Pending || Step > stepCount)
            throw new InvalidOperationException("This step is closed.");
        if (!approved) Status = ApprovalStatus.Rejected;
        else if (Step == stepCount) Status = ApprovalStatus.Approved;
        else Step++;
    }
}

public sealed class ApprovalDecision : ITenantOwned
{
    public required Guid TenantId { get; init; }
    public required Guid RequestId { get; init; }
    public required int Step { get; init; }
    public required string ActorId { get; init; }
    public required bool Approved { get; init; }
    public required string Comment { get; init; }
    public DateTime DecidedAt { get; init; } = DateTime.UtcNow;
}
