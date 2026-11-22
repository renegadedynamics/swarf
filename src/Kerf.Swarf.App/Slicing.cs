using System.Diagnostics;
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
/// application bundle, a Windows program, a Linux program or Flatpak's command for it).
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
/// itself on a Mac, on Windows and on Linux (its own package, or Flatpak), and how a file is opened in one, or in the
/// program the system opens a 3MF with where the maker chose that or none is found. The places and the starting are
/// pure, given what exists, so each desktop's rules are tested on any of them.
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
    /// <paramref name="folders"/> lists a folder's folders (Cura's carry its version), and <paramref name="variable"/>
    /// reads an environment variable.
    /// </summary>
    public static IReadOnlyList<Slicer> Find(Desktop desktop, Func<string, bool> exists, Func<string, IEnumerable<string>> folders, Func<string, string?> variable)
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
                // Cura installs to a folder named for its version ("UltiMaker Cura 5.8.1"): the newest-named first.
                Try("UltiMaker Cura", roots.Where(r => r is not null && exists(r))
                                         .SelectMany(r => folders(r!).Where(f => Path.GetFileName(f).StartsWith("UltiMaker Cura", StringComparison.OrdinalIgnoreCase) ||
                                                                                  Path.GetFileName(f).StartsWith("Ultimaker Cura", StringComparison.OrdinalIgnoreCase)))
                                         .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                                         .SelectMany(f => new[] { Path.Combine(f, "UltiMaker-Cura.exe"), Path.Combine(f, "Ultimaker-Cura.exe") }));
                break;
            }

            default:
            {
                var home = variable("HOME");
                // A distribution's package, then Flatpak's command for the system's and the maker's own installations.
                IEnumerable<string?> Bin(string command, string flatpak) =>
                [
                    Path.Combine("/usr/bin", command), Path.Combine("/usr/local/bin", command),
                    Path.Combine("/var/lib/flatpak/exports/bin", flatpak),
                    home is null ? null : Path.Combine(home, ".local", "share", "flatpak", "exports", "bin", flatpak),
                ];
                Try("PrusaSlicer", Bin("prusa-slicer", "com.prusa3d.PrusaSlicer"));
                Try("OrcaSlicer", Bin("orca-slicer", "io.github.softfever.OrcaSlicer"));
                Try("Bambu Studio", Bin("bambu-studio", "com.bambulab.BambuStudio"));
                Try("UltiMaker Cura", Bin("cura", "com.ultimaker.cura"));
                break;
            }
        }

        return found;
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
    /// The folder a file for the slicer is written to: Swarf's own in the system's temporary folder, so it is never
    /// mistaken for the maker's own file, and is cleared of old ones.
    /// </summary>
    public static string Folder(string temporary) => Path.Combine(temporary, "Swarf", "slicer");
}

/// <summary>
/// "Open in slicer" on the desktop: the slicers found, the one the maker chose (a preference: per machine, never in the
/// model's file), and writing a file and opening it in that slicer. The file is written to <see cref="Slicers.Folder"/>
/// under the document's name, overwriting the one written before, so a slicer that keeps it open can load it again (most
/// offer to, or do, when it changes on disk); where it can't be overwritten (a slicer holding it locked, on Windows), the
/// next free name is taken, said. Files there older than a week are cleared each time one is written.
/// </summary>
public sealed class SlicerService(Desktop desktop, IReadOnlyList<Slicer> installed, ILauncher launcher, IPreferences preferences, string folder,
                                  Func<DateTimeOffset> now)
{
    /// <summary>How long a file written for a slicer is kept: a week, which is longer than anyone keeps a slicer open.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(7);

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

            return (installed.FirstOrDefault(), $"The slicer chosen before ({kept}) isn't there any more");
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
    /// <see cref="SlicerException"/>, saying why, where the file can't be written or the slicer can't be started.
    /// </summary>
    public (string Path, string? Slicer, IReadOnlyList<string> Notes) Open(byte[] data, string stem, string extension)
    {
        var notes = new List<string>();
        var (slicer, note) = Chosen();
        if (note is not null)
        {
            notes.Add(note);
        }

        string path;
        try
        {
            Directory.CreateDirectory(folder);
            Clear(stem);
            path = Write(data, Safe(stem), extension, notes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SlicerException($"The file for the slicer couldn't be written in {folder}: {e.Message}", "swarf.slicer-not-written");
        }

        try
        {
            launcher.Start(Slicers.Start(desktop, slicer, path));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw new SlicerException(slicer is { } s
                    ? $"{s.Name} couldn't be started ({e.Message}). The file is written, at {path}: open it from {s.Name}."
                    : $"The system couldn't open the file ({e.Message}). It is written, at {path}: open it from your slicer.",
                "swarf.slicer-not-started");
        }

        return (path, slicer?.Name, notes);
    }

    // Overwrites the file of that name so the slicer can load it again; where that is refused, the next free name.
    private string Write(byte[] data, string stem, string extension, List<string> notes)
    {
        for (var n = 1; ; n++)
        {
            var path = Path.Combine(folder, n == 1 ? $"{stem}.{extension}" : $"{stem} ({n}).{extension}");
            try
            {
                File.WriteAllBytes(path, data);
                if (n > 1)
                {
                    notes.Add($"{stem}.{extension} couldn't be overwritten (a slicer may hold it open), so this is {Path.GetFileName(path)}");
                }

                return path;
            }
            catch (IOException) when (n < 20)
            {
            }
        }
    }

    // Files written for a slicer more than a week ago, but for this document's.
    private void Clear(string stem)
    {
        foreach (var old in Directory.EnumerateFiles(folder))
        {
            try
            {
                if (now() - File.GetLastWriteTimeUtc(old) > Kept && !Path.GetFileName(old).StartsWith(Safe(stem), StringComparison.Ordinal))
                {
                    File.Delete(old);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // One held open is left for next time.
            }
        }
    }

    // A document's name as a file's, on every desktop: no folder separators or characters Windows refuses.
    internal static string Safe(string stem)
    {
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']));
        var safe = new string([.. stem.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c)]).Trim().TrimEnd('.');
        return safe.Length == 0 ? "Model" : safe;
    }
}
