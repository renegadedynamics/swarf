using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xunit;
using Xunit.v3;

[assembly: Kerf.Swarf.App.Tests.CloseWhatTheTestLeftOpen]

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Closes, after each test, every window the test opened and left open. A window left open is never collected, nor is
/// anything it shows: its view, the view's store and evaluator, every result and mesh, and its drawing surface (Skia's,
/// outside the managed heap). Most tests open a window and few close it, so the App suite's process grew by about 18 MB a
/// test, to 8 GB and more (24 November 2026: stopped by the watchdog at 8 and 9.7 GB; unwatched, an orphaned process grew
/// to 35 GB). Closing them here, in one place, keeps each test's leftovers from outliving it, as the app's own windows
/// don't outlive their closing. Each window is closed by the test that opened it, never one another test, running at the
/// same time, still has open.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class CloseWhatTheTestLeftOpenAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test) => LeftOpen.Close(test);
}

/// <summary>The windows open, each with the test that opened it (<see cref="CloseWhatTheTestLeftOpenAttribute"/>).</summary>
internal static class LeftOpen
{
    private static readonly Dictionary<Window, string?> Open = [];

#pragma warning disable CA2255 // Watched once, before any test runs, for the whole test assembly: what module initialisers are for.
    [ModuleInitializer]
    internal static void Watch()
#pragma warning restore CA2255
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            lock (Open)
            {
                Open[window] = TestContext.Current.Test?.UniqueID;
            }
        }, RoutingStrategies.Direct);
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) =>
        {
            lock (Open)
            {
                Open.Remove(window);
            }
        }, RoutingStrategies.Direct);
    }

    public static void Close(IXunitTest test)
    {
        List<Window> left;
        lock (Open)
        {
            left = [.. Open.Where(o => o.Value == test.UniqueID).Select(o => o.Key)];
        }

        if (left.Count > 0 && !Dispatcher.UIThread.CheckAccess())
        {
            // Avalonia's headless tests end on its UI thread, where a window can be closed; off it, waiting for that thread
            // could wait for ever once the test's dispatcher has stopped, so the test is failed, saying why, instead.
            throw new InvalidOperationException($"{test.TestDisplayName} left {left.Count} window(s) open, and they can't be closed off the UI thread.");
        }

        foreach (var window in left)
        {
            window.Close();
            lock (Open)
            {
                Open.Remove(window);
            }
        }
    }
}
