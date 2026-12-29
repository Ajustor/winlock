namespace WinLock.Setup;

internal static class Package
{
    /// <summary>True if any version of the package is registered on this PC.</summary>
    public static bool IsInstalled(string upgradeCode) =>
        NativeMethods.MsiEnumRelatedProducts(upgradeCode, 0, 0, new char[39]) == 0;
}
