using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Kerf.Swarf.App;
using Microsoft.Win32;

namespace Kerf.Swarf.Desktop;

/// <summary>
/// Registers .swarf files with this Swarf, for the current user only (no administrator needed): the document icon, and
/// "open" running this program with the file. The installer registers them, as installing Swarf implies, and the
/// uninstaller removes them if they're still Swarf's; an update registers them again only if they're still this Swarf's
/// or nothing claims them (FileTypeClaim), never taking them back from what the maker has pointed them at since. The
/// palette's command registers them whenever the maker asks, and from another copy of Swarf points them at that copy.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class FileType
{
    public const string Extension = ".swarf", ProgId = "Swarf.Graph";

    /// <summary>The keys and values to write under HKEY_CURRENT_USER\Software\Classes, for a program and its icon.</summary>
    public static IReadOnlyList<(string Key, string? Name, string Value)> Keys(string program, string icon) =>
    [
        (Extension, null, ProgId),
        (Extension, "Content Type", "application/json"),
        (ProgId, null, "Swarf graph"),
        ($@"{ProgId}\DefaultIcon", null, icon),
        ($@"{ProgId}\shell\open\command", null, FileTypeClaim.OpenCommand(program)),
    ];

    /// <summary>Whether .swarf is still this Swarf's, read from the registry and judged by FileTypeClaim.</summary>
    public static FileTypeClaim.Standing Standing()
    {
        var program = Environment.ProcessPath ?? throw new InvalidOperationException("Swarf can't tell where it is running from.");
        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes");
        using var extension = classes?.OpenSubKey(Extension);
        using var command = classes?.OpenSubKey($@"{ProgId}\shell\open\command");
        using var userChoice = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{Extension}\UserChoice");
        return FileTypeClaim.Judge(extension?.GetValue("") as string, command?.GetValue("") as string, userChoice?.GetValue("ProgId") as string, program, ProgId);
    }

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

    /// <summary>Removes the keys this Swarf wrote (the uninstaller's), if .swarf files still open with it; another
    /// program's claim on .swarf, or another copy of Swarf's, is left alone.</summary>
    public static void Unregister()
    {
        if (Standing() != FileTypeClaim.Standing.Ours)
        {
            return;
        }

        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable: true);
        if (classes is null)
        {
            return;
        }

        classes.DeleteSubKeyTree(Extension, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED, SHCNF_IDLIST
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
