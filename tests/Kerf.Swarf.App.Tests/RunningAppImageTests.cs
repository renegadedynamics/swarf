using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Whether Swarf is running from its own AppImage (RunningAppImage): laid out in temporary folders as the AppImage
/// runtime and Velopack lay them out, on whatever platform runs the tests.
/// </summary>
public sealed class RunningAppImageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", "appimage " + Guid.NewGuid().ToString("N"));

    public RunningAppImageTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>An ELF header with the AppImage specification's mark at byte 8 ("AI", type 2), then filler.</summary>
    private static readonly byte[] AppImageHead = [0x7F, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1, 0, (byte)'A', (byte)'I', 2, 0, 0, 0, 0, 0];

    private string File(string relative, byte[]? content = null)
    {
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, content ?? [1, 2, 3]);
        return path;
    }

    /// <summary>A mounted AppImage as Velopack packs it: the program in usr/bin, its updater and manifest beside it.</summary>
    private (string AppDir, string Program) Mounted(string name, string program, bool velopack = true)
    {
        var appDir = Path.Combine(_folder, "tmp", ".mount_" + name);
        var path = File(Path.Combine(appDir, "usr", "bin", program));
        if (velopack)
        {
            File(Path.Combine(appDir, "usr", "bin", RunningAppImage.Updater));
            File(Path.Combine(appDir, "usr", "bin", RunningAppImage.Manifest));
        }

        return (appDir, path);
    }

    private static Func<string, string?> Environment(string? appImage, string? appDir) =>
        name => name switch { "APPIMAGE" => appImage, "APPDIR" => appDir, _ => null };

    [Fact]
    public void Swarfs_own_AppImage_is_found()
    {
        var appImage = File("Applications/Swarf.AppImage", AppImageHead);
        var (appDir, program) = Mounted("SwarfAb12", "Swarf");

        // As a full path (on Windows, where the tests also run, with its separators).
        Assert.Equal(Path.GetFullPath(appImage), RunningAppImage.Find(Environment(appImage, appDir), program));
    }

    [Fact]
    public void An_APPIMAGE_inherited_from_another_programs_AppImage_isnt_taken_for_Swarfs()
    {
        // An editor packed as an AppImage (by Velopack too, the hardest case), and a Swarf built from source run from a
        // terminal inside it: both variables are the editor's, and true of the editor.
        var editor = File("Applications/Editor.AppImage", AppImageHead);
        var (editorDir, _) = Mounted("EditorCd34", "editor");
        var swarf = File("source/swarf/bin/Release/Swarf");

        Assert.Null(RunningAppImage.Find(Environment(editor, editorDir), swarf));

        // Nor a Swarf AppImage unpacked by hand (--appimage-extract) and run from there, inside the editor.
        var unpacked = File("Downloads/squashfs-root/usr/bin/Swarf");
        File("Downloads/squashfs-root/usr/bin/" + RunningAppImage.Updater);
        File("Downloads/squashfs-root/usr/bin/" + RunningAppImage.Manifest);
        Assert.Null(RunningAppImage.Find(Environment(editor, editorDir), unpacked));
    }

    [Fact]
    public void An_APPIMAGE_that_isnt_the_AppImage_file_this_runs_from_is_refused()
    {
        var (appDir, program) = Mounted("SwarfAb12", "Swarf");

        // Not an AppImage at all: a plain file, a folder, a file that isn't there.
        Assert.Null(RunningAppImage.Find(Environment(File("Downloads/notes.txt"), appDir), program));
        Assert.Null(RunningAppImage.Find(Environment(_folder, appDir), program));
        Assert.Null(RunningAppImage.Find(Environment(Path.Combine(_folder, "gone.AppImage"), appDir), program));
        // An ELF program without the AppImage mark.
        Assert.Null(RunningAppImage.Find(Environment(File("bin/tool", [0x7F, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1, 0, 0, 0, 0, 0]), appDir), program));
        // Relative paths, which no runtime sets.
        Assert.Null(RunningAppImage.Find(Environment("Swarf.AppImage", appDir), program));
    }

    [Fact]
    public void Without_APPDIR_or_Velopacks_layout_it_isnt_an_AppImage()
    {
        var appImage = File("Applications/Swarf.AppImage", AppImageHead);
        var (appDir, program) = Mounted("SwarfAb12", "Swarf");

        Assert.Null(RunningAppImage.Find(Environment(appImage, null), program));
        Assert.Null(RunningAppImage.Find(Environment(null, appDir), program));
        Assert.Null(RunningAppImage.Find(Environment(appImage, appDir), null));

        // A program in some other usr/bin: Velopack's locator looks only for "/usr/bin/" in the path; this is stricter.
        var (otherDir, _) = Mounted("Other", "Swarf");
        Assert.Null(RunningAppImage.Find(Environment(appImage, otherDir), program));
        Assert.Null(RunningAppImage.Find(Environment(appImage, appDir), File("usr/bin/Swarf")));

        // Inside APPDIR, but not packed by Velopack: no updater beside it.
        var (bare, bareProgram) = Mounted("Bare", "Swarf", velopack: false);
        Assert.Null(RunningAppImage.Find(Environment(appImage, bare), bareProgram));
    }

    // ----- Paths reached through symbolic links

    [Fact]
    public void An_APPDIR_reached_through_a_symbolic_link_is_still_Swarfs_own()
    {
        // Links need no privilege on Linux and macOS, where AppImages run; Windows' tests have no AppImage to find.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // As on Fedora Silverblue (/home is /var/home), or a TMPDIR through a link: the runtime names $APPDIR by the
        // link, and /proc/self/exe gives the program's real path.
        var appImage = File("Applications/Swarf.AppImage", AppImageHead);
        var (realDir, program) = Mounted("SwarfAb12", "Swarf");
        var linked = Path.Combine(_folder, "linked-tmp");
        Directory.CreateSymbolicLink(linked, Path.Combine(_folder, "tmp"));
        var appDir = Path.Combine(linked, Path.GetFileName(realDir));

        Assert.Equal(Path.GetFullPath(appImage), RunningAppImage.Find(Environment(appImage, appDir), RunningAppImage.RealPath(program), out var doubt));
        Assert.Null(doubt);

        // And the other way about: the program's path through the link, $APPDIR real.
        Assert.Equal(Path.GetFullPath(appImage), RunningAppImage.Find(Environment(appImage, realDir), Path.Combine(appDir, "usr", "bin", "Swarf")));
    }

    [Fact]
    public void Real_paths_follow_links_in_any_folder_and_stop_at_a_loop()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var target = Directory.CreateDirectory(Path.Combine(_folder, "var", "home")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(_folder, "home"), Path.Combine("var", "home")); // relative, as /home is
        Directory.CreateSymbolicLink(Path.Combine(_folder, "hop"), Path.Combine(_folder, "home"));
        Assert.Equal(RunningAppImage.RealPath(Path.Combine(target, "me")), RunningAppImage.RealPath(Path.Combine(_folder, "hop", "me")));

        System.IO.File.CreateSymbolicLink(Path.Combine(_folder, "loop"), Path.Combine(_folder, "loop"));
        Assert.EndsWith("loop", RunningAppImage.RealPath(Path.Combine(_folder, "loop")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_near_miss_is_said_with_the_paths_not_passed_over_in_silence()
    {
        var appImage = File("Applications/Swarf.AppImage", AppImageHead);
        var (appDir, program) = Mounted("SwarfAb12", "Swarf");
        var (otherDir, _) = Mounted("Other", "Swarf");

        // Velopack's updater beside the program, but $APPDIR somewhere else: not taken, and said, naming both folders.
        Assert.Null(RunningAppImage.Find(Environment(appImage, otherDir), program, out var doubt));
        Assert.Contains(RunningAppImage.RealPath(Path.GetDirectoryName(program)!), doubt, StringComparison.Ordinal);
        Assert.Contains(RunningAppImage.RealPath(Path.Combine(otherDir, "usr", "bin")), doubt, StringComparison.Ordinal);

        // $APPIMAGE not an AppImage file, all else right: said too.
        Assert.Null(RunningAppImage.Find(Environment(File("Downloads/notes.txt"), appDir), program, out doubt));
        Assert.Contains("isn't an AppImage file", doubt, StringComparison.Ordinal);

        // A source build inside another program's AppImage has no updater beside it: nothing to doubt, nothing said.
        var editor = File("Applications/Editor.AppImage", AppImageHead);
        var (editorDir, _) = Mounted("EditorCd34", "editor");
        Assert.Null(RunningAppImage.Find(Environment(editor, editorDir), File("source/swarf/bin/Release/Swarf"), out doubt));
        Assert.Null(doubt);
    }
}
