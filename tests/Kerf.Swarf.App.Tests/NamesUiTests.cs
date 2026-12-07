using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What assistive technology is told beyond a control's name (conventions, names for assistive technology): a graph's row
/// says its node, its operation and its state; the graph's value is the selected node, and says when it changes; the view,
/// which is drawn, is named and described by what the bars say; the status line and the banner are heard as they change;
/// an icon button's tooltip and its name come from one source.
/// </summary>
public sealed class NamesUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    private static AutomationPeer Peer(Control c) => ControlAutomationPeer.CreatePeerForElement(c);

    private static T Find<T>(Visual root, string name) where T : Control => FocusKeysUiTests.Find<T>(root, name);

    private static Node Made(MainView view, string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);

    // A graph's row as assistive technology holds it: the shell round the row drawn (named NodeN, for tests).
    private static ListRow Row(Visual view, string name) => (ListRow)Find<Border>(view, name).Parent!;

    [AvaloniaFact]
    public async Task A_row_of_the_graph_says_its_node_its_operation_and_its_state_as_a_list_item()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var lost = Made(view, "op.move").WithName("lost"); // a Move given nothing to move fails
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, lost), "rows.swarf") with { Selected = plate.Id });
        await Settle(window, view);

        var first = Peer(Row(view, "Node1"));
        Assert.StartsWith("1. plate: Box", first.GetName(), StringComparison.Ordinal);
        Assert.DoesNotContain("error", first.GetName(), StringComparison.Ordinal);
        Assert.DoesNotContain("selected", first.GetName(), StringComparison.Ordinal); // its selection is its state
        Assert.Equal(AutomationControlType.ListItem, first.GetAutomationControlType());
        Assert.True(first.GetProvider<ISelectionItemProvider>()!.IsSelected);
        Assert.Null(first.GetProvider<IExpandCollapseProvider>()); // a box folds nothing
        Assert.Equal((1, 2), (AutomationProperties.GetPositionInSet(Row(view, "Node1")), AutomationProperties.GetSizeOfSet(Row(view, "Node1"))));

        var second = Peer(Row(view, "Node2"));
        Assert.StartsWith("2. lost: Move", second.GetName(), StringComparison.Ordinal);
        Assert.Contains("error: ", second.GetName(), StringComparison.Ordinal); // the red mark, in words
        Assert.False(second.GetProvider<ISelectionItemProvider>()!.IsSelected);

        // Choosing it through assistive technology selects its node, as a click does.
        second.GetProvider<ISelectionItemProvider>()!.Select();
        await Settle(window, view);
        Assert.Equal(lost.Id, view.Store.State.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_row_in_a_block_says_whose_block_and_folds_by_its_expand_state()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.HolePlate(), "plate.swarf"));
        view.Store.Dispatch(Commands.ExpandAll);
        await Settle(window, view);
        var folding = view.GetVisualDescendants().OfType<ListRow>().First(r => r.IsExpanded is not null);
        var peer = Peer(folding);
        Assert.Equal(ExpandCollapseState.Expanded, peer.GetProvider<IExpandCollapseProvider>()!.ExpandCollapseState);
        var inner = view.GetVisualDescendants().OfType<ListRow>().First(r => r.Child?.Name is { } n && n.Count(ch => ch == '.') >= 2);
        Assert.Contains("'s ", Peer(inner).GetName(), StringComparison.Ordinal); // "…, in drilled's body"
        Assert.Matches(@", in .+'s \w+", Peer(inner).GetName());
        peer.GetProvider<IExpandCollapseProvider>()!.Collapse();
        await Settle(window, view);
        Assert.Equal(ExpandCollapseState.Collapsed, Peer(view.GetVisualDescendants().OfType<ListRow>().First(r => r.Child?.Name == folding.Child?.Name)).GetProvider<IExpandCollapseProvider>()!.ExpandCollapseState);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_graph_is_a_list_whose_selection_follows_the_selected_node_told_as_it_changes()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var post = Made(view, "part.cylinder").WithName("post");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, post), "graph.swarf") with { Selected = plate.Id });
        await Settle(window, view);

        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var peer = Peer(graph);
        Assert.Equal("The graph", peer.GetName());
        Assert.Equal(AutomationControlType.List, peer.GetAutomationControlType());
        var selection = peer.GetProvider<ISelectionProvider>()!;
        Assert.StartsWith("1. plate: Box", Assert.Single(selection.GetSelection()).GetName(), StringComparison.Ordinal);

        var told = 0;
        peer.PropertyChanged += (_, e) => told += e.Property == SelectionPatternIdentifiers.SelectionProperty ? 1 : 0;
        view.Store.Dispatch(s => Commands.Select(s, post.Id));
        await Settle(window, view);
        Assert.StartsWith("2. post: Cylinder", Assert.Single(selection.GetSelection()).GetName(), StringComparison.Ordinal);
        Assert.True(told >= 1, "The list's selection changing wasn't told to the platform.");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_view_is_one_named_thing_described_by_what_is_shown_and_picked()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var solid = Tree.AllNodes(view.Store.State.Graph)[0].Id;
        view.Store.Dispatch(s => Commands.Select(s, solid));
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(solid.Value, Scene.ElementKind.Face, 0), new(solid.Value, Scene.ElementKind.Face, 1), new(solid.Value, Scene.ElementKind.Edge, 2) }));
        await Settle(window, view);

        var viewer = view.Model.GetVisualDescendants().OfType<Control>().Single(c => AutomationProperties.GetName(c) == ModelView.ViewName);
        var peer = Peer(viewer);
        Assert.True(peer.IsControlElement());
        Assert.True(viewer.Focusable);
        var status = Find<TextBlock>(view, "ViewStatus").Text!;
        Assert.StartsWith("2 faces and 1 edge picked. ", peer.GetHelpText(), StringComparison.Ordinal);
        Assert.EndsWith(status, peer.GetHelpText(), StringComparison.Ordinal); // the status line's own words, one source
        window.Close();
    }

    // Everything the window's announcer says, as the platform is told it (its name changing, live).
    private static List<string> Heard(MainView view)
    {
        var heard = new List<string>();
        Peer(view.Announcer).PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty && e.NewValue is string said)
            {
                heard.Add(said);
            }
        };
        return heard;
    }

    /// <summary>The review's three actions: a pass of the pointer across the model says nothing; a pick says once what
    /// was picked and what it measures; a number typed says once, when its result is in, the node's size. The status
    /// line, which changes all the while, is not live.</summary>
    [AvaloniaFact]
    public async Task What_is_heard_is_short_and_said_once()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "heard.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        Assert.Equal(AutomationLiveSetting.Off, Peer(Find<TextBlock>(view, "ViewStatus")).GetLiveSetting());
        var heard = Heard(view);

        // A pass of the pointer across the view.
        var viewer = view.Model.GetVisualDescendants().OfType<Control>().Single(c => AutomationProperties.GetName(c) == ModelView.ViewName);
        for (var i = 0; i <= 60; i++)
        {
            window.MouseMove(Pointing.On(window, viewer, new Point(viewer.Bounds.Width * i / 60, viewer.Bounds.Height / 2), "the view"));
        }

        await Settle(window, view);
        Assert.Empty(heard);

        // A pick.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(plate.Id.Value, Scene.ElementKind.Edge, 0) }));
        await Settle(window, view);
        await view.Model.Measures.Idle;
        await Settle(window, view);
        Assert.Equal("1 edge picked: ", Assert.Single(heard)[..15]);

        // A number typed.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
        await Settle(window, view);
        heard.Clear();
        var length = Find<TextBox>(view, "Edit.length");
        length.Focus();
        length.Text = "90";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(window, view);
        await view.Model.Measures.Idle;
        await Settle(window, view);
        var said = Assert.Single(heard);
        Assert.StartsWith("plate: ", said, StringComparison.Ordinal);
        Assert.Contains("90", said, StringComparison.Ordinal);
        Assert.DoesNotContain("lengths in", said, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A box that refuses what was typed says so at once, and its refusal is its help while it shows.</summary>
    [AvaloniaFact]
    public async Task A_refusal_under_a_box_is_heard_and_is_the_boxs_help()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "refused.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var urgent = new List<(string Words, bool Urgent)>();
        view.Announcer.Announced += (words, now) => urgent.Add((words, now));

        var length = Find<TextBox>(view, "Edit.length");
        length.Focus();
        length.Text = "abc mm";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(window, view);
        length = Find<TextBox>(view, "Edit.length");
        var (words, now) = Assert.Single(urgent);
        Assert.True(now, "A refusal is said at once.");
        Assert.Contains("can't be read", words, StringComparison.Ordinal);
        Assert.Equal(words, Peer(length).GetHelpText());
        window.Close();
    }

    // A plate that a fillet uses, the plate selected and the graph focused: deleting it asks first (D2).
    private static async Task<(Window Window, MainView View, Node Plate, GraphPanel Graph)> UsedPlate()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var rounded = Made(view, "op.fillet", ("shape", new NodeReference(plate.Id)), ("radius", new Literal(new Core.Values.NumberValue(1, Core.Values.Dimension.Length)))).WithName("rounded");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, rounded), "used.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        graph.Focus();
        return (window, view, plate, graph);
    }

    /// <summary>A question appearing moves no focus, so a key pressed after it does what it did before the question
    /// (the base's behaviour): Enter names the node, Space opens the palette, Delete again asks again; the node is never
    /// deleted by a key meant for the graph.</summary>
    [AvaloniaTheory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Space, PhysicalKey.Space)]
    [InlineData(Key.Delete, PhysicalKey.Delete)]
    public async Task A_question_moves_no_focus_so_the_next_key_deletes_nothing(Key key, PhysicalKey physical)
    {
        var (window, view, plate, graph) = await UsedPlate();
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        await Settle(window, view);
        Assert.True(Find<Border>(view, "Banner").IsVisible, "Deleting what others use asks first.");
        Assert.True(graph.IsKeyboardFocusWithin, "The question took the focus.");
        Assert.StartsWith("Delete", view.Announcer.Said, StringComparison.Ordinal); // heard, with its answers
        Assert.Contains("Esc answers Cancel", view.Announcer.Said, StringComparison.Ordinal);

        window.KeyPress(key, RawInputModifiers.None, physical, key == Key.Space ? " " : null);
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Graph.Find(plate.Id));

        // Tab goes to the question's answers first, and Esc answers it Cancel from anywhere.
        graph.Focus();
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        await Settle(window, view);
        if (Find<Border>(view, "Banner").IsVisible)
        {
            Assert.Equal("BannerYes", (window.FocusManager!.GetFocusedElement() as Control)?.Name);
        }

        window.Close();
    }

    // Tab pressed until it comes back to where it started, from what has the focus: each stop, by name.
    private static async Task<List<string>> TabOn(Window window, MainView view, bool back = false)
    {
        var order = new List<string>();
        var seen = new HashSet<IInputElement>();
        for (var i = 0; i < 200; i++)
        {
            window.KeyPress(Key.Tab, back ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.Tab, null);
            await Settle(window, view);
            if (window.FocusManager!.GetFocusedElement() is not Control focused || !seen.Add(focused))
            {
                break;
            }

            order.Add(focused.Name is { Length: > 0 } name ? name : AutomationProperties.GetName(focused) ?? focused.GetType().Name);
        }

        return order;
    }

    private static string Focused(Window window) =>
        window.FocusManager!.GetFocusedElement() is Control c ? c.Name is { Length: > 0 } n ? n : AutomationProperties.GetName(c) ?? c.GetType().Name : "nothing";

    /// <summary>
    /// Only the first Tab after a question appears goes to its first answer, from the graph or from a box; after that Tab
    /// walks the whole window in the ordinary order, the answers ordinary stops in it, never trapped round the banner.
    /// Shift+Tab is never redirected, and a second question redirects once again.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_the_first_Tab_after_a_question_goes_to_its_answers(bool fromABox)
    {
        var (window, view, plate, graph) = await UsedPlate();
        _ = view.AskAsync("A question, as a test asks?", "Yes");
        await Settle(window, view);
        // The order Tab goes in with the question waiting and nothing redirected (the answers ordinary stops).
        _ = await TabOn(window, view); // spends the one redirect wherever the focus is
        Control start = fromABox ? Find<TextBox>(view, "Edit.length") : graph;
        start.Focus();
        var ordinary = await TabOn(window, view);

        // A question asked afresh: its first Tab goes to its first answer, then Tab walks on in the ordinary order. The
        // first is answered by Esc in its banner: Esc elsewhere goes on past it to Esc's last step, which now lets go of
        // the node selected (the owner's ruling of 7 December 2026, C15), and the inspector's stops with it.
        Find<Button>(view, "BannerYes").Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(window, view);
        _ = view.AskAsync("A second question, as a test asks?", "Yes");
        await Settle(window, view);
        start = fromABox ? Find<TextBox>(view, "Edit.length") : graph;
        start.Focus();
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        await Settle(window, view);
        Assert.Equal("BannerYes", Focused(window));
        var after = await TabOn(window, view);
        if (after is [.., "BannerYes"])
        {
            after.RemoveAt(after.Count - 1); // round the whole window, back to the answer it started from
        }

        var at = ordinary.IndexOf("BannerYes");
        Assert.True(at >= 0, "The answers aren't ordinary stops: " + string.Join(" → ", ordinary));
        var rotated = ordinary.Skip(at + 1).Concat(ordinary.Take(at)).ToList();
        Assert.True(rotated.SequenceEqual(after), $"After the first Tab:\n  {string.Join(" → ", after)}\nordinary, from the answer on:\n  {string.Join(" → ", rotated)}");
        Assert.Contains("ProblemsCount", after); // the view's bar is reached: Tab isn't trapped
        Assert.Contains(ModelView.ViewName, after);

        // Shift+Tab is never redirected.
        Find<Button>(view, "BannerYes").Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(window, view);
        _ = view.AskAsync("A third question, as a test asks?", "Yes");
        await Settle(window, view);
        graph.Focus();
        window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
        await Settle(window, view);
        var behind = ordinary.IndexOf("The graph") is var g and > 0 ? ordinary[g - 1] : ordinary[^1];
        Assert.Equal(behind, Focused(window));
        window.Close();
    }

    /// <summary>A choice's list open when the redirected Tab is pressed closes, as the focus leaves it for the answer.
    /// (With no question, headlessly, a Tab with the list open leaves it open, as Avalonia does.)</summary>
    [AvaloniaFact]
    public async Task A_choices_list_open_closes_on_the_Tab_to_a_questions_answers()
    {
        var (window, view, _, _) = await UsedPlate();
        var filter = Find<ComboBox>(view, "Filter");
        filter.Focus();
        filter.IsDropDownOpen = true;
        await Settle(window, view);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        await Settle(window, view);

        filter.Focus();
        filter.IsDropDownOpen = true;
        _ = view.AskAsync("A question, as a test asks?", "Yes");
        await Settle(window, view);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        await Settle(window, view);
        Assert.Equal("BannerYes", Focused(window));
        Assert.False(filter.IsDropDownOpen);
        window.Close();
    }

    /// <summary>A question asked while a box is being typed in, by the maker's own act (Ctrl+N with unsaved changes) or by
    /// Swarf itself (an offer), leaves the focus in the box: what is half typed is neither committed nor lost, and Esc
    /// answers the question, the focus still there.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_question_while_typing_leaves_the_box_as_it_was(bool own)
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "typing.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        view.Store.Dispatch(s => Commands.Rename(s, plate.Id, "slab")); // unsaved changes, so New asks
        await Settle(window, view);
        var length = Find<TextBox>(view, "Edit.length");
        var before = view.Store.State.Graph;
        length.Focus();
        length.Text = "25";
        if (own)
        {
            window.KeyPress(Key.N, RawInputModifiers.Control, PhysicalKey.N, null);
        }
        else
        {
            view.ShowOffer("An offer, as a test makes.", "Take it", () => { }, "Test");
        }

        await Settle(window, view);
        Assert.True(view.Store.State.Dirty, "Not dirty, so New asks nothing.");
        Assert.True(Find<Border>(view, "Banner").IsVisible);
        Assert.Same(length, window.FocusManager!.GetFocusedElement());
        Assert.Equal("25", length.Text);
        Assert.Same(before, view.Store.State.Graph); // not committed

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(window, view);
        if (own)
        {
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(), x => x.Name == "Banner" && x.IsVisible); // answered Cancel
        }

        Assert.Same(length, window.FocusManager!.GetFocusedElement());
        window.Close();
    }

    // Every change the graph tells the platform of: its selection, a row's being selected, a row's words.
    private static List<string> GraphTold(MainView view)
    {
        var told = new List<string>();
        void Watch(AutomationPeer peer, string what) => peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == SelectionPatternIdentifiers.SelectionProperty || e.Property == SelectionItemPatternIdentifiers.IsSelectedProperty ||
                e.Property == AutomationElementIdentifiers.NameProperty)
            {
                told.Add($"{what}: {e.NewValue}");
            }
        };
        Watch(Peer(view.GetVisualDescendants().OfType<GraphPanel>().Single()), "the graph");
        foreach (var row in view.GetVisualDescendants().OfType<GraphPanel>().Single().GetVisualDescendants().OfType<ListRow>())
        {
            Watch(Peer(row), row.Child?.Name ?? "a row");
        }

        return told;
    }

    /// <summary>The graph tells assistive technology of a change only when there is one: its selection when another node
    /// is selected, the selected row's words once, when its result is in; never because the graph was built again, and
    /// never "still being worked out". Its rows, and their peers, are kept across a rebuild.</summary>
    [AvaloniaFact]
    public async Task The_graph_tells_only_real_changes_and_keeps_its_rows()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var post = Made(view, "part.cylinder").WithName("post");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, post), "told.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var row = Row(view, "Node1");
        var peer = Peer(row);

        var told = GraphTold(view);
        var length = Find<TextBox>(view, "Edit.length");
        length.Focus();
        length.Text = "90";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(window, view);
        Assert.True(told.Count <= 1, "A number typed: " + string.Join(" | ", told));
        Assert.DoesNotContain(told, t => t.Contains("still being worked out", StringComparison.Ordinal));
        Assert.Same(row, Row(view, "Node1")); // the same item, and so the same peer, round a row drawn anew
        Assert.Same(peer, Peer(Row(view, "Node1")));

        told = GraphTold(view);
        view.Store.Dispatch(s => Commands.Rename(s, plate.Id, "slab"));
        await Settle(window, view);
        Assert.True(told.Count == 1, "A rename: " + string.Join(" | ", told));

        told = GraphTold(view);
        view.Store.Dispatch(Commands.Undo);
        await Settle(window, view);
        Assert.True(told.Count == 1, "An undo: " + string.Join(" | ", told));

        told = GraphTold(view);
        view.Store.Dispatch(s => Commands.Select(s, post.Id));
        await Settle(window, view);
        Assert.Contains(told, t => t.StartsWith("the graph", StringComparison.Ordinal));
        Assert.True(told.Count <= 3, "Another node selected: the list's selection, and the two rows' own: " + string.Join(" | ", told));

        // A line drawn in sketch mode: nothing from the graph unless the selected row's words changed.
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(window, view);
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        await Settle(window, view);
        told = GraphTold(view);
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(100, 100), 0.5, snapping: false, adding: false));
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(140, 100), 0.5, snapping: false, adding: false));
        await Settle(window, view);
        Assert.True(told.Count <= 1 && told.All(t => !t.StartsWith("the graph", StringComparison.Ordinal)), "A line drawn: " + string.Join(" | ", told));
        window.Close();
    }

    /// <summary>A refusal said twice is heard twice: an urgent message is never dropped as a repeat. A polite one is,
    /// only if it repeats the one just before with nothing done between.</summary>
    [AvaloniaFact]
    public async Task A_refusal_said_twice_is_heard_twice()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "twice.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var heard = new List<(string Words, bool Urgent)>();
        view.Announcer.Announced += (words, urgent) => heard.Add((words, urgent));
        for (var i = 0; i < 2; i++)
        {
            var length = Find<TextBox>(view, "Edit.length");
            length.Focus();
            length.Text = "abc mm";
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await Settle(window, view);
        }

        Assert.Equal(2, heard.Count(h => h.Urgent && h.Words.Contains("can't be read", StringComparison.Ordinal)));

        heard.Clear();
        view.Announcer.Say("A passing notice");
        view.Announcer.Say("A passing notice");
        Assert.Single(heard); // polite, nothing between: once
        window.KeyPress(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null);
        view.Announcer.Say("A passing notice");
        Assert.Equal(2, heard.Count); // the maker did something between: news again
        window.Close();
    }

    /// <summary>The palette's result selected through assistive technology is highlighted, never run; invoked, it runs.
    /// The pointer's hover over a result is never heard; the arrows' moving is.</summary>
    [AvaloniaFact]
    public async Task A_palette_result_selected_is_highlighted_and_only_invoking_runs_it()
    {
        var (window, view) = Open();
        await Settle(window, view);
        view.ShowPalette("box");
        await Settle(window, view);
        var rows = view.GetVisualDescendants().OfType<ListRow>().Where(r => r.FindAncestorOfType<GraphPanel>() is null && r.FindAncestorOfType<ProblemsPanel>() is null).ToList();
        Assert.True(rows.Count >= 2);
        var nodes = Tree.AllNodes(view.Store.State.Graph).Count;
        var second = Peer(rows[1]);
        second.GetProvider<ISelectionItemProvider>()!.Select();
        await Settle(window, view);
        Assert.True(rows[1].IsSelected);
        Assert.Equal(nodes, Tree.AllNodes(view.Store.State.Graph).Count); // nothing run

        var said = view.Announcer.Said;
        window.MouseMove(Pointing.On(window, rows[0], new Point(rows[0].Bounds.Width / 2, rows[0].Bounds.Height / 2), "a result"));
        await Settle(window, view);
        Assert.Equal(said, view.Announcer.Said); // hovering says nothing

        Peer(rows[0]).GetProvider<IInvokeProvider>()!.Invoke();
        await Settle(window, view);
        Assert.NotEqual(nodes, Tree.AllNodes(view.Store.State.Graph).Count); // invoked: run
        window.Close();
    }

    [AvaloniaFact]
    public void An_icon_buttons_tooltip_and_its_name_come_from_one_source_and_nothing_is_said_twice()
    {
        var undo = Ui.IconButton(Icons.Undo2, "Undo", () => { }, keys: "Ctrl+Z");
        Assert.Equal("Undo (Ctrl+Z)", Ui.TooltipWords(undo));
        var peer = Peer(undo);
        Assert.Equal("Undo", peer.GetName());
        Assert.Equal("Ctrl+Z", peer.GetAcceleratorKey());
        Assert.Equal("", peer.GetHelpText()); // not the name again, nor the keys

        var attach = Ui.IconButton(Icons.Paperclip, "Attach a picture", () => { }, help: "a photo of the object");
        Assert.Equal("Attach a picture: a photo of the object", Ui.TooltipWords(attach));
        Assert.Equal("a photo of the object", Peer(attach).GetHelpText());

        // The icon itself is only drawn: nothing to a screen reader.
        Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView((Control)undo.Content!));
    }

    [AvaloniaFact]
    public void A_number_boxs_step_buttons_are_named_however_the_box_is()
    {
        var label = new TextBlock { Text = "Count" };
        var box = new NumericUpDown { Value = 3 };
        AutomationProperties.SetLabeledBy(box, label);
        var window = new Window { Content = new StackPanel { Children = { label, box } } };
        window.Show();
        window.UpdateLayout();
        var parts = box.GetVisualDescendants().OfType<Control>().ToList();
        Assert.Equal("Count: one more", Peer(parts.OfType<RepeatButton>().Single(b => b.Name == "PART_IncreaseButton")).GetName());
        Assert.Equal("Count: one fewer", Peer(parts.OfType<RepeatButton>().Single(b => b.Name == "PART_DecreaseButton")).GetName());
        Assert.Equal("Count", Peer(parts.OfType<TextBox>().Single()).GetName());
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_fields_controls_are_called_by_its_label()
    {
        var (window, view) = Open();
        var moved = Made(view, "op.move", ("by", Core.Operations.Literals.Vector(40, 0, 0))).WithName("moved");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(moved), "field.swarf") with { Selected = moved.Id });
        await Settle(window, view);
        Assert.Equal("By: x", Peer(Find<TextBox>(view, "Edit.by.x")).GetName());
        Assert.Equal("By: z", Peer(Find<TextBox>(view, "Edit.by.z")).GetName());

        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "box.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var length = Find<TextBox>(view, "Edit.length");
        Assert.IsType<TextBlock>(AutomationProperties.GetLabeledBy(length)); // tied to the label a sighted maker reads
        Assert.Equal("Length", Peer(length).GetName());
        window.Close();
    }

    // The order Tab goes in, from the window's start, by each control's own name or its name for assistive technology.
    private static async Task<List<string>> TabOrder(Window window, MainView view)
    {
        window.FocusManager!.Focus(null);
        var order = new List<string>();
        var seen = new HashSet<IInputElement>();
        for (var i = 0; i < 160; i++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            await Settle(window, view);
            if (window.FocusManager!.GetFocusedElement() is not Control focused || !seen.Add(focused))
            {
                break;
            }

            order.Add(focused.Name is { Length: > 0 } name ? name : AutomationProperties.GetName(focused) ?? focused.GetType().Name);
        }

        return order;
    }

    // The order assistive technology's tree gives the view's parts in, depth first.
    private static List<string> TreeOrder(AutomationPeer peer) =>
        [peer.GetName(), .. peer.GetChildren().SelectMany(TreeOrder)];

    /// <summary>Tab, and the tree, go down the view as it is drawn: the bar of the mode the maker is in (sketch mode's,
    /// choosing's) first, then the view, then the status line's bar with the view's standing options. Before, the view
    /// came after the bottom bar, and in sketch mode the tools after Bed.</summary>
    [AvaloniaFact]
    public async Task Tab_and_the_tree_go_down_the_view_as_it_is_drawn_in_every_mode()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var order = await TabOrder(window, view);
        var divider = order.IndexOf("The divider between the sidebar and the view");
        Assert.True(divider >= 0 && order.IndexOf(ModelView.ViewName) == divider + 1 && order.IndexOf("ProblemsCount") == divider + 2, "Tab's order: " + string.Join(" → ", order));
        var tree = TreeOrder(Peer(view.Model));
        Assert.True(tree.IndexOf(ModelView.ViewName) < tree.IndexOf("The view's bar"), "The tree's order: " + string.Join(" → ", tree));

        // Sketch mode: its tools, then the view, then the bar.
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle(window, view);
        order = await TabOrder(window, view);
        Assert.True(order.IndexOf("SketchSelect") >= 0 && order.IndexOf("SketchFinish") < order.IndexOf(ModelView.ViewName) &&
                    order.IndexOf(ModelView.ViewName) < order.IndexOf("ProblemsCount"), "Tab's order in sketch mode: " + string.Join(" → ", order));
        view.Store.Dispatch(SketchCommands.Exit);

        // Choosing: Done and Cancel, then the view, then the bar.
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(window, view);
        Assert.NotNull(view.Store.State.Choosing);
        order = await TabOrder(window, view);
        Assert.True(order.IndexOf("ChoosingDone") >= 0 && order.IndexOf("ChoosingCancel") < order.IndexOf(ModelView.ViewName) &&
                    order.IndexOf(ModelView.ViewName) < order.IndexOf("ProblemsCount"), "Tab's order while choosing: " + string.Join(" → ", order));
        window.Close();
    }
}
