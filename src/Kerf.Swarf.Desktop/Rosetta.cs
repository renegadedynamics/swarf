using System.Runtime.InteropServices;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Whether this is Swarf for Intel Macs running on Apple silicon, through Rosetta 2. Neither Mac installer refuses the
/// other kind of Mac (pack.sh says why), and the Intel build does run on Apple silicon, slower: so Swarf says so, rather
/// than leave a maker on the wrong package, which would keep updating as the wrong one.
/// </summary>
internal static partial class Rosetta
{
    public const string Warning = "This is Swarf for Intel Macs, running on Apple silicon through Rosetta, so slower than it need be, " +
        "and its updates stay Intel ones. Install Swarf-osx-Setup.pkg, the package for Apple silicon, from https://github.com/renegadedynamics/swarf/releases. " +
        "Your preferences and files are kept outside the app, so they stay whichever you install.";

    /// <summary>True if this process is an Intel one translated by Rosetta (macOS's sysctl.proc_translated is 1).</summary>
    public static bool Translated()
    {
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return false;
        }

        var size = (nint)sizeof(int);
        return SysctlByName("sysctl.proc_translated", out var translated, ref size, IntPtr.Zero, 0) == 0 && translated == 1;
    }

    [LibraryImport("libc", EntryPoint = "sysctlbyname", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SysctlByName(string name, out int value, ref nint size, IntPtr newValue, nint newSize);
}
