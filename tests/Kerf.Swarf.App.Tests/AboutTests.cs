using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>About Swarf (release-0.1.0.md, B1): the versions a problem report needs, as the palette shows them.</summary>
public sealed class AboutTests
{
    [Fact]
    public void A_version_shows_its_commit_short()
    {
        // The version Directory.Build.props gives every build (a release's tag replaces it), and no raw "+commit".
        Assert.StartsWith("0.1.0", About.Version, StringComparison.Ordinal);
        Assert.StartsWith("Swarf ", About.Text, StringComparison.Ordinal);
        Assert.Contains("on Kerf 0.8.0", About.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("+", About.Version, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void About_shows_the_versions_where_they_can_be_copied()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), null);
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        view.ShowAbout();
        var text = view.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "AboutText");
        Assert.Equal(About.Text, text.Text);
        Assert.True(text.IsEffectivelyVisible);
    }
}
