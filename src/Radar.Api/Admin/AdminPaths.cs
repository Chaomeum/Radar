namespace Radar.Api.Admin;

/// <summary>The relative links of the administration resources.</summary>
public static class AdminPaths
{
    public static string Tenant(string code, string? version = null) => $"{ApiRoutes.Prefix(version)}/admin/tenants/{Uri.EscapeDataString(code)}";

    public static string Application(string code, string? version = null) => $"{ApiRoutes.Prefix(version)}/admin/applications/{Uri.EscapeDataString(code)}";

    public static string User(Guid id, string? version = null) => $"{ApiRoutes.Prefix(version)}/admin/users/{id}";

    public static string SubjectTypeAlias(Guid id, string? version = null) => $"{ApiRoutes.Prefix(version)}/admin/subject-type-aliases/{id}";
}
