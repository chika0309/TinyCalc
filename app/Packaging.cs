using System.Runtime.InteropServices;
using System.Text;

namespace TinyCalc;

/// <summary>
/// Whether the app runs inside an MSIX package (Microsoft Store build)
/// or as the plain zip build. Startup registration differs: the zip
/// build writes the HKCU Run key, the packaged build must use the
/// manifest-declared StartupTask instead (registry writes are
/// virtualised inside a package and would not really register).
/// </summary>
public static class Packaging
{
    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, StringBuilder? name);

    public static bool IsPackaged { get; } = Detect();

    private static bool Detect()
    {
        int len = 0;
        return GetCurrentPackageFullName(ref len, null) != AppModelErrorNoPackage;
    }
}
