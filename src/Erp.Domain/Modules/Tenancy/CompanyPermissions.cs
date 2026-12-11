namespace Erp.Domain.Modules.Tenancy;

public static class CompanyPermissions
{
    public const string ProfileRead = "company.profile.read";
    public const string ProfileEdit = "company.profile.edit";
    public const string UsersRead = "company.users.read";
    public const string UsersManage = "company.users.manage";
    public const string RolesManage = "company.roles.manage";

    public const string MasterRead = "masterdata.read";
    public const string MasterManage = "masterdata.manage";
    public const string InventoryRead = "inventory.read";
    public const string InventoryPost = "inventory.adjust";
    public const string Decide = "approval.decide";
    public const string ConfigureWorkflow = "approval.configure";
    public const string PurchaseRead = "purchase.read";
    public const string PurchaseRequest = "purchase.request";
    public const string PurchaseOrder = "purchase.order";
    public const string PurchaseReceive = "purchase.receive";
    public const string SalesRead = "sales.read";
    public const string ReportsRead = "reports.read";
    public const string AuditRead = "audit.read";
    public const string SalesCreate = "sales.create";
    public const string SalesDeliver = "sales.deliver";
    public const string InvoiceIssue = "invoice.issue";
    public static IReadOnlyList<string> Delegable { get; } = [SalesRead, SalesCreate, SalesDeliver, InvoiceIssue, ProfileEdit, UsersRead, MasterRead, MasterManage, InventoryRead, InventoryPost, Decide,
        PurchaseRead, PurchaseRequest, PurchaseOrder, PurchaseReceive, ReportsRead, AuditRead];
    public static IReadOnlyList<string> All { get; } = [ProfileRead, UsersManage, RolesManage, ConfigureWorkflow, .. Delegable];
}
