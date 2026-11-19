using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.Show.View;

/// <summary>The Swarf viewer as an app of one view (the webview's), in Swarf's theme.</summary>
public sealed class ShowApp : Application
{
    /// <summary>Called with the view once it exists, so the head can feed it scenes.</summary>
    public static Action<ShowView>? Started { get; set; }

    public override void Initialize()
    {
        var fluent = new FluentTheme();
        Tokens.Install(this, fluent);
        Styles.Add(fluent);
        Styles.Add(Tokens.Styles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            var view = new ShowView();
            single.MainView = view;
            Started?.Invoke(view);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
