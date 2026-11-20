using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Kerf.Swarf.App;

/// <summary>
/// Windows' .swarf file type in the registry: read, written and removed under the keys it's given. The desktop head
/// (FileType) gives it the real ones, HKEY_CURRENT_USER\Software\Classes and Explorer's FileExts; the tests give it a
/// throwaway tree of their own on Windows, so what the installer, the updater and the uninstaller do is run, not only
/// read. What's decided is FileTypeClaim's, tested on every platform.
/// </summary>
[SupportedOSPlatform("windows")]
public static class FileTypeRegistry
{
    public const string Extension = ".swarf", ProgId = "Swarf.Graph";

    /// <summary>The keys and values to write under the classes key, for a program and its icon.</summary>
    public static IReadOnlyList<(string Key, string? Name, string Value)> Keys(string program, string icon) =>
    [
        (Extension, null, ProgId),
        (Extension, "Content Type", "application/json"),
        (ProgId, null, "Swarf graph"),
        ($@"{ProgId}\DefaultIcon", null, icon),
        ($@"{ProgId}\shell\open\command", null, FileTypeClaim.OpenCommand(program)),
    ];

    /// <summary>Whether .swarf is still this Swarf's (FileTypeClaim).</summary>
    /// <param name="classes">HKCU\Software\Classes, or a test's stand-in.</param>
    /// <param name="fileExts">HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts, or a test's; null to judge
    /// only what Swarf itself writes, leaving the maker's choice in Open with out.</param>
    /// <param name="program">This Swarf's program.</param>
    public static FileTypeClaim.Standing Standing(RegistryKey? classes, RegistryKey? fileExts, string program)
    {
        using var extension = classes?.OpenSubKey(Extension);
        using var command = classes?.OpenSubKey($@"{ProgId}\shell\open\command");
        using var userChoice = fileExts?.OpenSubKey($@"{Extension}\UserChoice");
        return FileTypeClaim.Judge(extension?.GetValue("") as string, command?.GetValue("") as string, userChoice?.GetValue("ProgId") as string, program, ProgId);
    }

    /// <summary>Writes the keys for <paramref name="program"/>.</summary>
    public static void Register(RegistryKey classes, string program, string icon)
    {
        foreach (var (key, name, value) in Keys(program, icon))
        {
            using var k = classes.CreateSubKey(key);
            k.SetValue(name ?? "", value);
        }
    }

    /// <summary>What the installer's and the updater's hook do: installing registers .swarf, as installing implies; an
    /// update registers it again only if it's still this Swarf's or unclaimed, so the maker's choice of another program
    /// (Explorer's UserChoice included) is left alone. True if it registered.</summary>
    public static bool Associate(RegistryKey classes, RegistryKey? fileExts, string program, string icon, bool afterUpdate)
    {
        if (afterUpdate && Standing(classes, fileExts, program) == FileTypeClaim.Standing.Elsewhere)
        {
            return false;
        }

        Register(classes, program, icon);
        return true;
    }

    /// <summary>
    /// The uninstaller's: removes the keys Swarf wrote if they still open this Swarf. It judges only what Swarf wrote
    /// (.swarf's class and Swarf.Graph's command), not Explorer's UserChoice: with the program about to be deleted, a
    /// class of Swarf's left behind would open a program that's gone, whatever the maker chose in Open with (and a maker
    /// who chose Swarf by browsing to it has a UserChoice naming another id for it). Only the update's decision respects
    /// UserChoice. Another program's claim, or another copy of Swarf's, is left alone. True if it removed them.
    /// </summary>
    public static bool Unregister(RegistryKey classes, string program)
    {
        if (Standing(classes, null, program) != FileTypeClaim.Standing.Ours)
        {
            return false;
        }

        classes.DeleteSubKeyTree(Extension, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
        return true;
    }
}
