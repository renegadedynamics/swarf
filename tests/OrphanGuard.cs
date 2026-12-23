using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Kerf.Swarf.Tests;

/// <summary>
/// Under xUnit v3 the tests run in a process of their own, a child of the test host it reports to (started with
/// <c>@@</c> on its command line). When the host goes (killed when a test overruns the run's hang limit, or crashed),
/// that child is left with no parent and goes on running whatever tests it had, for minutes, with nothing to report to:
/// on 24 November 2026 such children kept running at several cores and gigabytes until a watchdog or the owner killed
/// them. This guard, compiled into every test project, notices within a second or two that the host has gone and ends the
/// child, saying so on its error stream, so the run's failure is what is reported and nothing is left behind.
/// </summary>
internal static class OrphanGuard
{
#pragma warning disable CA2255 // Started once, before any test runs, for the whole test assembly: what module initialisers are for.
    [ModuleInitializer]
    internal static void Start()
#pragma warning restore CA2255
    {
        // Only a child reporting to a host: run on its own (dotnet run, or the exe started by hand) it has none to lose.
        // On Windows an orphan isn't given to another parent, so its parent id never changes: there the guard does nothing.
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsLinux()) || !Environment.GetCommandLineArgs().Contains("@@"))
        {
            return;
        }

        int host;
        try
        {
            host = ParentId();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or IOException or FormatException)
        {
            // The tests are sound without the guard; only a process left behind when its host goes isn't stopped.
            Console.Error.WriteLine($"The test process can't read its parent's id ({e.Message}), so it won't stop on its own if its test host goes.");
            return;
        }

        var watch = new Thread(() =>
        {
            while (ParentId() == host)
            {
                Thread.Sleep(1000);
            }

            Console.Error.WriteLine($"The test host (process {host}) this run reported to has gone, so the tests still running here are stopped.");
            Environment.Exit(3);
        })
        {
            IsBackground = true,
            Name = "Orphan guard",
        };
        watch.Start();
    }

    // The parent's process id: on macOS and Linux an orphan is given to another parent (launchd or init), so a change of
    // parent is the host going. Linux says it in /proc (the fourth field of stat, after the name in brackets, which may
    // itself hold spaces and brackets); macOS only through the C library.
    private static int ParentId()
    {
        if (!OperatingSystem.IsLinux())
        {
            return LibcParentId();
        }

        var stat = File.ReadAllText("/proc/self/stat");
        return int.Parse(stat[(stat.LastIndexOf(')') + 2)..].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    // A plain DllImport, as getppid takes nothing and gives an int, so no marshalling is generated and the test projects
    // needn't allow unsafe code.
    [DllImport("libc", EntryPoint = "getppid")]
    private static extern int LibcParentId();
}
