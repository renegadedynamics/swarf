using System.Diagnostics;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>The three desktops Swarf runs on, for where a slicer is installed and how it is started.</summary>
public enum Desktop
{
    MacOs,
    Windows,
    Linux,
}

/// <summary>
/// A slicer found on this machine: its name as the maker knows it, and what is started to open a file in it (a Mac's
/// application bundle, a Windows program, a Linux program, AppImage, snap or Flatpak's command for it).
/// </summary>
public sealed record Slicer(string Name, string Path);

/// <summary>Starts a program: the real one on the desktop, a stand-in in tests, which must never start anything.</summary>
public interface ILauncher
{
    /// <summary>Starts it. Throws, saying why, where it can't be started.</summary>
    void Start(ProcessStartInfo start);
}

/// <summary>The desktop's launcher: <see cref="Process.Start(ProcessStartInfo)"/>, refused where nothing started.</summary>
public sealed class ProcessLauncher : ILauncher
{
    public void Start(ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("nothing was started");
    }
}

/// <summary>Where a slicer couldn't be found or started, in a maker's words, with a code.</summary>
public sealed class SlicerException(string message, string code) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// The slicers a maker is likely to have (PrusaSlicer, OrcaSlicer, Bambu Studio, UltiMaker Cura), where each installs
/// itself on a Mac, on Windows and on Linux (its own package, an AppImage, a snap or Flatpak), and how a file is opened
/// in one, or in the program the system opens a 3MF with where the maker chose that or none is found. The places and the
/// starting are pure, given what exists, so each desktop's rules are tested on any of them.
/// </summary>
public static class Slicers
{
    /// <summary>The preference that keeps the maker's slicer: its path, or <see cref="SystemChoice"/> for the system's
    /// program for 3MF. Per machine, never in the model's file.</summary>
    public const string Preference = "slicer";

    /// <summary>The preference's value for the program the system opens a 3MF with.</summary>
    public const string SystemChoice = "system";

    /// <summary>The desktop this is.</summary>
    public static Desktop Current => OperatingSystem.IsMacOS() ? Desktop.MacOs : OperatingSystem.IsWindows() ? Desktop.Windows : Desktop.Linux;

