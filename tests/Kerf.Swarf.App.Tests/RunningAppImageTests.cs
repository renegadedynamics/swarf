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
}
