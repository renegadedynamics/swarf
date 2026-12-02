using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A key belongs first to the control that has the focus, where it has a use for it (Ui.Keeps, the one rule, and its
/// table of kinds, Ui.Kinds); the keys that act on the selected node or move its selection (the arrows, F2 and Enter,
/// Delete, cut, copy, paste, duplicate) are the node's only where the focus is about the node, nowhere, or on a plain
/// push button; every other key travels on to the window's shortcuts. Through the app's controls, headless.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(2, "Every box and control typed into, each a short UI case: a minute in all on a loaded machine (24 November 2026).")]
public sealed class WhoseKeysUiTests
{
    // A key that types, as a real keyboard gives it: the key pressed, then its text.
    private static async Task Type(Window window, MainView view, Key key, PhysicalKey physical, string text)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, text);
        window.KeyTextInput(text);
        window.KeyRelease(key, RawInputModifiers.None, physical, text);
        await Settle(window, view);
    }

    private static async Task<Control> Put(Window window, MainView view, StackPanel beside, string kind, string place)
    {
        var control = Make(kind);
        Host(view, beside, place).Children.Insert(0, control);
        await Settle(window, view);
        return control;
    }

    // The control focused, as a click or Tab leaves it; for an open combo box, its first item, where the focus goes.
    private static async Task<IInputElement> FocusOn(Window window, MainView view, Control control, string kind)
    {
        IInputElement target = control;
        if (kind == "combo box's open list")
        {
            var combo = (ComboBox)control;
            combo.IsDropDownOpen = true;
            await Settle(window, view);
            target = (IInputElement)combo.ContainerFromIndex(0)!;
        }

        target.Focus();
        await Settle(window, view);
        Assert.True(ReferenceEquals(target, Focused(window)), $"The {kind} didn't take the focus.");
        return target;
    }

    public static TheoryData<string, string> Kinds()
    {
        var data = new TheoryData<string, string>();
        foreach (var kind in new[] { "slider", "combo box", "combo box's open list", "checkbox", "toggle button", "radio button", "text box", "selectable text" })
        {
            data.Add(kind, "inspector");
            data.Add(kind, "window");
        }

        return data;
    }

    /// <summary>The fault recorded: a slider's arrows were taken from it, and moved the graph's selection.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task The_arrows_are_the_focused_controls_and_never_move_the_selection(string kind, string place)
    {
        var (window, view, beside) = await Open();
        var control = await Put(window, view, beside, kind, place);
        foreach (var (key, physical) in new[] { (Key.Up, PhysicalKey.ArrowUp), (Key.Down, PhysicalKey.ArrowDown), (Key.Left, PhysicalKey.ArrowLeft), (Key.Right, PhysicalKey.ArrowRight) })
        {
            await FocusOn(window, view, control, kind);
            var (graph, selected, expanded) = (view.Store.State.Graph, view.Store.State.Selected, view.Store.State.Expanded);
            await Press(window, view, key, RawInputModifiers.None, physical);
            Assert.True(selected == view.Store.State.Selected, $"{key} on a {kind} in the {place} moved the graph's selection.");
            Assert.True(ReferenceEquals(graph, view.Store.State.Graph), $"{key} on a {kind} in the {place} changed the graph.");
            Assert.True(ReferenceEquals(expanded, view.Store.State.Expanded), $"{key} on a {kind} in the {place} expanded or collapsed a node.");
        }

        window.Close();
    }

    /// <summary>A slider moves with its arrows, and the graph's selection stays; a closed combo box steps through its
    /// choices with Up and Down.</summary>
    [AvaloniaFact]
    public async Task A_slider_moves_with_its_arrows_and_a_combo_box_steps_with_them()
    {
        var (window, view, beside) = await Open();
        var slider = (Slider)await Put(window, view, beside, "slider", "inspector");
        slider.SmallChange = 0.1;
        await FocusOn(window, view, slider, "slider");
        await Press(window, view, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight);
        Assert.True(slider.Value > 0, "Right on a slider didn't move it.");
        var moved = slider.Value;
        await Press(window, view, Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft);
        Assert.True(slider.Value < moved, "Left on a slider didn't move it back.");

        // The view's own slider, outside the inspector.
        var explode = view.Model.GetVisualDescendants().OfType<Slider>().Single(s => s.Name == "Explode");
        ((Control)explode.Parent!).IsVisible = true;
        await Settle(window, view);
        var selected = view.Store.State.Selected;
        await FocusOn(window, view, explode, "slider");
        await Press(window, view, Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight);
        Assert.True(explode.Value > 0, "Right on the view's explode slider didn't move it.");
        Assert.Equal(selected, view.Store.State.Selected);

        var combo = (ComboBox)await Put(window, view, beside, "combo box", "window");
        await FocusOn(window, view, combo, "combo box");
        await Press(window, view, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown);
        Assert.Equal(1, combo.SelectedIndex);
        Assert.Equal(selected, view.Store.State.Selected);
        window.Close();
    }

    /// <summary>F2 and Enter name the selected node only where the focus is about it: on any control of its own they are
    /// that control's (a text box's Enter keeps what's typed), never a rename that takes the focus away.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task F2_and_Enter_name_the_node_only_where_the_focus_is_about_it(string kind, string place)
    {
        var (window, view, beside) = await Open();
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var control = await Put(window, view, beside, kind, place);
        foreach (var (key, physical) in new[] { (Key.F2, PhysicalKey.F2), (Key.Enter, PhysicalKey.Enter) })
        {
            await FocusOn(window, view, control, kind);
            await Press(window, view, key, RawInputModifiers.None, physical);
            Assert.False(graph.Naming, $"{key} on a {kind} in the {place} began naming the node.");
            if (kind == "combo box's open list")
            {
                ((ComboBox)control).IsDropDownOpen = false;
                await Settle(window, view);
            }
        }

        window.Close();
    }

    /// <summary>The graph's own keys still work where the focus is about the node, and where nothing has it; but for the
    /// arrows, which the 3D view itself, focused, turns with (D6).</summary>
    [AvaloniaTheory]
    [InlineData("graph")]
    [InlineData("view")]
    [InlineData("nothing")]
    public async Task The_graphs_keys_work_from_the_graph_the_view_or_nowhere(string place)
    {
        var (window, view, _) = await Open();
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var round = view.Store.State.Selected!.Value;

        async Task FocusPlace()
        {
            switch (place)
            {
                case "graph": graph.Focus(); break;
                case "view": view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus(); break;
                default: TopLevel.GetTopLevel(window)!.FocusManager!.Focus(null); break;
            }

            await Settle(window, view);
        }

        // The arrows given in the view (Swarf's own: they turn it, D6) act there only with the 3D view itself focused; the
        // graph, and nothing focused, keep them.
        var turned = view.Model.Session.Destination;
        await FocusPlace();
        await Press(window, view, Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp);
        Assert.Equal(place != "view", round != view.Store.State.Selected);
        Assert.Equal(place == "view", turned != view.Model.Session.Destination);
        await FocusPlace();
        await Press(window, view, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown);
        Assert.Equal(round, view.Store.State.Selected);
        await FocusPlace();
        await Press(window, view, Key.F2, RawInputModifiers.None, PhysicalKey.F2);
        Assert.True(graph.Naming, $"F2 with the focus on the {place} didn't begin naming the node.");
        window.Close();
    }

    /// <summary>A letter or a figure typed in each kind of box goes into the box, and is no shortcut: 5 (orthographic) and
    /// F (fit) here.</summary>
    [AvaloniaTheory]
    [InlineData("text box in the window")]
    [InlineData("text box in the inspector")]
    [InlineData("a Number's value")]
    [InlineData("the palette's search")]
    [InlineData("naming in the graph")]
    public async Task A_letter_or_figure_typed_in_a_box_goes_into_it(string box)
    {
        var (window, view, beside) = await Open();
        TextBox field;
        switch (box)
        {
            case "a Number's value":
                view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
                await Settle(window, view);
                field = Find<TextBox>(view, "Edit.value");
                break;
            case "the palette's search":
                view.ShowPalette("");
                await Settle(window, view);
                field = Find<TextBox>(view, "PaletteSearch");
                break;
            case "naming in the graph":
                var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
                graph.EditName(view.Store.State.Selected!.Value);
                await Settle(window, view);
                field = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Name?.StartsWith("NameBox", StringComparison.Ordinal) == true);
                break;
            default:
                field = (TextBox)await Put(window, view, beside, "text box", box.EndsWith("inspector", StringComparison.Ordinal) ? "inspector" : "window");
                break;
        }

        field.Focus();
        field.CaretIndex = field.Text?.Length ?? 0;
        await Settle(window, view);
        var before = field.Text ?? "";
        var orthographic = view.Store.State.View.Orthographic;
        await Type(window, view, Key.D5, PhysicalKey.Digit5, "5");
        await Type(window, view, Key.F, PhysicalKey.F, "f");
        Assert.Equal(before + "5f", field.Text);
        Assert.Equal(orthographic, view.Store.State.View.Orthographic);
        window.Close();
    }

    /// <summary>A key the focused control has no use for travels on: a figure on a checkbox is the view's shortcut.</summary>
    [AvaloniaFact]
    public async Task A_key_a_control_has_no_use_for_travels_on_to_the_window()
    {
        var (window, view, beside) = await Open();
        var check = await Put(window, view, beside, "checkbox", "inspector");
        await FocusOn(window, view, check, "checkbox");
        // Ctrl+K, which a checkbox has no use for, travels on: the palette opens.
        await Press(window, view, Key.K, RawInputModifiers.Control, PhysicalKey.K);
        Assert.True(view.GetVisualDescendants().OfType<Palette>().Single().IsOpen);
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        await FocusOn(window, view, check, "checkbox");

        // A one-character key travels on too, but acts only with the view or the graph focused (C15's keys step 1,
        // *proposed*): 5 on a checkbox in the inspector switches nothing.
        var orthographic = view.Store.State.View.Orthographic;
        await Type(window, view, Key.D5, PhysicalKey.Digit5, "5");
        Assert.Equal(orthographic, view.Store.State.View.Orthographic);
        window.Close();
    }

    /// <summary>Delete and Backspace in a text box delete a character, and no node.</summary>
    [AvaloniaTheory]
    [InlineData("inspector")]
    [InlineData("window")]
    public async Task Delete_in_a_text_box_deletes_a_character_and_no_node(string place)
    {
        var (window, view, beside) = await Open();
        var box = (TextBox)await Put(window, view, beside, "text box", place);
        box.Text = "abc";
        box.Focus();
        box.CaretIndex = 1;
        await Settle(window, view);
        var count = Tree.AllNodes(view.Store.State.Graph).Count;
        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.Equal("ac", box.Text);
        await Press(window, view, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace);
        Assert.Equal("c", box.Text);
        Assert.Equal(count, Tree.AllNodes(view.Store.State.Graph).Count);
        window.Close();
    }

    // ----- Esc and Enter, each with several owners: the focused control first; then a drag; then the list of what's
    // under the pointer; then choosing; then sketch mode; then the view's picks and focus.

    /// <summary>
    /// While choosing edges for a Fillet: Esc in a text box, or on an open combo box's list, is that control's, and
    /// choosing goes on; Esc on a closed combo box, which has no use for it, cancels choosing. Enter on a combo box is
    /// the combo box's, and keeps no rule; in the graph it keeps the rule.
    /// </summary>
    [AvaloniaFact]
    public async Task Esc_and_Enter_while_choosing_are_the_focused_controls_first()
    {
        var (window, view, beside) = await Open();
        view.PaletteCommands().Single(i => i.Id == "part.box").Run();
        await Settle(window, view);
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Choosing);

        var box = await Put(window, view, beside, "text box", "window");
        await FocusOn(window, view, box, "text box");
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.True(view.Store.State.Choosing is not null, "Esc in a text box cancelled choosing.");

        var combo = (ComboBox)await Put(window, view, beside, "combo box", "window");
        await FocusOn(window, view, combo, "combo box's open list");
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.False(combo.IsDropDownOpen, "Esc didn't close the combo box's list.");
        Assert.True(view.Store.State.Choosing is not null, "Esc on an open combo box's list cancelled choosing too.");

        await FocusOn(window, view, combo, "combo box");
        await Press(window, view, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
        Assert.True(view.Store.State.Choosing is not null, "Enter on a combo box kept the rule.");
        combo.IsDropDownOpen = false;
        await Settle(window, view);

        await FocusOn(window, view, combo, "combo box");
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.True(view.Store.State.Choosing is null, "Esc on a closed combo box didn't cancel choosing.");
        window.Close();
    }

    /// <summary>In sketch mode: Esc in a text box is the box's, and sketch mode stays as it was; on a checkbox, which has
    /// no use for it, it steps sketch mode back. A tool's letter typed in a box goes into the box.</summary>
    [AvaloniaFact]
    public async Task In_sketch_mode_Esc_and_the_tools_letters_are_a_boxs_first()
    {
        var (window, view, beside) = await Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf")); // not OpenExampleAsync, which would ask first about the edited graph
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Settle(window, view);

        var box = (TextBox)await Put(window, view, beside, "text box", "window");
        await FocusOn(window, view, box, "text box");
        box.CaretIndex = box.Text!.Length;
        await Type(window, view, Key.R, PhysicalKey.R, "r");
        Assert.EndsWith("r", box.Text, StringComparison.Ordinal);
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal(SketchTool.Line, view.Store.State.Sketching?.Tool);
        // Delete in the box deletes a character, never what's selected in the sketch.
        var text = Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text;
        box.CaretIndex = 0;
        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.Equal(text, Core.Sketching.SketchNodes.Text(view.Store.State.Graph[sketch.Id]).Text);

        var check = await Put(window, view, beside, "checkbox", "window");
        await FocusOn(window, view, check, "checkbox");
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal(SketchTool.Select, view.Store.State.Sketching?.Tool);
        window.Close();
    }

    /// <summary>Delete in sketch mode, on a Number a dimension uses, asks first, as Delete in the graph does: No leaves
    /// it, Yes deletes it, the dimension's value left missing. Where nothing uses what's selected, it goes at once.</summary>
    [AvaloniaFact]
    public async Task Delete_in_sketch_mode_asks_where_something_uses_what_goes()
    {
        var (window, view, _) = await Open();
        var sketch = SketchDeletingTests.Sketch();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(window, view);
        // The top's length, which nothing uses: no question.
        var top = SketchView.Of(view.Store.State, sketch.Id)!.Constraints.Single(c => c.Line.StartsWith("length top", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [top]));
        await Settle(window, view);
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        await Settle(window, view);
        var count = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Count;
        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.Equal("", Banners(view));
        Assert.Equal(count - 1, Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Count);
        var width = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph[sketch.Id]).Single(n => n.Name == "width").Id;
        view.Store.Dispatch(s => Commands.Select(s, width));
        await Settle(window, view);
        view.GetVisualDescendants().OfType<GraphPanel>().Single().Focus();
        await Settle(window, view);

        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Assert.Equal("Delete width? size's value will be missing.", Banners(view));
        Find<Button>(view, "BannerNo").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Graph.Find(width));

        await Press(window, view, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
        Find<Button>(view, "BannerYes").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        Assert.Null(view.Store.State.Graph.Find(width));
        Assert.NotNull(view.Store.State.Sketching);

        window.Close();
    }

    [AvaloniaFact]
    public void The_rule_is_by_kind_and_fails_safe()
    {
        static bool Keeps(object? focused, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
            Ui.Keeps(focused, key, modifiers);

        // Nothing focused, or the graph: nothing kept.
        Assert.False(Keeps(null, Key.Up));
        Assert.False(Keeps(new Border { Focusable = true }.AboutTheNode(), Key.Delete));
        // A plain push button keeps Enter and Space, and nothing of the node's.
        Assert.True(Keeps(new Button(), Key.Enter));
        Assert.True(Keeps(new Button(), Key.Space));
        Assert.False(Keeps(new Button(), Key.Delete));
        Assert.False(Keeps(new Button(), Key.Up));
        // A control of its own keeps the node's keys, used or not, and the keys it uses; the window's chords travel on.
        Assert.True(Keeps(new CheckBox(), Key.Delete));
        Assert.True(Keeps(new CheckBox(), Key.Up));
        Assert.True(Keeps(new CheckBox(), Key.F2));
        Assert.False(Keeps(new CheckBox(), Key.D5));
        Assert.True(Keeps(new Slider(), Key.Right));
        Assert.True(Keeps(new TextBox(), Key.D5));
        Assert.True(Keeps(new TextBox(), Key.F8));
        Assert.True(Keeps(new TextBox(), Key.Z, KeyModifiers.Control));
        Assert.False(Keeps(new TextBox(), Key.S, KeyModifiers.Control));
        Assert.False(Keeps(new TextBox(), Key.F1));
        // A kind the rule doesn't know keeps every key but the window's chords.
        Assert.True(Keeps(new SplitButton(), Key.Delete));
        Assert.True(Keeps(new Border { Focusable = true }, Key.D5));
        Assert.False(Keeps(new Border { Focusable = true }, Key.K, KeyModifiers.Control));
        // A row of the problems list is about its node, and moves and chooses with its own keys.
        var row = new Border { Focusable = true }.AboutTheNode(KeyUse.Moving | KeyUse.Press | KeyUse.Escape);
        Assert.True(Keeps(row, Key.Down));
        Assert.True(Keeps(row, Key.Escape));
        Assert.False(Keeps(row, Key.Delete));
        Assert.False(Keeps(row, Key.Up, KeyModifiers.Alt));
    }
}
