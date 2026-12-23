using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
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
/// One table for every key (the roadmap's keys step 1; C15's keys and navigation, D1 to D8), through the app, headless:
/// every command a key can reach has a stable id, and the ids Swarf knows are exactly those offered; a one-character key
/// acts only where the model has the focus (the view or the graph) and the Single-letter keys switch is on, never in a
/// control that takes typed letters; sketch mode's letters are rows that can be changed; Shift+G shows or hides the rest
/// of the model in every mode; a node's key in sketch mode says why it does nothing; a figure or a punctuation key is the
/// key in that place on the keyboard; and the modal owners take their keys ahead of any row.
/// </summary>
public sealed class OneTableUiTests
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

    // A plate and a sketch beside it, the plate selected: one document for a test that goes into sketch mode and out,
    // never a second opened over one edited (which would ask, and wait for ever headless).
    private static async Task<(Node Plate, Node Sketch)> PlateAndSketch(MainView view)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(plate, sketch), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Graph.Focus();
        return (plate, sketch);
    }

    private static async Task EnterSketch(MainView view, Node sketch)
    {
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        FocusView(view);
    }

    private static async Task<Node> Sketching(MainView view)
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        FocusView(view);
        return sketch;
    }

    // The 3D view itself focused, as a click on it leaves it.
    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None, PhysicalKey physical = PhysicalKey.None, string? symbol = null) =>
        window.KeyPress(key, modifiers, physical, symbol);

    // A view turned away from fitting, so a fit is seen as the camera's destination changing.
    private static Viewer.CameraPose Turned(MainView view)
    {
        view.Model.Session.PointerDown(500, 400, Viewer.PointerButton.Right);
        view.Model.Session.PointerMove(600, 450);
        view.Model.Session.PointerUp(600, 450, Viewer.PointerButton.Right, Viewer.Modifiers.None);
        return view.Model.Session.Destination;
    }

    private static IEnumerable<string> Said(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>();

    // ----- Ids

    [AvaloniaFact]
    public async Task Every_id_swarf_knows_is_offered_and_every_command_offered_has_one_swarf_knows()
    {
        var (window, view) = Open();
        var (plate, sketch) = await PlateAndSketch(view);
        var offered = new HashSet<string>(StringComparer.Ordinal);
        var operations = view.Store.Registry.All.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        void Take() => offered.UnionWith(view.PaletteCommands().Select(i => i.CommandId).OfType<string>().Where(id => !operations.Contains(id))
                                             .Concat(view.WindowCommands().Select(c => c.Id)));

        // Every state the palette offers differently in: a node selected; a function being edited; sketch mode.
        Take();
        view.Store.Dispatch(s => Commands.NewFunction(s, "Function"));
        await Settle(view);
        Take();
        view.Store.Dispatch(s => Commands.EditFunction(s, null));
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        await EnterSketch(view, sketch);
        Take();

        var known = SwarfKeys.Commands.Where(id => !SwarfKeys.HeadOnly.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(offered.Except(known).Order(StringComparer.Ordinal)); // offered, and not among the ids Swarf knows (or a head's own)
        Assert.Empty(known.Except(offered).Order(StringComparer.Ordinal)); // known, and offered nowhere
        Assert.All(SwarfKeys.HeadOnly.Keys, id => Assert.DoesNotContain(id, offered)); // a head's own, offered without the head

        // Every row of Swarf's own names a command Swarf has.
        Assert.All(SwarfKeys.Rows, r => Assert.True(view.Known(r.Command), $"{r.Chord} names {r.Command}, which Swarf hasn't got."));
        window.Close();
    }

    // ----- Where one character acts

    [AvaloniaFact]
    public async Task A_one_character_key_acts_with_the_view_or_the_graph_focused()
    {
        var (window, view) = Open();
        await Plate(view);
        var turned = Turned(view);
        view.Graph.Focus();
        Press(window, Key.F);
        await Settle(view);
        Assert.NotEqual(turned, view.Model.Session.Destination);

        turned = Turned(view);
        FocusView(view);
        Press(window, Key.F);
        await Settle(view);
        Assert.NotEqual(turned, view.Model.Session.Destination);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("a text box")]
    [InlineData("a choice")]
    [InlineData("a checkbox")]
    [InlineData("a button in the sidebar")]
    [InlineData("an open menu")]
    public async Task A_one_character_key_does_nothing_where_the_focus_is_not_on_the_model(string where)
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        var turned = Turned(view);
        Control focused = where switch
        {
            "a text box" => view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "KeysSearch"),
            "a choice" => view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NavigationPreset"),
            "a checkbox" => view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ZoomToPointer"),
            "a button in the sidebar" => view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeysResetAll"),
            _ => view.Graph,
        };
        focused.Focus();
        if (where == "an open menu")
        {
            Press(window, Key.F10, RawInputModifiers.Shift);
            await Settle(view);
            Assert.NotNull(view.OpenMenu);
        }

        Press(window, Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
        Press(window, Key.E, RawInputModifiers.Shift, PhysicalKey.E, "E");
        await Settle(view);
        Assert.Equal(turned, view.Model.Session.Destination); // F didn't fit
        Assert.Equal("part.box", view.Store.State.SelectedNode!.Operation); // Shift+E added no Extrude
        view.OpenMenu?.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_single_letter_keys_switch_turns_every_one_character_key_off_and_leaves_ctrl_and_alt_working()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        var plate = await Plate(view);
        view.ShowKeys();
        await Settle(view);
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "SingleLetters").IsChecked = false;
        await Settle(view);
        Assert.Equal("off", preferences.Get(KeyTable.SingleLettersPreference));
        Assert.False(view.Keys.SingleLetters);

        var turned = Turned(view);
        view.Graph.Focus();
        Press(window, Key.F);
        Press(window, Key.E, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal(turned, view.Model.Session.Destination);
        Assert.Equal(plate.Id, view.Store.State.Selected);
        Press(window, Key.D, RawInputModifiers.Control); // Ctrl chords still work
        await Settle(view);
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count);
        window.Close();

        // Kept for the next run.
        var (again, next) = Open(preferences);
        await Settle(next);
        Assert.False(next.Keys.SingleLetters);
        again.Close();
    }

    // ----- Sketch mode's letters, rows of the sketching context

    [AvaloniaFact]
    public async Task A_sketch_tools_letter_can_be_changed_and_its_old_letter_no_longer_chooses_it()
    {
        var (window, view) = Open();
        await Sketching(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("sketch.circle", KeyChord.Parse("K")!);
        await Settle(view);
        Assert.Equal("K", view.Keys.Shown("sketch.circle"));
        Assert.Equal("K", Avalonia.Automation.AutomationProperties.GetAcceleratorKey(view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "SketchCircle")));
        FocusView(view);
        Press(window, Key.C);
        await Settle(view);
        Assert.NotEqual(SketchTool.Circle, view.Store.State.Sketching!.Tool);
        Press(window, Key.K);
        await Settle(view);
        Assert.Equal(SketchTool.Circle, view.Store.State.Sketching!.Tool);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Shift_G_shows_or_hides_the_rest_of_the_model_in_every_mode_and_G_is_the_polygon_in_sketch_mode()
    {
        var (window, view) = Open();
        // A plate with a sketch on its top face, and a block joined on: the plate a step before the model's end, so there
        // is a rest of the model behind it, and a model behind the sketch.
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var sketch = Core.Sketching.SketchNodes.Create("circle c (0, 0) 5\ncoincident c.center origin\nradius c = 5 mm")
            .WithArgument("plane", Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")).WithName("holes");
        var block = Node.Create("part.box", 1, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("block");
        var end = Node.Create("op.join", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(block.Id))).WithName("model");
        await view.OpenExampleAsync(Graph.Of(plate, sketch, block, end), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Graph.Focus();
        var behind = view.Store.State.View.ModelBehind;
        Press(window, Key.G, RawInputModifiers.Shift);
        await Settle(view);
        Assert.NotEqual(behind, view.Store.State.View.ModelBehind);
        Press(window, Key.G);
        await Settle(view);
        Assert.Equal(behind, view.Store.State.View.ModelBehind);

        // In sketch mode Shift+G toggles the sketch's own state (E3), the model behind the sketch; G is the Polygon tool.
        await EnterSketch(view, sketch);
        var sketchBehind = view.Store.State.View.ModelBehindSketch;
        Press(window, Key.G, RawInputModifiers.Shift);
        await Settle(view);
        Assert.NotEqual(sketchBehind, view.Store.State.View.ModelBehindSketch);
        Assert.Equal(behind, view.Store.State.View.ModelBehind);
        Assert.NotEqual(SketchTool.Polygon, view.Store.State.Sketching!.Tool);
        Press(window, Key.G);
        await Settle(view);
        Assert.Equal(SketchTool.Polygon, view.Store.State.Sketching!.Tool);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.D, "duplicating")]
    [InlineData(Key.C, "copying")]
    [InlineData(Key.E, "suppressing")]
    [InlineData(Key.G, "grouping")]
    [InlineData(Key.A, "selecting every node")]
    public async Task A_nodes_key_in_sketch_mode_says_why_it_does_nothing(Key key, string what)
    {
        var (window, view) = Open();
        await Sketching(view);
        view.Graph.Focus();
        var graph = view.Store.State.Graph;
        Press(window, key, RawInputModifiers.Control);
        await Settle(view);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Contains(Said(view), t => t.Contains($"In sketch mode {what} works on the graph's nodes", StringComparison.Ordinal));
        window.Close();
    }

    // ----- Figures and punctuation by their place

    [AvaloniaFact]
    public async Task A_punctuation_key_is_the_key_in_that_place_and_shown_by_the_makers_own_label_once_pressed()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        string Shown() => view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.view.back")
                              .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysShown").Text!;
        Assert.Contains("[ (US label)", Shown(), StringComparison.Ordinal);
        // Marked wherever it's shown, as it may not be what the maker's key shows: the palette and the menus too.
        Assert.Equal("[ (US label)", view.PaletteCommands().Single(i => i.CommandId == "view.back").Shortcut);

        // A German keyboard: ü where a US keyboard has [. Previous view, as [ is.
        var start = view.Model.Session.Destination;
        Turned(view);
        view.Graph.Focus();
        Press(window, Key.Oem1, RawInputModifiers.None, PhysicalKey.BracketLeft, "ü");
        await Settle(view);
        Assert.Equal(start, view.Model.Session.Destination);
        view.ShowKeys();
        await Settle(view);
        Assert.StartsWith("Ü, the view", Shown(), StringComparison.Ordinal);
        Assert.DoesNotContain("US label", Shown(), StringComparison.Ordinal);
        Assert.Equal("Ü", view.PaletteCommands().Single(i => i.CommandId == "view.back").Shortcut);

        // The layout changed to UK: learnt again at the next press.
        view.Graph.Focus();
        Press(window, Key.OemOpenBrackets, RawInputModifiers.None, PhysicalKey.BracketLeft, "[");
        await Settle(view);
        view.ShowKeys();
        await Settle(view);
        Assert.StartsWith("[, the view", Shown(), StringComparison.Ordinal);
        window.Close();
    }

    // ----- The modal owners, ahead of every row

    [AvaloniaFact]
    public async Task A_figure_starts_a_size_while_a_shape_is_drawn_ahead_of_the_views_5()
    {
        var (window, view) = Open();
        await Sketching(view);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 1, true, false));
        await Settle(view);
        var orthographic = view.Store.State.View.Orthographic;
        FocusView(view);
        Press(window, Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        await Settle(view);
        Assert.Equal(orthographic, view.Store.State.View.Orthographic); // not the view's 5
        Assert.NotNull(view.Model.Session.Entry); // a size being typed

        // In the size's box a letter is typed, never a tool's row.
        Press(window, Key.C, RawInputModifiers.None, PhysicalKey.C, "c");
        await Settle(view);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching!.Tool);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Alt_up_given_in_the_view_asks_first_as_level_the_view_has_it()
    {
        // Alt+Up was the view's to give with nothing on it; since the roll (keys step 3) it is Level the view's, so giving it
        // asks first, as any key another command has, and nothing changes until the answer.
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Change("view.fit");
        window.KeyPress(Key.Up, RawInputModifiers.Alt, PhysicalKey.None, null);
        await Settle(view);
        Assert.Equal("F", view.Keys.Shown("view.fit")); // not yet
        var said = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "KeysSaid");
        Assert.Contains("Alt+Up is Level the view's now", said.Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.End, RawInputModifiers.None, "End")]
    [InlineData(Key.Space, RawInputModifiers.None, "Space")]
    public async Task In_the_view_enter_space_the_arrows_and_home_may_be_given(Key key, RawInputModifiers modifiers, string written)
    {
        // D6: fixed in a list, a text box or the graph, where they move or press; the view's to give. Shadowing the graph's
        // own, which the page says. (Enter, Home, Page Up and Down and the plain arrows are Swarf's own in the view since the
        // keys step 2, and Alt with every arrow since the roll, keys step 3: giving one asks first, as any key another
        // command has.)
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Change("view.fit");
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        await Settle(view);
        Assert.False(view.KeysPage!.Capturing);
        Assert.Equal(written, view.Keys.Shown("view.fit"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_kept_for_a_text_box_acts_while_a_box_is_typed_in_and_nowhere_else()
    {
        // A text box keeps every key but the window's chords; a row of its own context is the one other thing that reaches
        // past it (no row of Swarf's own is there yet: the maker's, from the preferences).
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, """{"format":1,"changes":[{"command":"app.palette","context":"text-box","keys":[["Ctrl+J"]]}]}""");
        var (window, view) = Open(preferences);
        await Plate(view);
        var palette = view.GetVisualDescendants().OfType<Palette>().Single();
        view.Graph.Focus();
        Press(window, Key.J, RawInputModifiers.Control);
        await Settle(view);
        Assert.False(palette.IsOpen); // not in the graph
        view.ShowKeys();
        await Settle(view);
        view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "KeysSearch").Focus();
        Press(window, Key.J, RawInputModifiers.Control);
        await Settle(view);
        Assert.True(palette.IsOpen);
        window.Close();
    }

    // ----- Round 2 of the review

    [AvaloniaFact]
    public async Task Up_given_in_the_view_turns_nothing_in_the_graph_which_keeps_its_arrows()
    {
        // D6: the arrows are fixed in the graph; given in the view (Swarf's own turn it), they act only with the 3D view
        // itself focused.
        var (window, view) = Open();
        var (plate, sketch) = await PlateAndSketch(view);
        Assert.Equal("Up", view.Keys.Shown("view.turn-up"));
        view.Store.Dispatch(s => Commands.Select(s, sketch.Id));
        await Settle(view);
        var turned = Turned(view);
        view.Graph.Focus();
        Press(window, Key.Up);
        await Settle(view);
        Assert.Equal(plate.Id, view.Store.State.Selected); // the graph's: the node above
        Assert.Equal(turned, view.Model.Session.Destination);
        FocusView(view);
        Press(window, Key.Up);
        await Settle(view);
        Assert.NotEqual(turned, view.Model.Session.Destination); // the view's: turned
        Assert.Equal(plate.Id, view.Store.State.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_given_in_the_view_waits_while_choosing_which_keeps_its_rule_first()
    {
        // D7: Enter keeps its meaning while something is pending; the key given Enter (Swarf's own: Repeat) acts only once
        // nothing is.
        var (window, view) = Open();
        await Plate(view);
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Invoke(_ => { });
        await Settle(view);
        Assert.NotNull(view.Store.State.Choosing);
        FocusView(view);
        Press(window, Key.Enter);
        await Settle(view);
        Assert.Null(view.Store.State.Choosing); // the rule kept
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count); // and nothing repeated
        FocusView(view);
        Press(window, Key.Enter);
        await Settle(view);
        Assert.Equal(3, view.Store.State.Graph.Nodes.Count); // nothing pending: Repeat's, a second Fillet
        window.Close();
    }

    [AvaloniaFact]
    public async Task Keys_that_cant_be_read_are_set_aside_untouched_survive_a_later_write_and_can_be_forgotten()
    {
        const string kept = """{"format":3,"changes":[{"command":"view.fit","context":"view","add":[["V","F"]]}]}""";
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, kept);
        var (window, view) = Open(preferences);
        await Settle(view);
        Assert.Contains(Said(view), t => t.Contains("set aside, untouched", StringComparison.Ordinal));
        Assert.Equal(kept, preferences.Get(KeyTable.UnreadPreference));
        view.ShowKeys();
        await Settle(view);
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "SingleLetters").IsChecked = false; // an unrelated write
        await Settle(view);
        Assert.Equal("off", preferences.Get(KeyTable.SingleLettersPreference));
        Assert.Equal(kept, preferences.Get(KeyTable.UnreadPreference));
        Assert.Contains(Said(view), t => t.Contains("couldn't be read are set aside", StringComparison.Ordinal));
        view.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Forget the keys that couldn't be read")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal("", preferences.Get(KeyTable.UnreadPreference));
        window.Close();

        // Opened again, nothing more is set aside or said.
        var (again, next) = Open(preferences);
        await Settle(next);
        Assert.DoesNotContain(Said(next), t => t.Contains("couldn't be read", StringComparison.Ordinal));
        again.Close();
    }

    [AvaloniaFact]
    public async Task With_single_letters_off_a_figure_starts_no_size_and_Tab_does()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.SingleLettersPreference, "off");
        var (window, view) = Open(preferences);
        await Sketching(view);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 1, true, false));
        await Settle(view);
        FocusView(view);
        Press(window, Key.D5, RawInputModifiers.None, PhysicalKey.Digit5, "5");
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Size); // a figure is one character: off
        Press(window, Key.Tab);
        await Settle(view);
        Assert.NotNull(view.Store.State.Sketching!.Size); // Tab opens the size's box, empty, whatever the switch
        window.KeyTextInput("25");
        Press(window, Key.Enter);
        await Settle(view);
        Assert.Contains("25 mm", Core.Sketching.SketchNodes.Text(view.Store.State.Graph.Nodes[0]).Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_one_character_key_where_it_doesnt_act_says_where_it_does_once_a_run()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ZoomToPointer").Focus();
        Press(window, Key.F);
        await Settle(view);
        Assert.Contains(Said(view), t => t == "F acts with the view or the graph focused.");
        Press(window, Key.G);
        await Settle(view);
        Assert.DoesNotContain(Said(view), t => t.StartsWith("G acts", StringComparison.Ordinal)); // once a run
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_command_with_a_fixed_key_can_be_given_another_and_its_fixed_key_stays()
    {
        var (window, view) = Open();
        await Plate(view);
        view.ShowKeys();
        await Settle(view);
        var row = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "KeysRow.node.copy");
        Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Ctrl+C fixed");
        Assert.Contains(row.GetVisualDescendants().OfType<Button>(), b => Avalonia.Automation.AutomationProperties.GetName(b) == "Add a key to Copy the node");
        Assert.DoesNotContain(row.GetVisualDescendants().OfType<Button>(), b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Take away", StringComparison.Ordinal) == true);
        view.KeysPage!.Add("node.copy");
        Press(window, Key.J, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Settle(view);
        Assert.Equal("Ctrl+C or Ctrl+Shift+J", view.PaletteCommands().Single(i => i.CommandId == "node.copy").Shortcut);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_sketch_mode_the_palettes_copy_is_as_it_was_and_only_the_key_says_why()
    {
        var (window, view) = Open();
        await Sketching(view);
        Assert.Null(view.PaletteCommands().Single(i => i.CommandId == "node.copy").Unavailable);
        Assert.Null(view.PaletteCommands().Single(i => i.CommandId == "node.duplicate").Unavailable);
        window.Close();
    }

    // ----- Round 3 of the review

    [AvaloniaFact]
    public async Task With_single_letters_on_Tab_moves_the_focus_as_ever_even_with_a_polygon_chosen()
    {
        var (window, view) = Open();
        await Sketching(view);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon)); // a size can be typed at once: its sides
        await Settle(view);
        FocusView(view);
        var viewer = view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single();
        Press(window, Key.Tab);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Size);
        Assert.False(viewer.IsFocused); // Tab went on to the next stop
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_single_letters_off_Tab_opens_the_size_and_Shift_Tab_leaves_it()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.SingleLettersPreference, "off");
        var (window, view) = Open(preferences);
        await Sketching(view);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
        await Settle(view);
        FocusView(view);
        Press(window, Key.Tab);
        await Settle(view);
        Assert.NotNull(view.Store.State.Sketching!.Size);
        Assert.True(view.Model.EntryFocused);
        Press(window, Key.Tab, RawInputModifiers.Shift);
        await Settle(view);
        Assert.Null(view.Store.State.Sketching!.Size); // left, nothing kept
        Assert.True(view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().IsFocused);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_word_naming_a_key_names_the_makers_key_now_and_its_own_label_once_learnt()
    {
        var (window, view) = Open();
        await Plate(view);
        // The problems' list is out of sight until opened: its buttons are found among the window's controls, shown or not.
        string Accelerator(string name) => Avalonia.Automation.AutomationProperties.GetAcceleratorKey(
            view.GetLogicalDescendants().OfType<Control>().First(c => c.Name == name)) ?? "";
        Assert.Equal("F8 or Ctrl+' (US label)", Accelerator("NextProblem"));

        // The problems' keys changed: their buttons say so at once.
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("problems.next", KeyChord.Parse("F7")!);
        view.KeysPage!.Give("edit.undo", KeyChord.Parse("Ctrl+Shift+U")!, add: true);
        await Settle(view);
        Assert.Equal("F7", Accelerator("NextProblem"));
        Assert.Equal("Ctrl+Z or Ctrl+Shift+U", Accelerator("Undo"));

        // The ' key pressed on a German keyboard (ä): its label is learnt, and the words drop "(US label)".
        view.Graph.Focus();
        Press(window, Key.Oem7, RawInputModifiers.None, PhysicalKey.Quote, "ä");
        await Settle(view);
        Assert.Equal("Shift+F8 or Ctrl+Shift+Ä", Accelerator("PreviousProblem"));
        Assert.DoesNotContain("US label", Accelerator("PreviousProblem"), StringComparison.Ordinal);
        window.Close();
    }
}
