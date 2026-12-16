namespace SISB.Web.UI.Security;

public static class SisbRoles
{
    public const string Owner = "Owner";
    public const string Manager = "Manager";
    public const string SalesStaff = "Sales Staff";

    public static IReadOnlyList<string> All { get; } =
        new[] { Owner, Manager, SalesStaff };

    public static bool IsSupported(string? role) =>
        !string.IsNullOrWhiteSpace(role) &&
        All.Contains(role, StringComparer.Ordinal);
}
