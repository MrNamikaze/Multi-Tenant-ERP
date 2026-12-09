using System.ComponentModel.DataAnnotations;
using Erp.Domain.Modules.Tenancy;

namespace Erp.Web.Models;

public sealed class RoleForm
{
    [Required, StringLength(64)]
    public string Name { get; set; } = "";
    public string[] Permissions { get; set; } = [];
}

public sealed record CompanyUser(string Id, string Email, bool IsOwner, bool IsActive, Guid? RoleId);
public sealed record CompanyUsers(IReadOnlyList<CompanyUser> Users, IReadOnlyList<CompanyRole> Roles);
