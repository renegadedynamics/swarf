using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Kerf.Swarf.App.Theme;

namespace Kerf.Swarf.App;

/// <summary>The application every head starts: a desktop window, or a single view in the browser. Fluent, restyled by
/// Swarf's design tokens (C16), following the system's light or dark theme.</summary>
public sealed class SwarfApp : Application
{
    public override void Initialize()
    {
        var fluent = new FluentTheme();
        Tokens.Install(this, fluent);
        Styles.Add(fluent);
        Styles.Add(Tokens.Styles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                var window = MainWindow(desktop.Args?.FirstOrDefault(IsSheet));
                desktop.MainWindow = window;
                OpenWhatTheSystemOpens(window);
                break;
            case ISingleViewApplicationLifetime single:
                var view = new MainView();
                single.MainView = view;
                Browser?.Invoke(view);
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static bool IsSheet(string path) => path.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase);

    /// <summary>A sheet opened from Finder (a double-click, or one dropped on the Dock's icon). macOS doesn't put it on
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

            var paths = files.Files.Select(f => f.TryGetLocalPath()).OfType<string>().Where(IsSheet).ToList();
            if (paths.Count == 0)
            {
                return;
            }

            if (paths.Count > 1)
            {
                // One window, one sheet: say so rather than opening one of them quietly.
                view.ShowMessage($"Swarf opens one sheet at a time, so it opened {Path.GetFileName(paths[0])} of the {paths.Count} given.");
            }

            // At start-up the event can come before the window is shown; the sheet then opens as the window does.
            if (window.IsVisible)
            {
                _ = view.OpenFromSystemAsync(paths[0]);
            }
            else
            {
                window.Opened += (_, _) => _ = view.OpenFromSystemAsync(paths[0]);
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

    /// <summary>The desktop's window, opening a sheet given on the command line. Closing it with unsaved changes asks
    /// first.</summary>
    public static Window MainWindow(string? open = null)
    {
        var view = new MainView();
        Desktop?.Invoke(view);
        var window = new Window { Title = "Swarf", Width = 1440, Height = 900, Content = view, Icon = Icon() };
        if (open is not null)
        {
            window.Opened += (_, _) => _ = view.OpenPathAsync(open);
        }

        var confirmed = false;
        window.Closing += async (_, e) =>
        {
            if (confirmed || !view.Store.State.Dirty)
            {
                return;
            }

            e.Cancel = true;
            if (await view.ConfirmDiscardAsync("close Swarf"))
            {
                confirmed = true;
                window.Close();
            }
        };
        return window;
    }
}
