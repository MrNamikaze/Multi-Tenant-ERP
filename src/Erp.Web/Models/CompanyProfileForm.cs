using System.ComponentModel.DataAnnotations;

namespace Erp.Web.Models;

public sealed class CompanyProfileForm
{
    [StringLength(1000)]
    public string? Description { get; set; }
}
