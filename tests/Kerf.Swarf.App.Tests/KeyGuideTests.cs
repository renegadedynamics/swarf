using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's pages of the key sets and the navigation presets (the roadmap's keys step 5), read back: each set's page
/// lists exactly the set's keys, each with its command's title and why, and says what of Swarf's own then has no key and
/// where a key can't act; the presets' page has each preset's rows under what they do, every mouse action by keys with its
/// gaps, and the first run's answers; and every page carries the trademark line.
/// </summary>
public sealed class KeyGuideTests
{
    private static Func<string, string> Titles()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Content = view };
        window.Show();
        var titles = view.KeyCommands().Where(c => c.CommandId is not null).GroupBy(c => c.CommandId!).ToDictionary(g => g.Key, g => g.First().Title);
        window.Close();
        return id => titles.TryGetValue(id, out var t) || MainView.SketchModeTitles.TryGetValue(id, out t) ? t : throw new KeyNotFoundException($"No title for {id}.");
    }

    // The table rows of a page's section: each row's cells, the markers of bold taken away.
    private static List<string[]> Table(string page, string heading)
    {
        var at = page.IndexOf($"## {heading}\n", StringComparison.Ordinal);
        Assert.True(at >= 0, heading);
        return [.. page[at..].Split('\n').SkipWhile(l => !l.StartsWith('|')).Skip(2).TakeWhile(l => l.StartsWith('|'))
                         .Select(l => l.Trim('|').Split(" | ").Select(c => c.Replace("**", "", StringComparison.Ordinal).Trim()).ToArray())];
    }

    [AvaloniaFact]
    public void Each_sets_page_lists_exactly_its_keys_with_their_commands_and_why()
    {
        var title = Titles();
        foreach (var set in KeySets.All.Where(s => !s.IsSwarfsOwn))
        {
            var page = KeyGuide.SetPage(set, title);
            var rows = Table(page, "The keys");
            Assert.Equal(set.Rows.Select(r => (r.Chord.Text, title(r.Command), r.Why ?? "")), rows.Select(r => (r[0], r[3], r[4])));
            Assert.Equal(set.Rows.Select(r => Theme.Ui.Keys(r.Chord.Text, cmd: true)), rows.Select(r => r[1]));
            Assert.EndsWith(KeyGuide.Trademarks + "\n", page, StringComparison.Ordinal);

            // What the set takes from Swarf's own is said, each lost command with what it keeps.
            foreach (var given in KeyTable.For(KeyPlace.Default, set).GivenAway.Where(g => !g.Lost.Quiet))
            {
                Assert.Contains($"**{given.Lost.Chord.Text}** ({KeyTable.Said(given.Lost.Context)}) is {title(given.Taker.Command)}, not {title(given.Lost.Command)}.",
                                page, StringComparison.Ordinal);
            }
        }
    }

    [AvaloniaFact]
    public void A_sets_page_says_where_each_key_can_t_act_with_another_way_in()
    {
        var title = Titles();
        var solidworks = KeyGuide.SetPage(KeySets.Find("solidworks")!, title);
        Assert.Contains("- In a browser on Windows or Linux, **Ctrl+1** (Front view):", solidworks, StringComparison.Ordinal);
        Assert.Contains("Instead: **Shift+1**.", solidworks, StringComparison.Ordinal);
        var fusion = KeyGuide.SetPage(KeySets.Find("fusion")!, title);
        Assert.Contains("**F6** (Fit the model in the view)", fusion, StringComparison.Ordinal);
        Assert.Contains("Instead: a double click of the middle button.", fusion, StringComparison.Ordinal);
        // The VS Code viewer has no key sets, so no set's page lists its refusals, and each says so (the review, round 1).
        Assert.DoesNotContain("In the VS Code viewer", solidworks, StringComparison.Ordinal);
        Assert.Contains("The VS Code viewer has no key sets", solidworks, StringComparison.Ordinal);
        // Onshape's pan keeps Ctrl+Shift with the arrows (Keys 5), so it isn't said to have none.
        var onshape = KeyGuide.SetPage(KeySets.Find("onshape")!, title);
        Assert.DoesNotContain("Pan the view left then has no key", onshape, StringComparison.Ordinal);
        Assert.Contains("Pan the view left keeps **Ctrl+Shift+Left** (the view).", onshape, StringComparison.Ordinal);
        Assert.Contains("Sketch: Pattern in a line keeps **Shift+I** (sketch mode).", onshape, StringComparison.Ordinal);
        Assert.Contains("| **Ctrl+Left** | **Cmd+Left** | The view, with the 3D view itself focused | Orbit the view left by 5° |", onshape, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void The_presets_page_has_each_presets_rows_under_what_they_do_and_its_wheel()
    {
        var page = KeyGuide.NavigationPage(Titles());
        var rows = Table(page, "The presets");
        Assert.Equal(Navigation.All.Select(n => n.Name), rows.Select(r => r[0]));
        foreach (var (preset, cells) in Navigation.All.Zip(rows))
        {
            foreach (var (action, column) in new[] { (DragAction.Orbit, 1), (DragAction.Pan, 2), (DragAction.Zoom, 3), (DragAction.Roll, 4) })
            {
                var said = preset.Rows.Where(r => r.Action == action).Select(r => Navigation.Said(r)).ToList();
                Assert.Equal(said.Count == 0 ? "—" : string.Join("; ", said), cells[column], ignoreCase: true);
                // Each way said does what its column says, by the preset's own rule.
                foreach (var row in preset.Rows.Where(r => r.Action == action))
                {
                    Assert.Equal(action, preset.Drag(row.Buttons, row.Keys));
                }
            }

            Assert.Equal(preset.WheelForwardZoomsIn ? "Zooms in" : "Zooms out", cells[5]);
        }

        Assert.EndsWith(KeyGuide.Trademarks + "\n", page, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void The_presets_page_lists_every_mouse_action_by_keys_its_gaps_and_the_first_runs_answers()
    {
        var page = KeyGuide.NavigationPage(Titles());
        var actions = Table(page, "Every mouse action by keys");
        Assert.Equal(MouseByKeys.All.Select(a => a.What), actions.Select(r => r[0]));
        Assert.All(MouseByKeys.All.Zip(actions).Where(p => p.First.Gap is not null), p => Assert.Contains("Not yet:", p.Second[1], StringComparison.Ordinal));
        // The pan on a Mac: Cmd+Shift with the arrows.
        Assert.Contains("Cmd+Shift+Left", actions.Single(r => r[0].StartsWith("Pan", StringComparison.Ordinal))[2], StringComparison.Ordinal);

        var answers = Table(page, "The first run");
        Assert.Equal(FirstRun.Answers.Select(a => a.Label), answers.Select(r => r[0]));
        Assert.Equal(FirstRun.Answers.Select(a => Navigation.Find(a.Navigation)!.Name), answers.Select(r => r[1]));
        Assert.Equal(FirstRun.Answers.Select(a => KeySets.Find(a.Keys)!.IsSwarfsOwn ? "Swarf's own" : KeySets.Find(a.Keys)!.Program),
                     answers.Select(r => Regex.Replace(r[2], @"\[(.*)\]\(.*\)", "$1")));
    }
}