    /// <summary>
    /// The slicers installed, in a fixed order (PrusaSlicer, OrcaSlicer, Bambu Studio, Cura), each once, by where each
    /// is put by its own installer. <paramref name="exists"/> says whether a file or folder is there,
    /// <paramref name="list"/> lists what a folder holds (Cura's folders carry its version, AppImages theirs), and
    /// <paramref name="variable"/> reads an environment variable.
    /// </summary>
    public static IReadOnlyList<Slicer> Find(Desktop desktop, Func<string, bool> exists, Func<string, IEnumerable<string>> list, Func<string, string?> variable)
    {
        var found = new List<Slicer>();
        void Try(string name, IEnumerable<string?> paths)
        {
            if (found.Any(s => s.Name == name))
            {
                return;
            }

            if (paths.FirstOrDefault(p => p is not null && exists(p)) is { } path)
            {
                found.Add(new Slicer(name, path));
            }
        }

        // What a folder holds whose name begins with one of the prefixes, newest version first (5.10 after 5.9).
        IEnumerable<string> Versioned(string folder, params string[] prefixes) =>
            exists(folder)
                ? list(folder).Where(f => prefixes.Any(p => Path.GetFileName(f).StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                              .OrderByDescending(VersionOf).ThenByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                : [];

        switch (desktop)
        {
            case Desktop.MacOs:
            {
                var home = variable("HOME");
                IEnumerable<string?> App(params string[] names) =>
                    names.SelectMany(n => new[] { Path.Combine("/Applications", n), home is null ? null : Path.Combine(home, "Applications", n) });
                Try("PrusaSlicer", App("PrusaSlicer.app", Path.Combine("Original Prusa Drivers", "PrusaSlicer.app")));
                Try("OrcaSlicer", App("OrcaSlicer.app"));
                Try("Bambu Studio", App("BambuStudio.app", "Bambu Studio.app"));
                Try("UltiMaker Cura", App("UltiMaker Cura.app", "Ultimaker Cura.app"));
                break;
            }

            case Desktop.Windows:
            {
                string?[] roots = [variable("ProgramFiles"), variable("ProgramFiles(x86)"), variable("LOCALAPPDATA") is { } local ? Path.Combine(local, "Programs") : null];
                IEnumerable<string?> In(params string[] parts) => roots.Select(r => r is null ? null : Path.Combine([r, .. parts]));
                Try("PrusaSlicer", In("Prusa3D", "PrusaSlicer", "prusa-slicer.exe"));
                Try("OrcaSlicer", In("OrcaSlicer", "orca-slicer.exe"));
                Try("Bambu Studio", In("Bambu Studio", "bambu-studio.exe"));
                // Cura installs to a folder named for its version ("UltiMaker Cura 5.8.1"): the newest first.
                Try("UltiMaker Cura", roots.Where(r => r is not null)
                                         .SelectMany(r => Versioned(r!, "UltiMaker Cura", "Ultimaker Cura"))
                                         .SelectMany(f => new[] { Path.Combine(f, "UltiMaker-Cura.exe"), Path.Combine(f, "Ultimaker-Cura.exe") }));
                break;
            }

            default:
            {
                var home = variable("HOME");
                // A distribution's package, a snap, Flatpak's command for the system's and the maker's own installations,
                // then an AppImage where people keep them (~/Applications, as AppImageLauncher puts them), newest first.
                IEnumerable<string?> Bin(string command, string snap, string flatpak, params string[] appImages) =>
                [
                    Path.Combine("/usr/bin", command), Path.Combine("/usr/local/bin", command), Path.Combine("/snap/bin", snap),
                    Path.Combine("/var/lib/flatpak/exports/bin", flatpak),
                    home is null ? null : Path.Combine(home, ".local", "share", "flatpak", "exports", "bin", flatpak),
                    .. home is null ? [] : Versioned(Path.Combine(home, "Applications"), appImages).Where(f => f.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)),
                ];
                Try("PrusaSlicer", Bin("prusa-slicer", "prusa-slicer", "com.prusa3d.PrusaSlicer", "PrusaSlicer"));
                Try("OrcaSlicer", Bin("orca-slicer", "orcaslicer", "io.github.softfever.OrcaSlicer", "OrcaSlicer"));
                Try("Bambu Studio", Bin("bambu-studio", "bambu-studio", "com.bambulab.BambuStudio", "Bambu_Studio", "BambuStudio"));
                Try("UltiMaker Cura", Bin("cura", "cura-slicer", "com.ultimaker.cura", "UltiMaker-Cura", "Ultimaker-Cura", "Cura"));
                break;
            }
        }

        return found;
    }

    /// <summary>The version a folder's or a file's name carries ("UltiMaker Cura 5.10.0" is 5.10.0), compared as numbers;
    /// none is 0.</summary>
    internal static Version VersionOf(string path)
    {
        var name = Path.GetFileName(path);
        var match = System.Text.RegularExpressions.Regex.Match(name, @"(\d+)(\.\d+){0,3}");
        return match.Success && Version.TryParse(match.Value.Contains('.') ? match.Value : match.Value + ".0", out var v) ? v : new Version(0, 0);
    }

    /// <summary>
    /// How a file is opened in a slicer, or, with none, in the program the system opens it with: on a Mac by
    /// <c>open</c> (with <c>-a</c> and the application for a slicer), on Windows the program itself, or the file by the
    /// shell, on Linux the program itself, or <c>xdg-open</c>. Every path is an argument of its own, never joined into a
    /// command line, so a space or a quote in it is only itself.
    /// </summary>
    public static ProcessStartInfo Start(Desktop desktop, Slicer? slicer, string file)
    {
        var start = new ProcessStartInfo { UseShellExecute = false };
        switch (desktop, slicer)
        {
            case (Desktop.MacOs, { } s):
                start.FileName = "open";
                start.ArgumentList.Add("-a");
                start.ArgumentList.Add(s.Path);
                start.ArgumentList.Add(file);
                break;
            case (Desktop.MacOs, null):
                start.FileName = "open";
                start.ArgumentList.Add(file);
                break;
            case (Desktop.Windows, null):
                // The shell opens the file with the program the maker's system chose for .3mf.
                start.FileName = file;
                start.UseShellExecute = true;
                break;
            case (_, { } s):
                start.FileName = s.Path;
                start.ArgumentList.Add(file);
                break;
            default:
                start.FileName = "xdg-open";
                start.ArgumentList.Add(file);
                break;
        }

        return start;
    }

    /// <summary>
    /// The folder a file for the slicer is written to: the maker's own, never a folder other people on the machine share
    /// (on Linux the system's temporary folder is everyone's /tmp): on a Mac <c>~/Library/Caches/Swarf/slicer</c>; on
    /// Windows <c>%LOCALAPPDATA%\Swarf\slicer</c>; on Linux <c>$XDG_RUNTIME_DIR/swarf/slicer</c> where it is set (the
    /// user's own, cleared at logout), else <c>$XDG_CACHE_HOME/swarf/slicer</c>, else <c>~/.cache/swarf/slicer</c>. Null
    /// where there is none of those to start from.
    /// </summary>
    public static (string Root, string Folder)? Folder(Desktop desktop, Func<string, string?> variable)
    {
        static string? Set(string? value) => string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ? null : value;
        var home = Set(variable("HOME"));
        var (root, swarf) = desktop switch
        {
            Desktop.MacOs => (home is null ? null : Path.Combine(home, "Library", "Caches"), "Swarf"),
            Desktop.Windows => (Set(variable("LOCALAPPDATA")), "Swarf"),
            _ => (Set(variable("XDG_RUNTIME_DIR")) ?? Set(variable("XDG_CACHE_HOME")) ?? (home is null ? null : Path.Combine(home, ".cache")), "swarf"),
        };
        return root is null ? null : (Path.Combine(root, swarf), Path.Combine(root, swarf, "slicer"));
    }
}

/// <summary>
/// "Open in slicer" on the desktop: the slicers found, the one the maker chose (a preference: per machine, never in the
/// model's file), and writing a file and opening it in that slicer. The file is written whole (<see cref="WholeFiles"/>)
/// into Swarf's own folder (<see cref="Slicers.Folder"/>) under the document's name, over the one written before, so a
/// slicer that keeps it open can load it again (most offer to, or do, when it changes on disk); where it can't be
/// overwritten (a slicer holding it locked, on Windows), the next free name is taken, said.
/// </summary>
/// <remarks>
/// **Nothing is ever deleted** but the write's own temporary file: one file a document, written over, is all the folder
/// holds, so there is nothing to clear, and a rule for clearing is a rule that can delete the wrong thing. Before
/// anything is written, Swarf's folder and the folder it made above it must each be a real folder, not a link to
/// somewhere else (nor a Windows reparse point), and, on a Mac and Linux, the maker's own: each is made owner-only
/// (read, write and enter by its owner alone), which only its owner can do; where any of that fails, nothing is
/// written and that is said.
/// </remarks>
public sealed class SlicerService(Desktop desktop, IReadOnlyList<Slicer> installed, ILauncher launcher, IPreferences preferences, string root, string folder)
{
    /// <summary>The longest a file's name is made from a document's (before its extension and a number), so the path
    /// stays well inside every desktop's limit.</summary>
    public const int LongestName = 80;

