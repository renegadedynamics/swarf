using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.VisualTree;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What Swarf says when the 3D view hasn't drawn (BlankViewWatch), on a clock the test sets: nothing depends on real
/// time. The window, the context and Avalonia's report are stood in for, as the headless platform has no OpenGL.
/// </summary>
public sealed class BlankViewWatchTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Stand
    {
        public bool Shown { get; set; }

        public string? Context { get; set; }

        public string? Failure { get; set; }
    }

    private static (MainView View, Window Window, BlankViewWatch Watch, Stand Stand, Clock Clock) Open()
    {
        var view = new MainView();
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        var stand = new Stand();
        var clock = new Clock();
        return (view, window, new BlankViewWatch(view, () => stand.Shown, () => stand.Context, () => stand.Failure, clock), stand, clock);
    }

    private static string? Banner(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "BannerText" && t.IsEffectivelyVisible)?.Text;

    [AvaloniaFact]
    public void A_hidden_or_minimised_window_is_not_accused()
    {
        var (view, window, watch, stand, clock) = Open();

        // Never shown, for a minute: nothing judged.
        for (var s = 0; s <= 60; s++)
        {
            clock.Now += TimeSpan.FromSeconds(1);
            watch.Check();
        }

        Assert.Null(watch.Said);
        Assert.Null(Banner(view));

        // Shown for less than the patience, then hidden again (minimised): the wait starts afresh when it's shown again.
        stand.Shown = true;
        watch.Check();
        clock.Now += BlankViewWatch.Patience - TimeSpan.FromSeconds(1);
        watch.Check();
        stand.Shown = false;
        clock.Now += TimeSpan.FromMinutes(5);
        watch.Check();
        stand.Shown = true;
        watch.Check();
        clock.Now += BlankViewWatch.Patience - TimeSpan.FromSeconds(1);
        watch.Check();
        Assert.Null(watch.Said);
        window.Close();
    }

    [AvaloniaFact]
    public void A_view_not_drawn_yet_is_said_as_that_and_a_late_context_withdraws_it()
    {
        var (view, window, watch, stand, clock) = Open();
        stand.Shown = true;
        watch.Check();
        clock.Now += BlankViewWatch.Patience;
        watch.Check();

        // Said as what is known: not drawn yet; no cause claimed.
        Assert.Equal(BlankViewWatch.NotYet, Banner(view));
        Assert.DoesNotContain("gave it no OpenGL", BlankViewWatch.NotYet, StringComparison.Ordinal);

        // The context comes a second later, on a slow machine: the message goes, and the watch stops.
        clock.Now += TimeSpan.FromSeconds(1);
        stand.Context = "OpenGL 4.5 (llvmpipe)";
        watch.Check();
        Assert.Null(Banner(view));
        Assert.Null(watch.Said);
        Assert.True(watch.Done);
        window.Close();
    }

    [AvaloniaFact]
    public void A_withdrawal_leaves_a_message_shown_since()
    {
        var (view, window, watch, stand, clock) = Open();
        stand.Shown = true;
        watch.Check();
        clock.Now += BlankViewWatch.Patience;
        watch.Check();
        view.ShowMessage("The file couldn't be saved.");

        stand.Context = "OpenGL 4.1 (Apple M2)";
        watch.Check();
        Assert.Equal("The file couldn't be saved.", Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public void A_failure_Avalonia_reported_is_said_with_its_words()
    {
        var (view, window, watch, stand, _) = Open();
        var log = new OpenGlSetupLog(null);
        log.Log(LogEventLevel.Error, "OpenGL", null, "Unable to initialize GLX-based rendering: {exception}",
            new InvalidOperationException("Renderer 'llvmpipe (LLVM 21.1.8, 256 bits)' is blacklisted by 'llvmpipe'\n   at Avalonia.X11.Glx.GlxDisplay..ctor()"));
        Assert.Null(log.Failure); // the platform's reason alone isn't the view giving up: it may still draw another way
        log.Log(LogEventLevel.Error, "OpenGL", "OpenGlControlBase", "Compositor backend doesn't support GPU interop");
        stand.Failure = log.Failure;

        // Known at once, so said at once, even before the patience is up.
        watch.Check();
        Assert.Equal(BlankViewWatch.CantDraw("Compositor backend doesn't support GPU interop; before that: Unable to initialize GLX-based rendering: Renderer 'llvmpipe (LLVM 21.1.8, 256 bits)' is blacklisted by 'llvmpipe'"),
            Banner(view));
        Assert.StartsWith("Swarf's 3D view can't draw: Avalonia couldn't set up OpenGL for it", watch.Said, StringComparison.Ordinal);
        window.Close();
    }

    [Fact]
    public void What_to_check_fits_the_platform()
    {
        // A Mac has no graphics driver to update; Windows draws through Direct3D; Linux through GLX.
        Assert.DoesNotContain("driver", BlankViewWatch.CantDraw("x", "macos"), StringComparison.Ordinal);
        Assert.Contains("virtual machine", BlankViewWatch.CantDraw("x", "macos"), StringComparison.Ordinal);
        Assert.Contains("Direct3D 11", BlankViewWatch.CantDraw("x", "windows"), StringComparison.Ordinal);
        Assert.Contains("GLX", BlankViewWatch.CantDraw("x", "linux"), StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonias_log_is_passed_on_whole()
    {
        var passed = new List<string>();
        var log = new OpenGlSetupLog(new Sink(passed));
        log.Log(LogEventLevel.Warning, "Layout", null, "Something {x}", 1);
        log.Log(LogEventLevel.Error, "OpenGL", "OpenGlControlBase", "Unable to initialize OpenGL: {exception}", new InvalidOperationException("no context"));

        Assert.Equal(["Layout: Something {x}", "OpenGL: Unable to initialize OpenGL: {exception}"], passed);
        Assert.Equal("Unable to initialize OpenGL: no context", log.Failure);
        Assert.False(log.IsEnabled(LogEventLevel.Information, "OpenGL"));
    }

    private sealed class Sink(List<string> passed) : ILogSink
    {
        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) => passed.Add($"{area}: {messageTemplate}");

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) => passed.Add($"{area}: {messageTemplate}");
    }
}
