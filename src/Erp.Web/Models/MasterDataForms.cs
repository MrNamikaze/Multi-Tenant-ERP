using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Erp.Web.Models;

public abstract class MasterDataForm
{
    [Required, StringLength(32)] public string Code { get; set; } = "";
    [Required, StringLength(160)] public string Name { get; set; } = "";
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
}

public sealed class BranchForm : MasterDataForm
{
    [StringLength(300)] public string? Address { get; set; }
}

public sealed class WarehouseForm : MasterDataForm
{
    [Required, Display(Name = "Branch")] public Guid? BranchId { get; set; }
    public IEnumerable<SelectListItem> Branches { get; internal set; } = [];
}

public sealed class ProductForm : MasterDataForm
{
    [Required, StringLength(24), Display(Name = "Base unit")] public string BaseUnit { get; set; } = "";
}

public sealed class SupplierForm : MasterDataForm
{
    [EmailAddress, StringLength(254), Display(Name = "Contact email")] public string? ContactEmail { get; set; }
}

public sealed record MasterRow(Guid Id, string Code, string Name, bool IsActive);
public sealed record MasterList(IReadOnlyList<MasterRow> Rows, string? Search, string Status, string Sort, int Page, bool HasMore);