    /// <summary>The desktop the service starts programs on.</summary>
    public Desktop Desktop => desktop;

    /// <summary>The slicers found, in a fixed order.</summary>
    public IReadOnlyList<Slicer> Installed => installed;

    /// <summary>The folder files for the slicer are written to.</summary>
    public string Folder => folder;

    /// <summary>
    /// The slicer a file is opened in: the maker's choice where it is still installed; else the only one found, or the
    /// first of several (said by the caller); null for the system's choice of program (chosen, or none found).
    /// </summary>
    public (Slicer? Slicer, string? Note) Chosen()
    {
        var kept = preferences.Get(Slicers.Preference);
        if (kept == Slicers.SystemChoice)
        {
            return (null, null);
        }

        if (kept is not null)
        {
            if (installed.FirstOrDefault(s => s.Path == kept) is { } still)
            {
                return (still, null);
            }

            return (installed.FirstOrDefault(), $"The slicer chosen before isn't there any more ({kept})");
        }

        return installed.Count switch
        {
            0 => (null, "No slicer was found in the usual places (PrusaSlicer, OrcaSlicer, Bambu Studio or Cura), so the system's program for 3MF files was used"),
            1 => (installed[0], null),
            _ => (installed[0], $"{installed.Count} slicers are installed; {installed[0].Name} was used, the first found. To use another, choose it in the palette (\"Slicer: use …\")"),
        };
    }

    /// <summary>Keeps the maker's choice: a slicer found, or null for the system's program for 3MF.</summary>
    public void Choose(Slicer? slicer) => preferences.Set(Slicers.Preference, slicer?.Path ?? Slicers.SystemChoice);

