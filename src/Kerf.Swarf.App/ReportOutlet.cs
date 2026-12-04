using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Kerf.Swarf.App;

/// <summary>
/// Where a report goes once the maker has seen it (<see cref="ProblemReport"/>): the head's. On the desktop the zip is
/// written into Swarf's own folder, the mail program opened and the zip's folder shown (<see cref="FileReportOutlet"/>);
/// in the browser the zip is downloaded and the mail link opened. Nothing is ever sent: the maker sends the mail. The tests
/// give one of their own, so no test opens a program or a window.
/// </summary>
public interface IReportOutlet
{
    /// <summary>Whether the zip is downloaded (the browser), not written to a folder that can be shown.</summary>
    bool Downloads { get; }

    /// <summary>The folder the zips are written to and stay in (nothing deletes them), as the maker is told it; null where
    /// they are downloaded.</summary>
    string? Keeps { get; }

    /// <summary>Writes or downloads the zip; returns where it is, a whole path on the desktop, its name in the browser.
    /// Throws an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> where it can't be written.</summary>
    Task<string> PutAsync(string name, byte[] zip);

    /// <summary>Opens the maker's mail program on the mail link; false where it couldn't (none is set up, say).</summary>
    Task<bool> OpenMailAsync(Uri mail);

    /// <summary>Shows the folder the zip is in, the zip selected where the system can; false where it couldn't.</summary>
    Task<bool> ShowAsync(string path);
}

/// <summary>A program to start, as the system starts it: by name with its arguments, or a link the shell opens.</summary>
/// <param name="ExitCounts">Whether its exit code says if it worked (open and xdg-open's do; Explorer's doesn't).</param>
/// <param name="Raw">The arguments as one line, where the program reads them so (Explorer's <c>/select,"path"</c>).</param>
public sealed record Launch(string File, IReadOnlyList<string> Arguments, bool ExitCounts, bool Shell = false, string? Raw = null);

/// <summary>Starts programs (<see cref="SystemPrograms"/>); the tests give one that only records what it was asked.</summary>
public interface IPrograms
{
    /// <summary>Starts it; false where it couldn't be started, or said it failed.</summary>
    Task<bool> RunAsync(Launch launch);
}

/// <summary>Which program does each step on each system: pure, so every system's is tested on any.</summary>
public static class ReportLaunches
{
    /// <summary>The system's own way to open a mail link: its default mail program.</summary>
    public static Launch Mail(OSPlatform platform, Uri mail) =>
        platform == OSPlatform.Windows ? new Launch(mail.OriginalString, [], ExitCounts: false, Shell: true)
        : platform == OSPlatform.OSX ? new Launch("open", [mail.OriginalString], ExitCounts: true)
        : new Launch("xdg-open", [mail.OriginalString], ExitCounts: true);

    /// <summary>The system's file manager on the zip's folder: Finder and Explorer with the zip selected, and on Linux
    /// the folder, opened by whatever opens folders (xdg-open can't select a file).</summary>
    public static Launch Folder(OSPlatform platform, string zip) =>
        platform == OSPlatform.Windows ? new Launch("explorer.exe", [], ExitCounts: false, Raw: $"/select,\"{zip}\"")
        : platform == OSPlatform.OSX ? new Launch("open", ["-R", zip], ExitCounts: true)
        : new Launch("xdg-open", [Path.GetDirectoryName(zip) ?? zip], ExitCounts: true);

    /// <summary>This system.</summary>
    public static OSPlatform Here =>
        OperatingSystem.IsWindows() ? OSPlatform.Windows : OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux;
}

/// <summary>Starts programs for real: the desktop's.</summary>
public sealed class SystemPrograms : IPrograms
{
    /// <summary>How long a program whose exit code counts is waited for: open and xdg-open hand over and exit at once;
    /// one still running after this has started what it starts.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    public async Task<bool> RunAsync(Launch launch)
    {
        var start = new ProcessStartInfo(launch.File) { UseShellExecute = launch.Shell };
        if (launch.Raw is { } raw)
        {
            start.Arguments = raw;
        }

        foreach (var argument in launch.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return launch.Shell; // the shell handed it to a program already running
            }

            if (!launch.ExitCounts)
            {
                return true;
            }

            using var patience = new CancellationTokenSource(Patience);
            try
            {
                await process.WaitForExitAsync(patience.Token);
            }
            catch (OperationCanceledException)
            {
                return true;
            }

            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            // No such program (no xdg-open), or nothing set to open a mail link (Windows' shell): said by the caller.
            return false;
        }
    }
}

/// <summary>The desktop's: the zip written into <c>reports</c> in Swarf's own folder, beside the preferences (C23: Swarf
/// writes outside its own folders only when asked), the mail program and the folder opened by the system's own programs.
/// The zips stay there: nothing deletes them, as the maker may not have sent one yet.</summary>
public sealed class FileReportOutlet(string folder, IPrograms programs, OSPlatform platform, Func<string, byte[], Task>? write = null) : IReportOutlet
{
    public FileReportOutlet(string folder)
        : this(folder, new SystemPrograms(), ReportLaunches.Here)
    {
    }

    /// <summary>Where the zips are written.</summary>
    public string Folder { get; } = Path.Combine(folder, "reports");

    public bool Downloads => false;

    public string? Keeps => Folder;

    // How the bytes reach the disk: the tests give one that fails halfway.
    private readonly Func<string, byte[], Task> _write = write ?? ((path, bytes) => File.WriteAllBytesAsync(path, bytes));

    /// <summary>Written under a temporary name in the same folder, then moved into place, so a write that fails (a full
    /// disk) never leaves half a zip under the report's name; the temporary file is deleted.</summary>
    public async Task<string> PutAsync(string name, byte[] zip)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name);
        var writing = Path.Combine(Folder, $".{name}.{Guid.NewGuid():N}.part");
        try
        {
            await _write(writing, zip);
            File.Move(writing, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(writing);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Left behind with a name of its own, never the report's: the failure that matters is said by the caller.
            }

            throw;
        }

        return path;
    }

    public Task<bool> OpenMailAsync(Uri mail) => programs.RunAsync(ReportLaunches.Mail(platform, mail));

    public Task<bool> ShowAsync(string path) => programs.RunAsync(ReportLaunches.Folder(platform, path));
}
