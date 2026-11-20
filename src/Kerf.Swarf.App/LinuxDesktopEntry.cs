using System.Text;

namespace Kerf.Swarf.App;

/// <summary>
/// Swarf in a Linux desktop's applications menu, with its icon, and .swarf files opening in it (C23; the Linux
/// counterpart of Windows' FileType): the files the freedesktop.org standards read, written under the maker's own data
/// folder ($XDG_DATA_HOME, or ~/.local/share), pointing at the AppImage. An AppImage registers nothing by itself, so the
/// desktop head offers this and never does it unasked. Plain files in, plain files out, so it is tested on every platform.
/// </summary>
/// <param name="dataHome">The maker's data folder (<see cref="DataHome"/>).</param>
/// <param name="appImage">The AppImage's real path ($APPIMAGE): what the menu entry and a double-click start.</param>
public sealed class LinuxDesktopEntry(string dataHome, string appImage)
{
    /// <summary>The name every file is known by: the desktop entry's id, the icons' and the MIME file's, reverse-DNS as
    /// the desktop entry standard recommends, and the macOS bundle's id.</summary>
    public const string Id = "uk.co.renegadedynamics.swarf";

    /// <summary>The .swarf file type. Not registered with IANA, so an x- name, as other applications' own types are.</summary>
    public const string MimeType = "application/x-swarf";

    /// <summary>The key in the desktop entry that says which AppImage it was written for, so a moved AppImage is noticed
    /// (an X- key: the standard leaves those to the application).</summary>
    private const string AppImageKey = "X-Swarf-AppImage";

    public string DataHome { get; } = dataHome;

    public string AppImage { get; } = appImage;

    /// <summary>The maker's data folder by the XDG base directory rules: $XDG_DATA_HOME if it's set to an absolute path
    /// (a relative one is to be ignored), else ~/.local/share.</summary>
    public static string DataHomeFrom(Func<string, string?> environment, string home)
    {
        var xdg = environment("XDG_DATA_HOME");
        return !string.IsNullOrEmpty(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".local", "share");
    }

    public string DesktopFile => Path.Combine(DataHome, "applications", Id + ".desktop");

    public string MimeFile => Path.Combine(DataHome, "mime", "packages", Id + ".xml");

    public string IconFile => Path.Combine(DataHome, "icons", "hicolor", "256x256", "apps", Id + ".png");

    /// <summary>The document icon, named as the MIME type's default icon name (its slash a hyphen).</summary>
    public string DocumentIconFile => Path.Combine(DataHome, "icons", "hicolor", "256x256", "mimetypes", MimeType.Replace('/', '-') + ".png");

    /// <summary>Every file this writes, in the order it writes them.</summary>
    public IReadOnlyList<string> Files => [IconFile, DocumentIconFile, MimeFile, DesktopFile];

    /// <summary>What's there now.</summary>
    public enum Standing
    {
        /// <summary>No menu entry of Swarf's.</summary>
        Absent,

        /// <summary>The entry is there and starts this AppImage.</summary>
        Current,

        /// <summary>The entry starts this AppImage, but some of the other files (an icon, the file type) are missing.</summary>
        Incomplete,

        /// <summary>The entry starts an AppImage that is no longer there (or names none): this one has moved, or the
        /// copy it started was deleted. Nothing else owns the entry.</summary>
        Moved,

        /// <summary>The entry starts another copy of Swarf, which is still there: that copy owns it.</summary>
        OtherCopy,
    }

    /// <summary>Whether the menu entry is there, and whether it starts this AppImage; <paramref name="points"/> is the path
    /// it starts, if it's there and names one.</summary>
    public Standing Check(out string? points)
    {
        points = null;
        if (!File.Exists(DesktopFile))
        {
            return Standing.Absent;
        }

        points = File.ReadLines(DesktopFile).Where(l => l.StartsWith(AppImageKey + "=", StringComparison.Ordinal))
            .Select(l => Unescape(l[(AppImageKey.Length + 1)..])).FirstOrDefault();
        if (points == AppImage)
        {
            return Missing().Count == 0 ? Standing.Current : Standing.Incomplete;
        }

        // A path that's still there is another copy's, even if it's an older download: only one that has gone can be
        // taken over without asking.
        return points is { Length: > 0 } && File.Exists(points) ? Standing.OtherCopy : Standing.Moved;
    }

