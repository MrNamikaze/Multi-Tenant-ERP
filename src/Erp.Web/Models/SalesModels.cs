using System.ComponentModel.DataAnnotations;
using Erp.Domain.Modules.Sales;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Erp.Web.Models;

public sealed class SalesForm
{
    [Required, StringLength(40)] public string Number { get; set; } = "";
    [Required, StringLength(160)] public string Customer { get; set; } = "";
    [Required, StringLength(500)] public string Address { get; set; } = "";
    public Guid WarehouseId { get; set; }
    public Guid[] ProductIds { get; set; } = [];
    public int[] Quantities { get; set; } = [];
    public string[] Prices { get; set; } = [];
    public List<SelectListItem> Products { get; internal set; } = [];
    public List<SelectListItem> Warehouses { get; internal set; } = [];
}
public sealed class DeliveryForm
{
    [Required, StringLength(40)] public string Number { get; set; } = "";
    public Guid ProductId { get; set; }
    [Range(1, int.MaxValue)] public int Quantity { get; set; }
}
public sealed record SalesList(List<SalesOrder> Orders, int Page, bool More);
public sealed record DeliveryRow(Delivery Delivery, string Product, string Unit, string Status, Guid? InvoiceId, string? InvoiceNumber);
public sealed record SalesLineView(SalesLine Line, int Delivered, int Pending)
{
    public int Remaining => Line.Quantity - Delivered - Pending;
}
public sealed record SalesDetail(SalesOrder Order, string Warehouse, List<SalesLineView> Lines, List<DeliveryRow> Deliveries, DeliveryForm Form)
{
    public string Status => Lines.All(x => x.Delivered == x.Line.Quantity) ? "Delivered" :
        Lines.Any(x => x.Delivered > 0) ? "Partially delivered" : "Open";
}
public sealed record InvoiceDetail(SalesInvoice Invoice, SalesOrder Order, SalesLine Line, Delivery Delivery);
