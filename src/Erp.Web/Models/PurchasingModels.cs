using System.ComponentModel.DataAnnotations;
using Erp.Domain.Modules.Purchasing;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Erp.Web.Models;

public sealed class RequestForm
{
    [Required, StringLength(40)] public string Number { get; set; } = "";
    [Required, StringLength(300)] public string Purpose { get; set; } = "";
    public Guid[] ProductIds { get; set; } = [];
    public int[] Quantities { get; set; } = [];
    public List<SelectListItem> Products { get; internal set; } = [];
}

public sealed class OrderForm
{
    [Required, StringLength(40)] public string Number { get; set; } = "";
    public Guid SupplierId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid[] ProductIds { get; set; } = [];
    public string[] Prices { get; set; } = [];
}

public sealed class ReceiptForm
{
    [Required, StringLength(40)] public string Number { get; set; } = "";
    public Guid ProductId { get; set; }
    [Range(1, int.MaxValue)] public int Quantity { get; set; }
}

public sealed record PurchaseSummary(Guid Id, string Number, string Purpose, DateTime SubmittedAt, Guid? OrderId, string? OrderNumber);
public sealed record PurchaseList(List<PurchaseSummary> Rows, int Page, bool More);
public sealed record RequestItemView(Guid Id, string Product, string Unit, int Quantity);
public sealed record RequestDetail(PurchaseRequest Request, List<RequestItemView> Items, PurchaseOrder? Order,
    List<SelectListItem> Suppliers, List<SelectListItem> Warehouses, OrderForm Form);
public sealed record ReceiptView(Guid Id, string Number, Guid ProductId, string Product, string Unit, int Quantity, string Status, DateTime SubmittedAt);
public sealed record OrderItemView(Guid ProductId, string Product, string Unit, int Quantity, decimal Price, int Received, int Pending)
{
    public int Available => Quantity - Received - Pending;
}
public sealed record OrderDetail(PurchaseOrder Order, string RequestNumber, string Supplier, string Warehouse,
    List<OrderItemView> Items, List<ReceiptView> Receipts, ReceiptForm Form)
{
    public string Status => Items.All(x => x.Received == x.Quantity) ? "Closed" :
        Items.Any(x => x.Received > 0) ? "Partially received" : "Issued";
}
