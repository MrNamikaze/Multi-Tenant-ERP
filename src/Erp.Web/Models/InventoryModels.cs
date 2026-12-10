using System.ComponentModel.DataAnnotations;
using Erp.Domain.Modules.Inventory;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Erp.Web.Models;

public sealed class StockForm
{
    public Guid RequestId { get; set; }
    [Required, Display(Name = "Product")] public Guid? ProductId { get; set; }
    [Display(Name = "Source warehouse")] public Guid? SourceId { get; set; }
    [Display(Name = "Destination warehouse")] public Guid? DestinationId { get; set; }
    [Required, Range(1, int.MaxValue)] public int? Quantity { get; set; }
    [Required, StringLength(160)] public string Reference { get; set; } = "";
    public StockAction Action { get; internal set; }
    public List<SelectListItem> Products { get; internal set; } = [];
    public List<SelectListItem> Warehouses { get; internal set; } = [];
}

public sealed record BalanceRow(string Product, string Unit, string Warehouse, long Quantity);
public sealed record MovementRow(DateTime PostedAt, StockAction Action, string Product, string Unit,
    string? Source, string? Destination, int Quantity, string Reference);
public sealed record InventoryOverview(List<BalanceRow> Balances, List<MovementRow> Movements, int BalancePage, int HistoryPage,
    bool MoreBalances, bool MoreMovements);
