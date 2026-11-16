using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
                desktop.MainWindow = MainWindow(desktop.Args?.FirstOrDefault(a => a.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase)));
                break;
            case ISingleViewApplicationLifetime single:
                var view = new MainView();
                single.MainView = view;
                Browser?.Invoke(view);
                break;
        }

        base.OnFrameworkInitializationCompleted();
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