    /// <summary>
    /// Writes the file and opens it in the slicer chosen. Gives the path written, the slicer's name (null for the
    /// system's program), and what to say beside (another name taken, the choice made for the maker). Throws
    /// <see cref="SlicerException"/>, saying why, where the folder isn't Swarf's own, the file can't be written, or the
    /// slicer can't be started.
    /// </summary>
    public (string Path, string? Slicer, IReadOnlyList<string> Notes) Open(byte[] data, string stem, string extension)
    {
        var notes = new List<string>();
        var (slicer, note) = Chosen();
        if (note is not null)
        {
            notes.Add(note);
        }

        Prepare(root);
        Prepare(folder);
        var path = Write(data, Safe(stem), extension, notes);
        try
        {
            launcher.Start(Slicers.Start(desktop, slicer, path));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw new SlicerException(slicer is { } s
                    ? $"{s.Name} couldn't be started. The file is written, at {path}: open it from {s.Name}, or choose another slicer (\"Slicer: use …\")."
                    : $"The system couldn't open the file with a program for 3MF. It is written, at {path}: open it from your slicer.",
                "swarf.slicer-not-started");
        }

        return (path, slicer?.Name, notes);
    }

    // A folder of Swarf's: made where it isn't there, owner-only where the desktop has owners; refused where it is a
    // link, a reparse point or not a folder, or isn't the maker's own.
    private void Prepare(string path)
    {
        string Refused(string why) => $"Open in slicer writes only to Swarf's own folder, and {path} {why}, so nothing was written. Remove it, and Swarf makes it again.";
        try
        {
            if (!Directory.Exists(path) && !File.Exists(path) && new FileInfo(path).LinkTarget is null)
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(path);
                }
                else
                {
                    Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            var info = new DirectoryInfo(path);
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new SlicerException(Refused("is a link to somewhere else"), "swarf.slicer-folder-not-own");
            }

            if (!info.Exists)
            {
                throw new SlicerException(Refused("isn't a folder"), "swarf.slicer-folder-not-own");
            }

            if (!OperatingSystem.IsWindows())
            {
                // Only a folder's owner may change who can use it: so this both makes it the maker's alone and finds
                // out whether it is the maker's.
                try
                {
                    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
                catch (UnauthorizedAccessException)
                {
                    throw new SlicerException(Refused("belongs to someone else"), "swarf.slicer-folder-not-own");
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SlicerException($"Swarf's folder for the slicer, {path}, couldn't be made, so nothing was written.", "swarf.slicer-not-written");
        }
    }

    // Over the file of that name, whole, so the slicer can load it again; where that is refused, the next free name.
    private string Write(byte[] data, string stem, string extension, List<string> notes)
    {
        string? why = null;
        for (var n = 1; n <= 20; n++)
        {
            var path = Path.Combine(folder, n == 1 ? $"{stem}.{extension}" : $"{stem} ({n}).{extension}");
            // Never through a link left in the folder, nor over a folder: it is passed over for the next name.
            if (new FileInfo(path).LinkTarget is not null || Directory.Exists(path))
            {
                why ??= new FileInfo(path).LinkTarget is not null ? "a link to somewhere else is there, which Swarf never writes through"
                                                                   : "a folder is there";
                continue;
            }

            try
            {
                WholeFiles.Write(path, data);
                if (n > 1)
                {
                    notes.Add($"{stem}.{extension} wasn't written over ({why}), so this is {Path.GetFileName(path)}");
                }

                return path;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                why ??= "the system refused it: a slicer may hold it open";
            }
        }

        throw new SlicerException($"The file for the slicer couldn't be written in {folder}: the system refused it, and the next 19 names too. Close the slicer's copy and try again.",
                                  "swarf.slicer-not-written");
    }

    // The words Windows keeps for devices: a file can't be called these, with or without an extension.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// A document's name as a file's, on every desktop: no folder separators or characters Windows refuses, no dots or
    /// spaces at either end, never a name Windows keeps for a device, never beginning with a dot (a hidden file, and the
    /// whole-file writer's own), and no longer than <see cref="LongestName"/>.
    /// </summary>
    internal static string Safe(string stem)
    {
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']));
        var safe = new string([.. stem.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c)]);
        if (safe.Length > LongestName)
        {
            safe = safe[..LongestName];
        }

        safe = safe.Trim(' ', '.');
        if (safe.Length == 0)
        {
            return "Model";
        }

        var first = safe.Split('.')[0].TrimEnd(' ');
        return Reserved.Contains(first) ? "_" + safe : safe;
    }
}
