using System.ComponentModel.DataAnnotations;
using Erp.Domain.Modules.Approval;

namespace Erp.Web.Models;

public sealed class WorkflowForm
{
    public int Version { get; set; }
    public bool Enabled { get; set; }
    [Range(1, int.MaxValue), Display(Name = "Minimum quantity")] public int MinimumQuantity { get; set; } = 1;
    [Display(Name = "Approver emails in step order")] public string? Emails { get; set; }
}

public sealed record ApprovalStep(int Number, string Approver, ApprovalDecision? Decision);
public sealed record ApprovalDetails(ApprovalRequest Request, string Product, string? Source, string? Destination,
    string Requester, IReadOnlyList<ApprovalStep> Steps, bool CanDecide);
public sealed record ApprovalList(IReadOnlyList<ApprovalRequest> Requests, int Page, bool HasMore);
