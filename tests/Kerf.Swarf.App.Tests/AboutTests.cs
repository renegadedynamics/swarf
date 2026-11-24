using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// About Swarf (release-0.1.0.md, B1): the versions a problem report needs, as the palette shows them; and the offer of
/// source (C2): the exact source the build came from, Kerf's at its tag, how to rebuild with a changed Kerf, and the
/// licence texts, for a build that recorded its commit and for one that didn't.
/// </summary>
public sealed class AboutTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public void A_version_shows_its_commit_short()
    {
        // The version Directory.Build.props gives every build (a release's tag replaces it), and no raw "+commit".
        Assert.StartsWith("0.2.0", About.Version, StringComparison.Ordinal);
        Assert.StartsWith("Swarf ", About.Text, StringComparison.Ordinal);
        // The Kerf the build was restored with, as Directory.Packages.props names it (a published version, or for the
        // offline period an offline build, C5), so the test needn't change with each Kerf.
        Assert.Contains($"on Kerf {KerfInPackages()}.", About.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("+", About.Version, StringComparison.Ordinal);
    }

    private static string KerfInPackages()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var props = Path.Combine(dir.FullName, "Directory.Packages.props");
            if (File.Exists(props))
            {
                var named = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(props), @"Include=""Kerf\.Modeling"" Version=""([^""]+)""");
                Assert.True(named.Success, "Directory.Packages.props names no Kerf.Modeling version");
                return named.Groups[1].Value;
            }
        }

        throw new InvalidOperationException("No Directory.Packages.props above the test's folder.");
    }

    [Fact]
    public void A_stamped_build_links_to_its_commit_and_Kerfs_tag()
    {
        var about = AboutInfo.From($"0.2.0+{Sha}", "0.8.0");
        Assert.Equal("Swarf 0.2.0 (0123456), on Kerf 0.8.0. Open source under Apache 2.0.", about.Text);
        Assert.Equal(new Uri($"https://github.com/renegadedynamics/swarf/tree/{Sha}"), about.Source);
        Assert.Equal(new Uri("https://github.com/renegadedynamics/kerf/tree/v0.8.0"), about.KerfSource);
        Assert.Equal(new Uri($"https://github.com/renegadedynamics/swarf/blob/{Sha}/README.md#building-with-a-changed-kerf"), about.Rebuilding);
        Assert.Null(about.NoCommitText);
        // On the desktop the licence texts are the repository's, at the commit.
        Assert.Equal(
            [$"https://github.com/renegadedynamics/swarf/blob/{Sha}/LICENSE", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/NOTICE",
             $"https://github.com/renegadedynamics/swarf/blob/{Sha}/licences/LGPL-2.1.txt",
             $"https://github.com/renegadedynamics/swarf/blob/{Sha}/licences/OCCT_LGPL_EXCEPTION.txt"],
            about.Licences.Select(l => l.Address.AbsoluteUri));
        // In the web app they're the site's own files, beside the program (tools/web/site.mjs puts them there).
        Assert.Equal(
            ["https://swarf.example/LICENSE.txt", "https://swarf.example/NOTICE.txt", "https://swarf.example/licences/LGPL-2.1.txt",
             "https://swarf.example/licences/OCCT_LGPL_EXCEPTION.txt"],
            about.OnSite(new Uri("https://swarf.example/")).Licences.Select(l => l.Address.AbsoluteUri));
    }

    [Fact]
    public void An_unstamped_build_says_so_rather_than_linking_to_nothing()
    {
        var about = AboutInfo.From("0.2.0", "0.8.0+abc");
        Assert.Equal("Swarf 0.2.0, on Kerf 0.8.0. Open source under Apache 2.0.", about.Text);
        Assert.Null(about.Source);
        Assert.NotNull(about.NoCommitText);
        Assert.Equal(new Uri("https://github.com/renegadedynamics/swarf/blob/main/README.md#building-with-a-changed-kerf"), about.Rebuilding);
    }

    [AvaloniaFact]
    public void About_shows_the_versions_where_they_can_be_copied()
    {
        var view = Shown(out _);
        view.ShowAbout();
        var text = view.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "AboutText");
        Assert.Equal(About.Text, text.Text);
        Assert.True(text.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void About_for_a_stamped_build_offers_its_source_and_the_licences()
    {
        var view = Shown(out _);
        view.ShowAbout(AboutInfo.From($"0.2.0+{Sha}", "0.8.0"));
        var licence = Text(view, "AboutLicence");
        Assert.Equal("Kerf.Kernel, Kerf's port of Open CASCADE, is under the LGPL 2.1 with the Open CASCADE exception. Swarf can be " +
                     "rebuilt with a changed Kerf from this source.", licence);
        Assert.Equal(
            [("Swarf's source (0.2.0 (0123456))", $"https://github.com/renegadedynamics/swarf/tree/{Sha}"),
             ("Kerf 0.8.0's source", "https://github.com/renegadedynamics/kerf/tree/v0.8.0"),
             ("Rebuilding with a changed Kerf", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/README.md#building-with-a-changed-kerf"),
             ("Swarf's licence", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/LICENSE"),
             ("NOTICE", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/NOTICE"),
             ("LGPL 2.1", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/licences/LGPL-2.1.txt"),
             ("Open CASCADE exception", $"https://github.com/renegadedynamics/swarf/blob/{Sha}/licences/OCCT_LGPL_EXCEPTION.txt")],
            Links(view));
    }

    // A Kerf someone changed and packed for themselves ("0.8.0-rebuilt.3") has no tag in Kerf's repository: About says so
    // and offers no link there, rather than one that leads nowhere.
    [AvaloniaFact]
    public void About_for_a_build_on_a_changed_Kerf_says_so_and_links_to_no_Kerf_source()
    {
        var about = AboutInfo.From($"0.2.0+{Sha}", "0.8.0-rebuilt.3");
        Assert.Null(about.KerfSource);
        Assert.NotNull(AboutInfo.From($"0.2.0+{Sha}", "0.8.0").KerfSource);
        Assert.Null(AboutInfo.From($"0.2.0+{Sha}", "0.8.0").ChangedKerfText);

        var view = Shown(out _);
        view.ShowAbout(about);
        Assert.EndsWith("This build uses a Kerf that isn't one of Kerf's releases (0.8.0-rebuilt.3), so it can't link to that Kerf's " +
                        "source: whoever built it has it.", Text(view, "AboutLicence"), StringComparison.Ordinal);
        var links = Links(view);
        Assert.DoesNotContain(links, l => l.Label.Contains("Kerf 0.8.0", StringComparison.Ordinal));
        Assert.Contains(links, l => l.Label == "Rebuilding with a changed Kerf");
    }

    [AvaloniaFact]
    public void About_for_an_unstamped_build_says_it_has_no_commit()
    {
        var view = Shown(out _);
        view.ShowAbout(AboutInfo.From("0.2.0", "0.8.0").OnSite(new Uri("https://swarf.example/")));
        Assert.EndsWith("This build didn't record the commit it was built from, so it can't link to its exact source.",
            Text(view, "AboutLicence"), StringComparison.Ordinal);
        var links = Links(view);
        Assert.DoesNotContain(links, l => l.Label.StartsWith("Swarf's source", StringComparison.Ordinal));
        Assert.Contains(("Kerf 0.8.0's source", "https://github.com/renegadedynamics/kerf/tree/v0.8.0"), links);
        Assert.Contains(("LGPL 2.1", "https://swarf.example/licences/LGPL-2.1.txt"), links);
    }

    private static MainView Shown(out Window window)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), null);
        window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        return view;
    }

    private static string? Text(MainView view, string name) =>
        view.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == name).Text;

    // Each link's label and the address it opens (shown as its tip).
    private static List<(string Label, string Address)> Links(MainView view) =>
        view.GetVisualDescendants().OfType<WrapPanel>().Single(p => p.Name == "AboutLinks").Children.OfType<Button>()
            .Select(b => ((string)b.Content!, (string)ToolTip.GetTip(b)!)).ToList();
}
