using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The key sets through the app, headless (C15's keys and navigation, D2, D6 and D8; the roadmap's keys step 4): every
/// row of every set pressed in its place and seen to reach its own command, past the modal owners and the focus rule, a
/// sketch tool seen chosen and a view seen looking its way; a set chosen on the keys page used, kept by name and shown
/// with each key's source; a clash with the maker's own keys asked about once, Keep mine the default, answered whole or
/// one by one, and an unanswered question changing nothing; Reset to the set asking first; and a key the browser
/// refuses said on the page with another way in, the set still loaded.
/// </summary>
public sealed class KeySetsUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(IPreferences? preferences = null, KeyHead head = KeyHead.Desktop)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = head, Platform = KeyPlatform.Windows };
        var kept = preferences ?? new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static MemoryPreferences Kept(string set, string? changes = null)
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.SetPreference, set);
        if (changes is not null)
        {
            preferences.Set(KeyTable.Preference, changes);
        }

        return preferences;
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    // A plate and a sketch beside it, the plate selected: one document for the whole test, never a second opened over an
    // edited one (which would ask, and wait for ever headless).
    private static async Task<(Node Plate, Node Sketch)> PlateAndSketch(MainView view)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(plate, sketch), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        FocusView(view);
        return (plate, sketch);
    }

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static bool PaletteOpen(MainView view) => view.GetVisualDescendants().OfType<Palette>().Single().IsOpen;

    private static IEnumerable<string> Said(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>();

    private static string Named(MainView view, string name) => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name).Text ?? "";

    private static void Click(MainView view, string name) =>
        view.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == name)
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    private static PaletteItem Command(MainView view, string id) => view.PaletteCommands().First(i => i.CommandId == id);

    // How a chord is pressed: a figure or a punctuation key by its place on the keyboard, as a keyboard sends it.
    private static void Press(Window window, KeyChord chord)
    {
        var modifiers = (chord.Ctrl ? RawInputModifiers.Control : 0) | (chord.Shift ? RawInputModifiers.Shift : 0) | (chord.Alt ? RawInputModifiers.Alt : 0);
        var physical = chord.Key switch
        {
            >= Key.D0 and <= Key.D9 => PhysicalKey.Digit0 + (chord.Key - Key.D0),
            Key.OemOpenBrackets => PhysicalKey.BracketLeft,
            Key.OemTilde => PhysicalKey.Backquote,
            _ => PhysicalKey.None,
        };
        window.KeyPress(chord.Key, modifiers, physical, null);
    }

    private static Vector3 Forward(MainView view) => Camera.ForwardOf(view.Model.Session.Destination.Yaw, view.Model.Session.Destination.Pitch);

    // Which way each standard view looks (Z up; C15's keys step 2).
    private static readonly Dictionary<string, Vector3> Looks = new(StringComparer.Ordinal)
    {
        ["view.look-front"] = Vector3.UnitY, ["view.look-back"] = -Vector3.UnitY, ["view.look-left"] = Vector3.UnitX, ["view.look-right"] = -Vector3.UnitX,
        ["view.look-top"] = -Vector3.UnitZ, ["view.look-bottom"] = Vector3.UnitZ, ["view.look-isometric"] = Vector3.Normalize(new Vector3(-1, 1, -1)),
    };

    [AvaloniaTheory]
    [InlineData("fusion")]
    [InlineData("onshape")]
    [InlineData("solidworks")]
    [InlineData("freecad")]
    public async Task Every_row_of_a_set_pressed_where_it_acts_reaches_its_own_command(string name)
    {
        var (window, view) = Open(Kept(name));
        var (_, sketch) = await PlateAndSketch(view);
        Assert.Equal(name, view.Keys.KeySet.Name);
        var rows = view.Keys.Rows.Where(r => r.Source == KeySource.Set).ToList();
        Assert.Equal(KeySets.Find(name)!.Rows.Count, rows.Count); // none refused on the desktop on Windows

        foreach (var row in rows.Where(r => r.Context != KeyContext.Sketching))
        {
            if (view.Store.State.Sketching is not null)
            {
                view.Store.Dispatch(SketchCommands.Exit);
                await Settle(view);
            }

            view.Model.Session.Look(StandardView.Right, animate: false);
            FocusView(view);
            if (row.Context == KeyContext.Pointer)
            {
                view.Model.Session.ShowKeyPointer(); // the keyboard pointer's keys act while it's out
            }

            view.LastKeyCommand = null;
            Press(window, row.Chord);
            await Settle(view);
            Assert.True(row.Command == view.LastKeyCommand, $"{row.Chord.Text} reached {view.LastKeyCommand ?? "nothing"}, not {row.Command}.");
            view.Model.Session.DropKeyBox();
            view.Model.Session.HideKeyPointer();
            if (Looks.TryGetValue(row.Command, out var forward))
            {
                Assert.True(Vector3.Distance(forward, Forward(view)) < 1e-4f, $"{row.Chord.Text}: {Forward(view)}");
            }

            if (row.Command is "app.palette" or "view.choose")
            {
                Assert.True(PaletteOpen(view), row.Chord.Text);
            }

            if (PaletteOpen(view) || view.Store.State.Choosing is not null)
            {
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                await Settle(view);
            }
        }

        foreach (var row in rows.Where(r => r.Context == KeyContext.Sketching))
        {
            if (view.Store.State.Sketching is null)
            {
                view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
                await Settle(view);
            }

            FocusView(view);
            view.LastKeyCommand = null;
            Press(window, row.Chord);
            await Settle(view);
            Assert.True(row.Command == view.LastKeyCommand, $"{row.Chord.Text} reached {view.LastKeyCommand ?? "nothing"}, not {row.Command}.");
            // A tool is seen chosen; one that copies what's selected says what to select with nothing selected, and is
            // chosen by the same key with a line selected.
            if (Enum.GetValues<SketchTool>().FirstOrDefault(t => SwarfKeys.Tool(t) == row.Command) is var tool && SwarfKeys.Tool(tool) == row.Command)
            {
                if (view.Store.State.Sketching!.Tool != tool)
                {
                    Assert.True(view.Store.State.Sketching.Said?.Problem, row.Chord.Text);
                    view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
                    await Settle(view);
                    FocusView(view);
                    Press(window, row.Chord);
                    await Settle(view);
                }

                Assert.Equal(tool, view.Store.State.Sketching!.Tool);
                view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
                await Settle(view);
            }
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_a_set_gives_away_no_longer_reaches_swarfs_own_command()
    {
        // Fusion's F fillets, so F no longer fits; Fit all keeps F6.
        var (window, view) = Open(Kept("fusion"));
        await PlateAndSketch(view);
        view.LastKeyCommand = null;
        Press(window, KeyChord.Parse("F")!);
        await Settle(view);
        Assert.Equal("op.fillet", view.LastKeyCommand);
        Assert.Equal("F6", Command(view, "view.fit").Shortcut);
        Assert.Equal("Shift+F or F", Command(view, "op.fillet").Shortcut);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_set_chosen_on_the_page_is_used_kept_by_name_and_each_key_says_where_it_comes_from()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        var page = view.KeysPage!;
        Assert.Contains("trademarks of their owners; Swarf isn't connected with them", Named(view, "KeysTrademarks"), StringComparison.Ordinal);
        // With Swarf's own chosen, only a key of the maker's own is marked.
        Assert.DoesNotContain(Said(view), t => t.Contains(", Swarf's own", StringComparison.Ordinal));

        page.ChooseSet("fusion");
        await Settle(view);
        Assert.Null(page.Asking); // no clash: used at once
        Assert.Equal("fusion", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("", preferences.Get(KeyTable.Preference)); // never a copy of the set
        Assert.Equal("Shift+F or F", Command(view, "op.fillet").Shortcut);
        var words = Named(view, "KeySetWords");
        Assert.StartsWith("As in Fusion:", words, StringComparison.Ordinal);
        Assert.Contains("Then with no key of its own: ", words, StringComparison.Ordinal);
        Assert.Contains("Point", words, StringComparison.Ordinal);

        var fillet = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.op.fillet");
        var shown = fillet.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysShown").Text!;
        Assert.Contains("Shift+F, the view, Swarf's own", shown, StringComparison.Ordinal);
        Assert.Contains("F, the view, as in Fusion", shown, StringComparison.Ordinal);
        var fit = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.view.fit");
        Assert.Contains(fit.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "KeysGivenAway" && t.Text!.StartsWith("F is ", StringComparison.Ordinal) &&
                                                                         t.Text.Contains("as in Fusion", StringComparison.Ordinal));

        // A key the maker changes is their own, said so.
        page.Give("view.fit", KeyChord.Parse("Shift+J")!);
        await Settle(view);
        fit = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.view.fit");
        Assert.Contains("Shift+J, the view, your own", fit.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysShown").Text, StringComparison.Ordinal);
        Assert.Equal("fusion", preferences.Get(KeyTable.SetPreference));

        // Going back to Swarf's own keeps the maker's key, and asks nothing: Fit all's F, which the set had taken and
        // the maker never saw, is Fit all's again beside it, as the change keeps only what the maker did.
        page.ChooseSet("swarf");
        await Settle(view);
        Assert.Null(page.Asking);
        Assert.Equal("swarf", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("F or Shift+J", Command(view, "view.fit").Shortcut);
        window.Close();
    }

    private const string FGivenToHide = """{"format":1,"changes":[{"command":"view.hide-picked","context":"view","keys":[["F"]]}]}""";

    [AvaloniaFact]
    public async Task A_set_that_clashes_asks_first_and_an_unanswered_question_changes_nothing()
    {
        var preferences = Kept("swarf", FGivenToHide);
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.ChooseSet("fusion");
        await Settle(view);
        var clash = Assert.Single(view.KeysPage.Asking!);
        Assert.Equal("view.hide-picked", clash.Holder);
        Assert.Contains("yours gives it to Hide or show what's picked", string.Join(" ", Said(view)), StringComparison.Ordinal);
        Assert.Equal("swarf", preferences.Get(KeyTable.SetPreference)); // nothing yet
        Assert.Equal("swarf", view.Keys.KeySet.Name);

        // Left: nothing changes, and the choice goes back to the set in force.
        Click(view, "Leave the keys as they were");
        await Settle(view);
        Assert.Null(view.KeysPage.Asking);
        Assert.Equal("Swarf's own", view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "KeySet").SelectedItem);

        // Asked again, and the page closed: still nothing.
        view.KeysPage.ChooseSet("fusion");
        await Settle(view);
        Click(view, "Close keys and navigation");
        await Settle(view);
        Assert.Equal("swarf", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("swarf", view.Keys.KeySet.Name);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("Keep mine", "view.hide-picked", "Shift+F")]
    [InlineData("Use the set's", "op.fillet", "Shift+F or F")]
    public async Task A_clash_answered_whole_keeps_the_makers_key_or_gives_the_sets(string answer, string fHolder, string fillet)
    {
        var preferences = Kept("swarf", FGivenToHide);
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.ChooseSet("fusion");
        await Settle(view);
        Click(view, answer);
        await Settle(view);
        Assert.Null(view.KeysPage.Asking);
        Assert.Equal("fusion", preferences.Get(KeyTable.SetPreference));
        Assert.Equal(fHolder, view.Keys.Holder(KeyChord.Parse("F")!, KeyContext.View)!.Command);
        Assert.Equal(fillet, Command(view, "op.fillet").Shortcut);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Keep_mine_is_remembered_so_the_same_clash_isnt_asked_again_and_the_key_says_so()
    {
        var preferences = Kept("swarf", FGivenToHide);
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.ChooseSet("fusion");
        await Settle(view);
        Click(view, "Keep mine");
        await Settle(view);
        Assert.Contains("fusion", preferences.Get(KeyTable.KeptPreference), StringComparison.Ordinal);

        // The key kept over the set's says so, under both commands.
        string Shown(string command) => string.Join(" ", view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == $"KeysRow.{command}")
                                                            .GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("F, the view, your own, kept over the set's", Shown("view.hide-picked"), StringComparison.Ordinal);
        Assert.Contains("would be this command's, as in Fusion: your own key gives it to Hide or show what's picked, kept over the set's", Shown("op.fillet"),
                        StringComparison.Ordinal);

        // Away and back: nothing asked.
        view.KeysPage.ChooseSet("swarf");
        await Settle(view);
        Assert.Null(view.KeysPage.Asking);
        view.KeysPage.ChooseSet("fusion");
        await Settle(view);
        Assert.Null(view.KeysPage.Asking);
        Assert.Equal("fusion", view.Keys.KeySet.Name);
        Assert.Equal("view.hide-picked", view.Keys.Holder(KeyChord.Parse("F")!, KeyContext.View)!.Command);

        // Reset to the set forgets the answers with the keys.
        Click(view, "Reset to the set (as in Fusion)");
        await Settle(view);
        Click(view, "Reset, forgetting your own keys");
        await Settle(view);
        Assert.Equal("", preferences.Get(KeyTable.KeptPreference));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Put_back_shows_only_where_the_keys_in_force_differ_or_a_key_is_set_aside_and_reset_says_the_rest_apart()
    {
        // F6 taken from Fit all is Fusion's: under Swarf's own nothing differs; Shift+J given to Peel does.
        var preferences = Kept("swarf", """
            {"format":2,"changes":[{"command":"view.fit","context":"view","remove":[["F6"]]},{"command":"view.peel","context":"view","add":[["Shift+J"]]}]}
            """);
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        bool PutBack(string title) => view.GetVisualDescendants().OfType<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == $"Put back {title}'s key");
        Assert.False(PutBack(Command(view, "view.fit").Title));
        Assert.True(PutBack(Command(view, "view.peel").Title));
        Click(view, "Reset to Swarf's own");
        await Settle(view);
        Assert.Equal("Forget your own keys for 1 command and use Swarf's own keys? Forgotten too: 1 command whose change does nothing with these keys, kept for another set.",
                     Named(view, "KeysResetAsk"));
        window.Close();

        // A command whose key another took has nothing of its own to put back (the review, round 1): F given to Hide
        // takes it from Fit all, and only Hide shows Put back.
        var (second, other) = Open(Kept("swarf", FGivenToHide));
        await PlateAndSketch(other);
        other.ShowKeys();
        await Settle(other);
        bool Back(string title) => other.GetVisualDescendants().OfType<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == $"Put back {title}'s key");
        Assert.True(Back(Command(other, "view.hide-picked").Title));
        Assert.False(Back(Command(other, "view.fit").Title));
        second.Close();
    }

    [AvaloniaFact]
    public async Task In_the_browser_new_says_why_it_has_no_key()
    {
        var (window, view) = Open(head: KeyHead.Browser);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        var row = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.file.new");
        Assert.StartsWith("No key here: Ctrl+N is the browser's, which it never lets a page have",
                          row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysShown").Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Clashes_chosen_one_by_one_move_only_the_keys_ticked()
    {
        // (a) F given to Hide or show what's picked; (b) Fusion's F6 taken from Fit all (kept from an earlier choice of it).
        var preferences = Kept("swarf", """
            {"format":2,"changes":[{"command":"view.fit","context":"view","add":[["J"]],"remove":[["F"],["F6"]]},{"command":"view.hide-picked","context":"view","add":[["F"]]}]}
            """);
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.ChooseSet("fusion");
        await Settle(view);
        Assert.Equal(2, view.KeysPage.Asking!.Count);
        Click(view, "Choose one by one");
        await Settle(view);
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Use the set's F6").IsChecked = true;
        await Settle(view);
        Click(view, "Done choosing one by one");
        await Settle(view);
        Assert.Equal("fusion", view.Keys.KeySet.Name);
        Assert.Equal("F6 or J", Command(view, "view.fit").Shortcut); // the set's F6, ticked
        Assert.Equal("view.hide-picked", view.Keys.Holder(KeyChord.Parse("F")!, KeyContext.View)!.Command); // F kept, unticked
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_a_sets_narrower_key_hides_is_said_under_its_command()
    {
        var (window, view) = Open(Kept("solidworks"));
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        var palette = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.app.palette");
        var hidden = palette.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysHidden").Text!;
        Assert.StartsWith("With the 3D view focused Space is Choose a view…'s, as in SOLIDWORKS", hidden, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Fusions_F_in_sketch_mode_fillets_a_corner_not_the_3d_fillet()
    {
        var (window, view) = Open(Kept("fusion"));
        var (_, sketch) = await PlateAndSketch(view);
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        FocusView(view);
        view.LastKeyCommand = null;
        Press(window, KeyChord.Parse("F")!);
        await Settle(view);
        Assert.Equal("sketch.fillet", view.LastKeyCommand);
        Assert.NotNull(view.Store.State.Sketching);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Reset_to_the_set_asks_first_and_clears_only_the_makers_keys()
    {
        var preferences = Kept("onshape");
        var (window, view) = Open(preferences);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("view.fit", KeyChord.Parse("Shift+J")!);
        await Settle(view);
        Assert.Equal("Reset to the set (as in Onshape)", view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeysResetAll").Content);

        Click(view, "Reset to the set (as in Onshape)");
        await Settle(view);
        Assert.Contains("Forget your own keys for 1 command and use the keys as in Onshape?", Named(view, "KeysResetAsk"), StringComparison.Ordinal);
        Assert.Single(view.Keys.Changes); // not yet
        Click(view, "Keep your own keys");
        await Settle(view);
        Assert.Single(view.Keys.Changes);

        Click(view, "Reset to the set (as in Onshape)");
        await Settle(view);
        Click(view, "Reset, forgetting your own keys");
        await Settle(view);
        Assert.Empty(view.Keys.Changes);
        Assert.Equal("onshape", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("V or Y", Command(view, "view.peel").Shortcut);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_the_browser_a_set_still_loads_and_the_keys_it_refuses_are_said_with_another_way_in()
    {
        var (window, view) = Open(head: KeyHead.Browser);
        await PlateAndSketch(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.ChooseSet("solidworks");
        await Settle(view);
        Assert.Equal("solidworks", view.Keys.KeySet.Name);
        Assert.Contains(view.Keys.Rows, r => r.Command == "view.choose" && r.Source == KeySource.Set); // the rest loads
        // Said once under the choice, and always below.
        Assert.Contains("can't act", Named(view, "KeySetWords"), StringComparison.Ordinal);
        var aside = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "KeysAside").Select(t => t.Text!).ToList();
        Assert.Contains(aside, a => a.StartsWith("Ctrl+1, as in SOLIDWORKS for Front view, can't act here", StringComparison.Ordinal) &&
                                    a.EndsWith("Instead: Shift+1.", StringComparison.Ordinal));
        Assert.Equal(8, aside.Count(a => a.Contains("as in SOLIDWORKS", StringComparison.Ordinal)));

        // Ctrl+1 reaches nothing of Swarf's here (the browser takes it).
        view.LastKeyCommand = null;
        FocusView(view);
        Press(window, KeyChord.Parse("Ctrl+1")!);
        await Settle(view);
        Assert.Null(view.LastKeyCommand);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_makers_own_key_the_browser_takes_is_said_on_the_page_with_another_way_in()
    {
        var (window, view) = Open(Kept("swarf", """{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["F6"]]}]}"""), KeyHead.Browser);
        await PlateAndSketch(view);
        Assert.Contains(Said(view), t => t.Contains("F6, kept for “view.fit”", StringComparison.Ordinal));
        view.ShowKeys();
        await Settle(view);
        var aside = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "KeysAside").Text!;
        Assert.Contains("F6, your key for Fit the model in the view, isn't used here: F6 is the browser's", aside, StringComparison.Ordinal);
        Assert.EndsWith("Instead: a double click of the middle button.", aside, StringComparison.Ordinal);
        window.Close();
    }
}
