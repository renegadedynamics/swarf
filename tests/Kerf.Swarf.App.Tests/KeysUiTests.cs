using Avalonia;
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
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The maker's keys and way of moving the view, through the app (C15, proposed): a command given a new key on the keys
/// page acts by it and no longer by its old one, and shows it in the palette and the menus; a clash is the maker's to
/// resolve; a key with a settled meaning is refused; a box being typed in keeps its letters whatever is bound; the
/// keys Swarf adds (settled by the owner, 24 November 2026) add their operations, and Shift+I chooses sketch mode's
/// Pattern in a line; the preferences that can't be read are said; and a navigation preset chosen is
/// used and kept.
/// </summary>
public sealed class KeysUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(IPreferences? preferences = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = preferences ?? new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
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

    private static async Task<Node> Plate(MainView view)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        view.Graph.Focus();
        return plate;
    }

    private static PaletteItem Command(MainView view, string title) => view.PaletteCommands().First(i => i.Title == title);

    private const string PatternInALine = "Sketch: Pattern in a line";

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None) =>
        window.KeyPress(key, modifiers, PhysicalKey.None, null);

    // A view turned away from fitting, so a fit is seen as the camera's destination changing.
    private static Viewer.CameraPose Turned(MainView view)
    {
        view.Model.Session.PointerDown(500, 400, Viewer.PointerButton.Right);
        view.Model.Session.PointerMove(600, 450);
        view.Model.Session.PointerUp(600, 450, Viewer.PointerButton.Right, Viewer.Modifiers.None);
        return view.Model.Session.Destination;
    }

    [AvaloniaFact]
    public async Task A_command_given_a_new_key_acts_by_it_shows_it_everywhere_and_its_old_key_does_nothing()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        var page = Assert.IsType<KeysPage>(view.KeysPage);
        var turned = Turned(view);
        page.Change("view.fit");
        Assert.True(page.Capturing);
        Press(window, Key.J, RawInputModifiers.Shift); // the key is the page's, a modal owner ahead of the table
        await Settle(view);
        Assert.False(page.Capturing);
        Assert.Equal(turned, view.Model.Session.Destination); // nothing else took it
        Assert.Equal("Shift+J", Command(view, "Fit the model in the view").Shortcut);
        Assert.Equal("""{"format":2,"changes":[{"command":"view.fit","context":"view","add":[["Shift+J"]],"remove":[["F"]]}]}""", preferences.Get(KeyTable.Preference));
        Assert.Contains("Shift+J", view.ViewMenuEntries(ViewMenuKind.View).Single(e => e.Title == "Fit the model in the view").Keys, StringComparison.Ordinal);

        view.Graph.Focus();
        Press(window, Key.F);
        await Settle(view);
        Assert.Equal(turned, view.Model.Session.Destination); // F does nothing now
        Press(window, Key.J, RawInputModifiers.Shift);
        await Settle(view);
        Assert.NotEqual(turned, view.Model.Session.Destination); // fitted

        // Put back: F again.
        page.Give("view.fit", KeyChord.Parse("F")!);
        Assert.Equal("F", Command(view, "Fit the model in the view").Shortcut);
        Assert.Equal("", preferences.Get(KeyTable.Preference));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_another_command_has_is_asked_about_and_given_over_only_on_a_yes()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        var page = view.KeysPage!;
        page.Give("view.fit", KeyChord.Parse("Shift+E")!); // Extrude's
        await Settle(view);
        Assert.Equal("F", Command(view, "Fit the model in the view").Shortcut); // not yet
        var said = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysSaid");
        Assert.Contains("Shift+E is Extrude's now (the view)", said.Text, StringComparison.Ordinal);
        var give = view.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Give the key to Fit the model in the view");
        give.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal("Shift+E", Command(view, "Fit the model in the view").Shortcut);
        Assert.Equal("E", view.PaletteCommands().First(i => i.Id == "op.extrude").Shortcut); // its other key kept
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_with_a_settled_meaning_is_refused_saying_why_and_esc_leaves_the_key_as_it_was()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        var page = view.KeysPage!;
        page.Change("view.fit");
        Press(window, Key.Z, RawInputModifiers.Control);
        await Settle(view);
        Assert.Contains("Not given: Ctrl+Z is every text box's", view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysSaid").Text, StringComparison.Ordinal);
        Assert.Equal("F", Command(view, "Fit the model in the view").Shortcut);
        var undos = view.Store.State.History.Undo.Count;

        page.Change("view.fit");
        Press(window, Key.Escape);
        await Settle(view);
        Assert.False(page.Capturing);
        Assert.Equal("F", Command(view, "Fit the model in the view").Shortcut);
        Assert.Equal(undos, view.Store.State.History.Undo.Count); // nothing else took the keys
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_box_being_typed_in_keeps_its_letters_whatever_they_are_given_to()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("view.fit", KeyChord.Parse("Shift+J")!);
        var search = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "KeysSearch");
        search.Focus();
        var turned = Turned(view);
        search.Focus();
        Press(window, Key.J, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(turned, view.Model.Session.Destination);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_keys_swarf_adds_add_their_operations_where_the_keys_go_to_the_window()
    {
        var (window, view) = Open();
        var plate = await Plate(view);
        Press(window, Key.E, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal("op.extrude", view.Store.State.SelectedNode!.Operation);
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        view.Graph.Focus();
        await Settle(view);
        Press(window, Key.H, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal("op.hole", view.Store.State.SelectedNode!.Operation);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Shift_I_chooses_pattern_in_a_line_in_sketch_mode_is_shown_with_it_and_can_be_changed()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => Commands.Select(s, sketch.Id));
        view.Graph.Focus();
        await Settle(view);

        // Shown in the palette, the one command with it (sketch mode's letters, the window's own keys and every other
        // command's leave it be), and in sketch mode's menu with something selected.
        var chord = KeyChord.Parse("Shift+I")!;
        Assert.Equal("Shift+I", Command(view, PatternInALine).Shortcut);
        Assert.Equal("sketch.pattern-line", view.Keys.Holder(chord, KeyContext.View)?.Command);
        Assert.Null(view.Keys.Holder(chord, KeyContext.Sketching));
        Assert.Null(view.Keys.Holder(chord, KeyContext.Everywhere));

        // Outside sketch mode, with the sketch selected, it opens the sketch to draw in, as the palette's entry does; with
        // nothing selected in it, the tool says what to select.
        Press(window, Key.I, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(sketch.Id, view.Store.State.Sketching?.Node);
        Assert.True(view.Store.State.Sketching!.Said?.Problem);

        // In sketch mode, with a line selected: the tool.
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        await Settle(view);
        Assert.Equal(Ui.Keys("Shift+I"), view.ViewMenuEntries(ViewMenuKind.Sketch).Single(e => e.Title == PatternInALine).Keys);
        view.Graph.Focus();
        Press(window, Key.I, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(SketchTool.PatternLine, view.Store.State.Sketching!.Tool);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
        await Settle(view);

        // Changed on the keys page: Shift+J chooses it, kept on this machine, and Shift+I does nothing.
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("sketch.pattern-line", KeyChord.Parse("Shift+J")!);
        await Settle(view);
        Assert.Equal("Shift+J", Command(view, PatternInALine).Shortcut);
        Assert.Equal("""{"format":2,"changes":[{"command":"sketch.pattern-line","context":"view","add":[["Shift+J"]],"remove":[["Shift+I"]]}]}""", preferences.Get(KeyTable.Preference));
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        view.Graph.Focus();
        await Settle(view);
        Press(window, Key.I, RawInputModifiers.Shift);
        await Settle(view);
        Assert.NotEqual(SketchTool.PatternLine, view.Store.State.Sketching!.Tool);
        Press(window, Key.J, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(SketchTool.PatternLine, view.Store.State.Sketching!.Tool);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Keys_that_cant_be_read_are_said_and_swarfs_own_used()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, "nonsense");
        var (window, view) = Open(preferences);
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Your keys couldn't be read", StringComparison.Ordinal) == true);
        Assert.Empty(view.Keys.Changes);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_kept_for_a_command_swarf_hasnt_got_is_said_and_listed()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, """{"format":1,"changes":[{"command":"view.fit-the-whole-thing","context":"view","keys":[["Shift+J"]]}]}""");
        var (window, view) = Open(preferences);
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("kept for a command Swarf hasn't got", StringComparison.Ordinal) == true);
        view.ShowKeys();
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("“view.fit-the-whole-thing”, which Swarf hasn't got", StringComparison.Ordinal) == true);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_navigation_preset_chosen_is_used_and_kept_for_the_next_run_with_the_trackpad_and_left_drag_orbits()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        await Plate(view);
        Assert.Same(Viewer.Navigation.Swarf, view.Model.Session.Navigation.Preset); // Swarf's own, by default
        view.ShowKeys();
        await Settle(view);
        var preset = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NavigationPreset");
        preset.SelectedIndex = Viewer.Navigation.All.ToList().FindIndex(n => n.Key == "solidworks");
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "Trackpad").IsChecked = true;
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "LeftOrbits").IsChecked = true;
        await Settle(view);
        Assert.Equal("solidworks", view.Model.Session.Navigation.Preset.Key);
        Assert.True(view.Model.Session.Navigation.Trackpad);
        Assert.True(view.Model.Session.Navigation.LeftOrbits);
        Assert.Equal("solidworks", preferences.Get("view.navigation"));
        // The words under the choice are the preset's rows, with the left drag as chosen.
        var words = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "NavigationWords").Text;
        Assert.Equal(Viewer.Navigation.Find("solidworks")!.Description(leftOrbits: true, mac: view.Platform == KeyPlatform.Mac), words);
        window.Close();

        var (again, next) = Open(preferences);
        await Settle(next);
        Assert.Equal("solidworks", next.Model.Session.Navigation.Preset.Key);
        Assert.True(next.Model.Session.Navigation.Trackpad);
        Assert.True(next.Model.Session.Navigation.LeftOrbits);
        again.Close();
    }

    [AvaloniaFact]
    public async Task A_scroll_that_panned_kept_by_an_earlier_build_is_said_once_and_not_guessed_into_the_trackpad()
    {
        var preferences = new MemoryPreferences();
        preferences.Set("view.scroll-pans", "yes");
        var (window, view) = Open(preferences);
        await Settle(view);
        Assert.False(view.Model.Session.Navigation.Trackpad);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Scrolling that pans the view is gone", StringComparison.Ordinal) == true);
        window.Close();

        var (again, next) = Open(preferences);
        await Settle(next);
        Assert.DoesNotContain(next.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Scrolling that pans the view is gone", StringComparison.Ordinal) == true);
        again.Close();
    }

    [AvaloniaFact]
    public async Task A_navigation_preset_swarf_hasnt_got_is_said_once_and_swarfs_own_used_and_kept()
    {
        var preferences = new MemoryPreferences();
        preferences.Set("view.navigation", "right-orbits"); // an unreleased build's: said, never mapped (owner, 2 December 2026)
        var (window, view) = Open(preferences);
        await Settle(view);
        Assert.Same(Viewer.Navigation.Swarf, view.Model.Session.Navigation.Preset);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("isn't one Swarf has, so Swarf's own is used and kept", StringComparison.Ordinal) == true);
        Assert.Equal("swarf", preferences.Get("view.navigation"));
        window.Close();

        var (again, next) = Open(preferences);
        await Settle(next);
        Assert.DoesNotContain(next.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("isn't one Swarf has", StringComparison.Ordinal) == true);
        again.Close();
    }
}
