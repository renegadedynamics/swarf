using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>The application every head starts: a desktop window, or a single view in the browser. Fluent, restyled by
/// Swarf's design tokens (C16), following the system's light or dark theme.</summary>
public sealed class SwarfApp : Application
{
    public override void Initialize()
    {
        ShownWords.Watch();
        var fluent = new FluentTheme();
        Tokens.Install(this, fluent);
        Styles.Add(fluent);
        Styles.Add(Tokens.Styles());
        Styles.Add(Ui.NameStyles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                var window = MainWindow(desktop.Args?.FirstOrDefault(IsGraph));
                desktop.MainWindow = window;
                OpenWhatTheSystemOpens(window);
                Protect((MainView)window.Content!);
                break;
            case ISingleViewApplicationLifetime single:
                var view = new MainView();
                single.MainView = view;
                Browser?.Invoke(view);
                Protect(view);
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>The last line of defence (<see cref="FaultNet"/>), for the whole run: here, in both heads, and never in
    /// the tests, whose headless app has neither lifetime.</summary>
    private static void Protect(MainView view) => _ = new FaultNet(view).Install();

    private static bool IsGraph(string path) => path.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase);

    /// <summary>A graph opened from Finder (a double-click, or one dropped on the Dock's icon). macOS doesn't put it on
    /// the command line: it sends the app an event, at start-up or while it runs, and Avalonia passes it on here.
    /// Windows and Linux start Swarf with the file on its command line instead.</summary>
    private void OpenWhatTheSystemOpens(Window window)
    {
        if (TryGetFeature(typeof(IActivatableLifetime)) is not IActivatableLifetime activatable)
        {
            return;
        }

        activatable.Activated += (_, e) =>
        {
            if (e is not FileActivatedEventArgs files || window.Content is not MainView view)
            {
                return;
            }

            var paths = files.Files.Select(f => f.TryGetLocalPath()).OfType<string>().Where(IsGraph).ToList();
            if (paths.Count == 0)
            {
                return;
            }

            if (paths.Count > 1)
            {
                // One window, one graph: say so rather than opening one of them quietly.
                view.ShowMessage($"Swarf opens one graph at a time, so it opened {Path.GetFileName(paths[0])} of the {paths.Count} given.");
            }

            // At start-up the event can come before the window is shown; the graph then opens as the window does.
            if (window.IsVisible)
            {
                Ui.Observe(view.OpenFromSystemAsync(paths[0]));
            }
            else
            {
                window.Opened += (_, _) => Ui.Observe(view.OpenFromSystemAsync(paths[0]));
            }
        };
    }

    /// <summary>What the desktop head adds to the window (registering .swarf files on Windows), set before it starts.</summary>
    public static Action<MainView>? Desktop { get; set; }

    /// <summary>What the browser head adds to its view: a scene for the guide's screenshots, when its address asks for one.</summary>
    public static Action<MainView>? Browser { get; set; }

    /// <summary>Swarf's icon (assets/logo, made by tools/logo.py), for the window.</summary>
    public static WindowIcon Icon()
    {
        using var stream = typeof(SwarfApp).Assembly.GetManifestResourceStream("Swarf.Icon.png")
            ?? throw new InvalidOperationException("Swarf's icon isn't embedded.");
        return new WindowIcon(stream);
    }

    /// <summary>The desktop's window, where the maker last left it, opening a graph given on the command line. Closing
    /// it with unsaved changes asks whether to save them first.</summary>
    public static Window MainWindow(string? open = null)
    {
        var view = new MainView();
        Desktop?.Invoke(view);
        var window = new Window { Title = "Swarf", Width = 1440, Height = 900, Content = view, Icon = Icon() };
        WindowPlacement.Restore(window, view.Preferences);
        if (open is not null)
        {
            window.Opened += (_, _) => Ui.Observe(view.OpenPathAsync(open));
        }

        var confirmed = false;
        window.Closing += async (_, e) =>
        {
            if (confirmed)
            {
                return;
            }

            if (!view.Store.State.Dirty)
            {
                Ui.Observe(view.ConfirmCloseAsync()); // nothing to ask: any recovery copy goes
                return;
            }

            e.Cancel = true;
            // The copy made current before asking: a shut-down or log-out the system won't hold for the answer then loses
            // nothing since the last keystroke.
            view.FlushRecovery();
            if (await view.ConfirmCloseAsync())
            {
                confirmed = true;
                window.Close();
            }
        };
        // After the question above, which cancels the first close while it asks: the place is kept as the window goes.
        WindowPlacement.Remember(window, () => view.Preferences);
        return window;
    }
}
