using Avalonia.Threading;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Where a store made in a test posts what it works out on the thread pool: to the UI thread the test runs on, its
/// dispatcher taken as the store is made. Never <c>Dispatcher.UIThread</c> looked up when a result arrives: Avalonia's
/// headless tests make a new application and dispatcher for each test, and a pool thread that looks the UI thread's
/// dispatcher up between two tests makes the next one its own, so that test fails before it starts ("The calling thread
/// cannot access this object", 24 November 2026: 70 of 200 tests, with a pool thread posting so; none, posting to the
/// dispatcher taken first). A store made off the UI thread has no UI thread to post to, and is refused, saying so.
/// </summary>
internal static class OnUi
{
    public static Action<Action> Post()
    {
        // Avalonia's context is the UI thread's alone; asking for it doesn't look the dispatcher up.
        if (SynchronizationContext.Current is not AvaloniaSynchronizationContext)
        {
            throw new InvalidOperationException("A store that posts to the UI thread was made off it (a plain [Fact] rather than an [AvaloniaFact]?): " +
                                                "it has no UI thread to post to. Give it a post of its own (a => a(), or _ => { }).");
        }

        var ui = Dispatcher.UIThread;
        return a => ui.Post(a);
    }
}
