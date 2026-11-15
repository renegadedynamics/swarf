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
                desktop.MainWindow = MainWindow();
                break;
            case ISingleViewApplicationLifetime single:
                single.MainView = new MainView();
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>The desktop's window. Closing it with unsaved changes asks first.</summary>
    public static Window MainWindow()
    {
        var view = new MainView();
        var window = new Window { Title = "Swarf", Width = 1440, Height = 900, Content = view };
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
