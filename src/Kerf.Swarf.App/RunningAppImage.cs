namespace Kerf.Swarf.App;

/// <summary>
/// Whether this process is Swarf running from its own AppImage, and which file that is. $APPIMAGE alone can't say: the
/// AppImage runtime sets APPIMAGE and APPDIR for the program it starts, and whatever that program starts inherits them,
/// so a Swarf built from source and run from a terminal inside an AppImage-packaged editor sees the editor's. Trusting
/// it would point Swarf's menu entry and .swarf files at the editor, and the update check and "Use Swarf in Claude
/// Code" would act on the wrong file.
///
/// So, as Velopack 1.2.161's LinuxVelopackLocator decides it is in a packaged app (the program in the AppImage's
/// usr/bin, with Velopack's updater, UpdateNix, and the package's manifest, sq.version, beside it), and more strictly:
/// this process's own program must be in $APPDIR/usr/bin itself, not merely somewhere with /usr/bin/ in its path, and
/// $APPIMAGE must be an AppImage file. Anything else isn't an AppImage, and Swarf offers nothing of an AppImage's.
///
/// What this can't prove: that $APPIMAGE names the very file $APPDIR was mounted from. The runtime records no link
/// between them that can be read back (its FUSE mount is named "squashfuse", and an extracted one's folder is named by
/// a digest), so it rests on the runtime having set both together, which it always does for the program it starts.
/// Velopack itself trusts $APPIMAGE no further.
/// </summary>
public static class RunningAppImage
{
    /// <summary>Velopack's updater for Linux, which it puts beside the program in every AppImage it packs.</summary>
    public const string Updater = "UpdateNix";

    /// <summary>The package's manifest, beside the program (Velopack's CoreUtil.SpecVersionFileName).</summary>
    public const string Manifest = "sq.version";

    /// <summary>The AppImage this process is running from, or null if it isn't running from one of Swarf's.</summary>
    /// <param name="environment">The process's environment (APPIMAGE and APPDIR are read).</param>
    /// <param name="processPath">This process's own program (Environment.ProcessPath).</param>
    public static string? Find(Func<string, string?> environment, string? processPath)
    {
        var appImage = environment("APPIMAGE");
        var appDir = environment("APPDIR");
        if (string.IsNullOrEmpty(appImage) || string.IsNullOrEmpty(appDir) || string.IsNullOrEmpty(processPath) ||
            !Path.IsPathRooted(appImage) || !Path.IsPathRooted(appDir) || !Path.IsPathRooted(processPath))
        {
            return null;
        }

        // The program must be in $APPDIR/usr/bin, where Velopack puts it: one inherited from another program's AppImage
        // has its APPDIR elsewhere.
        var programs = Path.GetFullPath(Path.Combine(appDir, "usr", "bin"));
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(processPath)), programs, StringComparison.Ordinal))
        {
            return null;
        }

        // Packed by Velopack: its updater and the manifest beside the program, as Velopack's locator wants them.
        if (!File.Exists(Path.Combine(programs, Updater)) || !File.Exists(Path.Combine(programs, Manifest)))
        {
            return null;
        }

        return IsAppImageFile(appImage) ? Path.GetFullPath(appImage) : null;
    }

    /// <summary>True if the file is an AppImage (type 1 or 2): an ELF program with "AI" and the type at byte 8, as the
    /// AppImage specification marks one.</summary>
    public static bool IsAppImageFile(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> head = stackalloc byte[11];
            return file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length &&
                   head[0] == 0x7F && head[1] == (byte)'E' && head[2] == (byte)'L' && head[3] == (byte)'F' &&
                   head[8] == (byte)'A' && head[9] == (byte)'I' && head[10] is 1 or 2;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
