namespace Erp.Domain.Modules.Tenancy;

public static class CompanyPermissions
{
    public const string ProfileRead = "company.profile.read";
    public const string ProfileEdit = "company.profile.edit";
    public const string UsersRead = "company.users.read";
    public const string UsersManage = "company.users.manage";
    public const string RolesManage = "company.roles.manage";

    public static IReadOnlyList<string> Delegable { get; } = [ProfileEdit, UsersRead];
    public static IReadOnlyList<string> All { get; } = [ProfileRead, ProfileEdit, UsersRead, UsersManage, RolesManage];
}
