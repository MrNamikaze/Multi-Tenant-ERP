namespace Erp.Web.Models;

public sealed record DashboardCompany(string Name, string Slug, bool IsOwner, bool HasCustomRole);
