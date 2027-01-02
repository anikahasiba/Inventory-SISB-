namespace SISB.Web.UI.Security;

public static class SisbRoles
{
    public const string Owner = "Owner";
    public const string Manager = "Manager";
    public const string SalesStaff = "Sales Staff";
    public const string Supplier = "Supplier";

    public static IReadOnlyList<string> All { get; } =
        new[] { Owner, Manager, SalesStaff, Supplier };

    // Supplier accounts must be created only through SupplierAccessController,
    // where each Identity user is linked to exactly one SupplierId.
    public static bool IsSupported(string? role) =>
        role is Owner or Manager or SalesStaff;

    public static bool IsSupplier(string? role) =>
        string.Equals(role, Supplier, StringComparison.Ordinal);
}