    /// <summary>Which of the files <see cref="Write"/> writes aren't there.</summary>
    public IReadOnlyList<string> Missing() => Files.Where(f => !File.Exists(f)).ToList();

    /// <summary>Writes the icons, the MIME type and the menu entry, replacing any earlier ones of Swarf's, and returns the
    /// files written. Each is written whole to a temporary file and moved into place, so a desktop reading the folder
    /// never sees half of one.</summary>
    public IReadOnlyList<string> Write(byte[] icon, byte[] documentIcon)
    {
        Put(IconFile, icon);
        Put(DocumentIconFile, documentIcon);
        Put(MimeFile, Encoding.UTF8.GetBytes(MimeXml()));
        Put(DesktopFile, Encoding.UTF8.GetBytes(DesktopEntry(AppImage)));
        return Files;
    }

    /// <summary>Swarf's icon and the .swarf files' icon, 256 pixels square, as this assembly carries them.</summary>
    public static (byte[] Icon, byte[] DocumentIcon) CarriedIcons() => (Resource("Swarf.Icon.png"), Resource("Swarf.DocumentIcon.png"));

    private static byte[] Resource(string name)
    {
        using var stream = typeof(LinuxDesktopEntry).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Swarf was built without its {name}.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>Removes what <see cref="Write"/> wrote, and returns the files that were there. Nothing else in the folders
    /// is touched, and the folders themselves are left: other applications' files share them.</summary>
    public IReadOnlyList<string> Remove()
    {
        var removed = Files.Where(File.Exists).ToList();
        foreach (var file in removed)
        {
            File.Delete(file);
        }

        return removed;
    }

    /// <summary>The menu entry (the desktop entry standard, 1.5): Swarf, its icon, the .swarf type, and the AppImage with
    /// the file to open. TryExec hides the entry if the AppImage is no longer there, rather than leaving one that fails.</summary>
    public static string DesktopEntry(string appImage)
    {
        if (appImage.Contains('\n', StringComparison.Ordinal) || appImage.Contains('\r', StringComparison.Ordinal))
        {
            throw new ArgumentException("A desktop entry can't name a path with a line break in it.", nameof(appImage));
        }

        return $"""
            [Desktop Entry]
            Type=Application
            Name=Swarf
            GenericName=CAD
            Comment=Parametric CAD for makers
            Exec={ExecArgument(appImage)} %f
            TryExec={Escape(appImage)}
            Icon={Id}
            Terminal=false
            Categories=Graphics;3DGraphics;Engineering;
            MimeType={MimeType};
            StartupWMClass=Swarf
            {AppImageKey}={Escape(appImage)}

            """.Replace("\r", "", StringComparison.Ordinal);
    }

    /// <summary>The MIME type (shared-mime-info's format): .swarf files are Swarf graphs, JSON underneath.</summary>
    public static string MimeXml() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
          <mime-type type="{MimeType}">
            <comment>Swarf graph</comment>
            <sub-class-of type="application/json"/>
            <glob pattern="*.swarf"/>
          </mime-type>
        </mime-info>

        """.Replace("\r", "", StringComparison.Ordinal);

    /// <summary>
    /// A path as one argument of Exec: in double quotes, with ", `, $ and \ escaped by a backslash inside them, then the
    /// string's own escaping (a backslash doubled) on top, as the standard says; and % doubled, as it starts a field code.
    /// So /home/me/My Apps/Swarf.AppImage stays one argument.
    /// </summary>
    internal static string ExecArgument(string path)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in path)
        {
            quoted.Append(c switch
            {
                '"' or '`' or '$' or '\\' => "\\" + c,
                '%' => "%%",
                _ => c.ToString(),
            });
        }

        return Escape(quoted.Append('"').ToString());
    }

    /// <summary>A desktop entry's string escaping: a backslash written as two.</summary>
    private static string Escape(string value) => value.Replace("\\", @"\\", StringComparison.Ordinal);

    private static string Unescape(string value) => value.Replace(@"\\", "\\", StringComparison.Ordinal);

    private static void Put(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".swarf-writing";
        File.WriteAllBytes(temporary, content);
        File.Move(temporary, file, overwrite: true);
    }
}
