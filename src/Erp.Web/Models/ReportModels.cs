using Erp.Domain.Modules.Audit;

namespace Erp.Web.Models;

public sealed class ReportRow
{
    public Guid Id { get; init; }
    public DateTime Date { get; init; }
    public required string Reference { get; init; }
    public required string Description { get; init; }
    public decimal Value { get; init; }
}
public sealed record ReportPage(string Kind, DateOnly From, DateOnly To, List<ReportRow> Rows, int Page, bool More, int Count, decimal Total);
public sealed record CompanyOverview(DateOnly From, DateOnly To, int SalesOrders, decimal SalesValue,
    int PurchaseOrders, decimal PurchaseValue, int Invoices, decimal InvoiceValue, int Movements, int PendingApprovals);
public sealed record ActivityPage(DateOnly From, DateOnly To, string? Resource, string? Actor, string? Action,
    List<ActivityEvent> Events, int Page, bool More);
