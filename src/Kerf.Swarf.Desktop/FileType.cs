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
/// The registry work is FileTypeRegistry's, in the app, where a test runs it on Windows; this gives it the real keys.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class FileType
{
    private const string Classes = @"Software\Classes", FileExts = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

    private static string Program => Environment.ProcessPath ?? throw new InvalidOperationException("Swarf can't tell where it is running from.");

    private static string Icon()
    {
        var icon = Path.Combine(AppContext.BaseDirectory, "swarf-document.ico");
        return File.Exists(icon) ? icon : throw new FileNotFoundException("The document icon isn't beside Swarf.", icon);
    }

    /// <summary>Writes the keys, tells Windows the associations changed (so Explorer shows the icon), and says what
    /// was done.</summary>
    public static string Register()
    {
        var program = Program;
        var icon = Icon();
        using (var classes = Registry.CurrentUser.CreateSubKey(Classes))
        {
            FileTypeRegistry.Register(classes, program, icon);
        }

        Changed();
        return $".swarf files now open with Swarf ({program}), with Swarf's document icon.";
    }

    /// <summary>The installer's and updater's hook (FileTypeRegistry.Associate).</summary>
    public static void Associate(bool afterUpdate)
    {
        var program = Program;
        var icon = Icon();
        using var classes = Registry.CurrentUser.CreateSubKey(Classes);
        using var fileExts = Registry.CurrentUser.OpenSubKey(FileExts);
        if (FileTypeRegistry.Associate(classes, fileExts, program, icon, afterUpdate))
        {
            Changed();
        }
    }

    /// <summary>The uninstaller's hook (FileTypeRegistry.Unregister).</summary>
    public static void Unregister()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(Classes, writable: true);
        using var fileExts = Registry.CurrentUser.OpenSubKey(FileExts);
        if (classes is not null && FileTypeRegistry.Unregister(classes, fileExts, Program))
        {
            Changed();
        }
    }

    private static void Changed() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED, SHCNF_IDLIST

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
