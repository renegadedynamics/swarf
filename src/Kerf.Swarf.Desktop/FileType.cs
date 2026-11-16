using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Registers .swarf files with this Swarf, for the current user only (no administrator needed): the document icon, and
/// "open" running this program with the file. Only when the user asks, from the palette; nothing is registered by
/// itself. Running it again from another copy of Swarf points the files at that copy.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class FileType
{
    public const string Extension = ".swarf", ProgId = "Swarf.Sheet";

    /// <summary>The keys and values to write under HKEY_CURRENT_USER\Software\Classes, for a program and its icon.</summary>
    public static IReadOnlyList<(string Key, string? Name, string Value)> Keys(string program, string icon) =>
    [
        (Extension, null, ProgId),
        (Extension, "Content Type", "application/json"),
        (ProgId, null, "Swarf sheet"),
        ($@"{ProgId}\DefaultIcon", null, icon),
        ($@"{ProgId}\shell\open\command", null, $"\"{program}\" \"%1\""),
    ];

    /// <summary>Writes the keys, tells Windows the associations changed (so Explorer shows the icon), and says what
    /// was done.</summary>
    public static string Register()
    {
        var program = Environment.ProcessPath ?? throw new InvalidOperationException("Swarf can't tell where it is running from.");
        var icon = Path.Combine(AppContext.BaseDirectory, "swarf-document.ico");
        if (!File.Exists(icon))
        {
            throw new FileNotFoundException("The document icon isn't beside Swarf.", icon);
        }

        using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        foreach (var (key, name, value) in Keys(program, icon))
        {
            using var k = classes.CreateSubKey(key);
            k.SetValue(name ?? "", value);
        }

        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED, SHCNF_IDLIST
        return $".swarf files now open with Swarf ({program}), with Swarf's document icon.";
    }

    /// <summary>Removes the keys this Swarf wrote (the uninstaller's), if .swarf files still point at it; another
    /// program's claim on .swarf is left alone.</summary>
    public static void Unregister()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        if (classes is null)
        {
            return;
        }

        using (var extension = classes.OpenSubKey(Extension))
        {
            if (extension?.GetValue("") is not string progId || progId != ProgId)
            {
                return;
            }
        }

        classes.DeleteSubKeyTree(Extension, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED, SHCNF_IDLIST
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
