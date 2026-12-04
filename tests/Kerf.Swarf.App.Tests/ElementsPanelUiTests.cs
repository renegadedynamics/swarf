using System.Diagnostics;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The list of faces, edges and vertices (pick by keys, piece C; C15, C26), by real key presses: Shift+K opens it under
/// the view with the focus in it, each row in measured words, the row with the focus the view's hover; Enter picks alone
/// and Space adds, through the view's one pick handler, as a click and a Shift+click do (choosing a selector's edges
/// included); Right opens a face's edges and an edge's faces; Esc closes it, the focus back on the view. To a screen reader
/// a list of named rows whose selection is the row with the focus. Rows are made only as scrolled to: a model of thousands
/// of faces makes a screenful.
/// </summary>
public sealed class ElementsPanelUiTests(ITestOutputHelper output)
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(120);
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

    private static async Task<(Window Window, MainView View, Node Plate)> Plate()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(plate), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        FocusView(view);
        await Settle(view);
        return (window, view, plate);
    }

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static IInputElement? Focused(MainView view) => TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement();

    private static PhysicalKey Physical(Key key) => key switch
    {
        Key.Left => PhysicalKey.ArrowLeft, Key.Right => PhysicalKey.ArrowRight, Key.Up => PhysicalKey.ArrowUp, Key.Down => PhysicalKey.ArrowDown,
        Key.Enter => PhysicalKey.Enter, Key.Escape => PhysicalKey.Escape, Key.Space => PhysicalKey.Space, Key.Home => PhysicalKey.Home, Key.End => PhysicalKey.End,
        >= Key.A and <= Key.Z => PhysicalKey.A + (key - Key.A),
        _ => PhysicalKey.None,
    };

    private static async Task Press(Window window, MainView view, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var symbol = key is >= Key.A and <= Key.Z ? ((char)((modifiers.HasFlag(RawInputModifiers.Shift) ? 'A' : 'a') + (key - Key.A))).ToString() : key == Key.Space ? " " : null;
        window.KeyPress(key, modifiers, Physical(key), symbol);
        window.KeyRelease(key, modifiers, Physical(key), symbol);
        await Settle(view);
    }

    private static ElementsPanel Panel(MainView view) => view.Model.Elements;

    private static ElementsPanel.Entry CurrentEntry(MainView view) => Panel(view).Entries[Panel(view).Current];

    // The list's focus moved by a key until a row is the one wanted; never for ever.
    private static async Task MoveTo(Window window, MainView view, Func<ElementsPanel.Entry, bool> wanted, Key key = Key.Down)
    {
        for (var i = 0; i < 400 && !wanted(CurrentEntry(view)); i++)
        {
            await Press(window, view, key);
        }

        Assert.True(wanted(CurrentEntry(view)), $"Never reached: at {CurrentEntry(view)}, focus on {Focused(view)?.GetType().Name}, rows {Panel(view).Entries.Count}.");
    }

    [AvaloniaFact]
    public async Task Shift_K_opens_the_list_with_its_focus_on_the_first_face_lit_in_the_view_and_Esc_closes_it()
    {
        var (window, view, plate) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var panel = Panel(view);
        Assert.True(panel.IsVisible);
        Assert.Same(panel.List, Focused(view));
        Assert.Equal("view.elements", view.LastKeyCommand);
        var first = CurrentEntry(view);
        Assert.Equal(ElementsPanel.EntryKind.Element, first.Kind);
        Assert.Equal(ElementKind.Face, first.Element!.Value.Kind);
        Assert.Equal(first.Element, view.Model.Session.Hover.Top?.Element);
        // The headings: faces open (6), edges and vertices folded with their counts.
        Assert.Contains(panel.Entries, e => e.Label == "Faces (6)" && e.Open == true);
        Assert.Contains(panel.Entries, e => e.Label == "Edges (12)" && e.Open == false);
        Assert.Contains(panel.Entries, e => e.Label == "Vertices (8)" && e.Open == false);

        await Press(window, view, Key.Down);
        Assert.Equal(panel.Entries[panel.Current].Element, view.Model.Session.Hover.Top?.Element);
        await Press(window, view, Key.Escape);
        Assert.False(panel.IsVisible);
        Assert.True(view.Model.IsSurface(Focused(view)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_picks_the_row_alone_and_Space_adds_or_takes_away_as_a_click_and_a_Shift_click_do()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var first = CurrentEntry(view).Element!.Value;
        await Press(window, view, Key.Enter);
        Assert.Equal([first], view.Store.State.Picked);
        await Press(window, view, Key.Down);
        var second = CurrentEntry(view).Element!.Value;
        await Press(window, view, Key.Space);
        Assert.Equal(new HashSet<ElementRef> { first, second }, view.Store.State.Picked.ToHashSet());
        await Press(window, view, Key.Space); // again: taken away, as a second Shift+click does
        Assert.Equal([first], view.Store.State.Picked);
        await Press(window, view, Key.Enter);
        Assert.Equal([second], view.Store.State.Picked);
        // The picked row says so.
        Assert.Contains("picked", view.GetVisualDescendants().OfType<ListRow>().Single(r => r.Key as string == CurrentEntry(view).Key).GetValue(Avalonia.Automation.AutomationProperties.NameProperty), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Each_row_is_its_element_in_measured_words_and_Right_opens_a_faces_edges()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var rows = view.GetVisualDescendants().OfType<ListRow>().ToList();
        var words = rows.Select(r => Avalonia.Automation.AutomationProperties.GetName(r)).ToList();
        Assert.Contains(words, w => w is not null && w.StartsWith("face ", StringComparison.Ordinal) && w.Contains("flat, 40 mm × 30 mm, facing up", StringComparison.Ordinal));
        Assert.Contains(words, w => w is not null && w.Contains("flat, 30 mm × 20 mm, facing −X", StringComparison.Ordinal));

        // Right: the face's four edges under it, each in words; Left folds them away again.
        var face = CurrentEntry(view);
        var before = Panel(view).Entries.Count;
        await Press(window, view, Key.Right);
        Assert.Equal(before + 4, Panel(view).Entries.Count);
        await Press(window, view, Key.Right); // open already: into it
        Assert.Equal(ElementsPanel.EntryKind.Neighbour, CurrentEntry(view).Kind);
        Assert.Equal(ElementKind.Edge, CurrentEntry(view).Element!.Value.Kind);
        Assert.StartsWith("line, ", Measuring.ElementWords(view.Model.ShapeOfItem(face.Element!.Value.Item)!, ElementKind.Edge, CurrentEntry(view).Element!.Value.Index, Settings.Default),
                          StringComparison.Ordinal);
        await Press(window, view, Key.Left); // to the face it's under
        Assert.Equal(face.Key, CurrentEntry(view).Key);
        await Press(window, view, Key.Left); // folded
        Assert.Equal(before, Panel(view).Entries.Count);

        // A heading opened by Enter: the edges, twelve of them.
        await MoveTo(window, view, e => e.Label == "Edges (12)");

        await Press(window, view, Key.Enter);
        Assert.Equal(12, Panel(view).Entries.Count(e => e.Element?.Kind == ElementKind.Edge && e.Kind == ElementsPanel.EntryKind.Element));
        window.Close();
    }

    [AvaloniaFact]
    public async Task To_a_screen_reader_it_is_a_list_whose_selection_is_the_row_with_the_focus()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var peer = ControlAutomationPeer.CreatePeerForElement(Panel(view).List);
        Assert.Equal(AutomationControlType.List, peer.GetAutomationControlType());
        Assert.Equal("The faces, edges and vertices", peer.GetName());
        var selection = Assert.IsAssignableFrom<ISelectionProvider>(peer).GetSelection();
        var row = Assert.Single(selection);
        Assert.StartsWith("face ", row.GetName(), StringComparison.Ordinal);
        await Press(window, view, Key.Down);
        var next = Assert.Single(((ISelectionProvider)peer).GetSelection());
        Assert.NotEqual(row.GetName(), next.GetName());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Choosing_a_fillets_edges_by_the_list_chooses_as_a_click_on_the_edge_does()
    {
        var (window, view, _) = await Plate();
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle(view);
        Assert.NotNull(view.Store.State.Choosing);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        Assert.True(Panel(view).IsVisible);
        // Choosing edges, only edges can be picked: only edges are listed, open, the focus on the first.
        Assert.DoesNotContain(Panel(view).Entries, e => e.Element is { Kind: not ElementKind.Edge });
        await Press(window, view, Key.Down);
        var edge = CurrentEntry(view).Element!.Value;
        Assert.Equal(ElementKind.Edge, edge.Kind);
        await Press(window, view, Key.Enter);
        Assert.NotNull(view.Store.State.Choosing); // still choosing: the edge chosen, as a click on it would choose it
        Assert.Contains(edge, view.Store.State.Picked);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_box_above_finds_by_kind_of_surface_and_Down_goes_into_the_list()
    {
        var (window, view) = Open();
        var drilled = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20))).WithName("plate");
        await view.OpenExampleAsync(Graph.Of(drilled), "Example");
        view.Store.Dispatch(s => Commands.Select(s, drilled.Id));
        await Settle(view);
        FocusView(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var filter = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ElementsFilter");
        filter.Focus();
        window.KeyTextInput("flat");
        await Settle(view);
        Assert.Contains(Panel(view).Entries, e => e.Label == "Faces (6 of 6)");
        Assert.DoesNotContain(Panel(view).Entries, e => e.Element?.Kind == ElementKind.Edge);
        filter.Text = "line";
        await Settle(view);
        Assert.Contains(Panel(view).Entries, e => e.Label == "Edges (12 of 12)");
        filter.Text = "face 3";
        await Settle(view);
        Assert.Equal(3, Assert.Single(Panel(view).Entries, e => e.Element is not null).Element!.Value.Index);
        await Press(window, view, Key.Down);
        Assert.Same(Panel(view).List, Focused(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_model_of_thousands_of_faces_makes_only_a_screenful_of_rows_and_words()
    {
        // A 4 mm box in a line of 300, apart: 1,800 faces, 3,600 edges and 2,400 vertices, as 300 bodies of one part.
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("cube");
        var row = Node.Create("op.pattern-line", 1, ("shape", new NodeReference(box.Id)), ("count", new Literal(new NumberValue(300, Dimension.None))),
                              ("spacing", Mm(6))).WithName("row");
        await view.OpenExampleAsync(Graph.Of(box, row), "Example");
        view.Store.Dispatch(s => Commands.Select(s, row.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        FocusView(view);
        await Settle(view);

        // Opened, timed for the record (never asserted: a test may not hang on the clock), and the rows made counted, which
        // is what virtualising promises: a screenful, however many there are. A part of several bodies is listed body by
        // body, the first open to start with.
        var watch = Stopwatch.StartNew();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        output.WriteLine($"Shift+K to the list shown, 300 bodies: {watch.ElapsedMilliseconds} ms (with settling)");
        Assert.Equal(300, Panel(view).Entries.Count(e => e.Kind == ElementsPanel.EntryKind.Body));
        Assert.Equal(6, Panel(view).Entries.Count(e => e.Kind == ElementsPanel.EntryKind.Element)); // the first body's faces
        Assert.InRange(Panel(view).RowsMade, 1, 60);
        watch.Restart();
        await Press(window, view, Key.End);
        output.WriteLine($"End, to the last row: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(Panel(view).Entries.Count - 1, Panel(view).Current);
        Assert.InRange(Panel(view).RowsMade, 1, 60);

        // Every face found at once: 1,800 rows listed, still a screenful made.
        var filter = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ElementsFilter");
        watch.Restart();
        filter.Text = "face";
        await Settle(view);
        output.WriteLine($"Every face found, 1,800: {watch.ElapsedMilliseconds} ms; rows listed {Panel(view).Entries.Count}");
        Assert.Equal(1800, Panel(view).Entries.Count(e => e.Kind == ElementsPanel.EntryKind.Element));
        Assert.InRange(Panel(view).RowsMade, 1, 60);
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_nothing_shown_the_list_says_so_and_Esc_still_closes_it()
    {
        var (window, view) = Open();
        FocusView(view);
        await Settle(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        Assert.True(Panel(view).IsVisible);
        Assert.Empty(Panel(view).Entries);
        Assert.Equal(-1, Panel(view).Current);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Nothing shown to pick");
        Panel(view).List.Focus();
        await Press(window, view, Key.Escape);
        Assert.False(Panel(view).IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Another_node_shown_builds_the_list_again_and_a_hidden_body_is_left_out()
    {
        var (window, view) = Open();
        var box = Node.Create("part.box", 1, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("cube");
        var row = Node.Create("op.pattern-line", 1, ("shape", new NodeReference(box.Id)), ("count", new Literal(new NumberValue(3, Dimension.None))),
                              ("spacing", Mm(6))).WithName("row");
        await view.OpenExampleAsync(Graph.Of(box, row), "Example");
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        await Settle(view);
        FocusView(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        Assert.DoesNotContain(Panel(view).Entries, e => e.Kind == ElementsPanel.EntryKind.Body); // one body: no headings for it

        // The pattern shown: three bodies, each a heading.
        view.Store.Dispatch(s => Commands.Select(s, row.Id));
        await Settle(view);
        Assert.Equal(3, Panel(view).Entries.Count(e => e.Kind == ElementsPanel.EntryKind.Body));
        Assert.All(Panel(view).Entries.Where(e => e.Element is not null), e => Assert.Equal(row.Id.Value, e.Element!.Value.Item));

        // The middle body hidden in the view: it can't be picked, so it isn't listed.
        var bodies = Bodies.Of(view.Store.State, Shown.For(view.Store.State));
        view.Store.Dispatch(s => Commands.View(s, v => v with { HiddenBodies = [bodies.Bodies[1].Key] }));
        await Settle(view);
        Assert.Equal(2, Panel(view).Entries.Count(e => e.Kind == ElementsPanel.EntryKind.Body));
        Assert.DoesNotContain(Panel(view).Entries, e => e.Label == bodies.Bodies[1].Name);
        window.Close();
    }

    // ----- The review of piece C

    // Hole here as offered for what's picked, with where the click on the face was if there was one.
    private static PickAction HoleHere(MainView view)
    {
        var picks = PicksPanel.Read(view.Store.State).Picks!;
        return PickActions.For(view.Store, picks, () => PicksPanel.Simplest(view.Store, picks), view.Model.ClickedAt(picks)).Single(a => a.Id == "hole");
    }

    // The top face of what's shown, picked from the list by keys.
    private static async Task<ElementRef> TopFromTheList(Window window, MainView view, string item)
    {
        var scene = view.Model.Session.Scene.Find(item)!;
        var top = new ElementRef(item, ElementKind.Face, Enumerable.Range(0, scene.FaceCount).First(f => scene.BoundsOf(ElementKind.Face, f).Min.Z > scene.Bounds.Max.Z - 1e-4f));
        FocusView(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        await MoveTo(window, view, e => e.Element == top);
        await Press(window, view, Key.Enter);
        Assert.Equal([top], view.Store.State.Picked);
        return top;
    }

    [AvaloniaFact]
    public async Task A_pick_from_the_list_is_no_click_so_Hole_here_uses_only_a_real_click_on_the_one_face_picked()
    {
        var (window, view, plate) = await Plate();
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        int FaceWhere(Func<Bounds, bool> which) => Enumerable.Range(0, item.FaceCount).First(f => which(item.BoundsOf(ElementKind.Face, f)));
        var top = new ElementRef(item.Id, ElementKind.Face, FaceWhere(b => b.Min.Z > item.Bounds.Max.Z - 1e-4f));
        var side = new ElementRef(item.Id, ElementKind.Face, FaceWhere(b => b.Max.X < item.Bounds.Min.X + 1e-4f));

        // A click on the top face, off its middle: where it was is kept, for Hole here.
        var s = view.Model.Session;
        var at = s.Camera.Project(item.BoundsOf(ElementKind.Face, top.Index).Centre + new System.Numerics.Vector3(5, 3, 0), s.Width, s.Height)!.Value;
        s.PointerMove(at.X, at.Y);
        s.PointerDown(at.X, at.Y, Viewer.PointerButton.Left);
        s.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, Viewer.Modifiers.None);
        await Settle(view);
        Assert.EndsWith("where you clicked", HoleHere(view).Label, StringComparison.Ordinal);

        // Another face added from the list and taken away again (Space twice): the top face is the one picked again, and the
        // real click on it still stands.
        FocusView(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        await MoveTo(window, view, e => e.Element == side);
        await Press(window, view, Key.Space);
        Assert.Equal(2, view.Store.State.Picked.Count);
        await Press(window, view, Key.Space);
        Assert.Equal([top], view.Store.State.Picked);
        Assert.EndsWith("where you clicked", HoleHere(view).Label, StringComparison.Ordinal);

        // The side picked alone from the list: no click on it, so Hole here goes to its centre.
        await Press(window, view, Key.Enter);
        Assert.Equal([side], view.Store.State.Picked);
        Assert.Null(view.Model.ClickedAt(PicksPanel.Read(view.Store.State).Picks!));
        Assert.Equal("Hole here, at the face's centre", HoleHere(view).Label);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("holed")]
    [InlineData("L")]
    public async Task On_a_face_whose_centre_isnt_on_it_a_pick_from_the_list_offers_no_hole_where_you_clicked(string shape)
    {
        // A plate with a hole through its middle, or an L (a plate with a quarter cut away): the top face's centre is in the
        // hole, or off the face. A click would say where; a pick from the list can't, so Hole here asks for a click.
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var centred = ("align", (Argument)new Literal(new ChoiceValue(Core.Operations.BuiltIn.Centre)));
        var tool = shape == "holed"
            ? Node.Create("part.cylinder", 1, ("diameter", Mm(16)), ("height", Mm(40)), centred).WithName("tool")
            : Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(15)), ("height", Mm(40)), centred).WithName("tool");
        // The L's quarter: the tool moved onto the plate's +X +Y corner.
        var placed = Node.Create("op.move", 1, ("shape", new NodeReference(tool.Id)), ("by", new Literal(new VectorValue(shape == "holed" ? 0 : 10, shape == "holed" ? 0 : 7.5, 0))))
                         .WithName("placed");
        var cut = Node.Create("op.cut", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(placed.Id))).WithName("cut");
        await view.OpenExampleAsync(Graph.Of(plate, tool, placed, cut), "Example");
        view.Store.Dispatch(st => Commands.Select(st, cut.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        await TopFromTheList(window, view, cut.Id.Value);
        Assert.Null(view.Model.ClickedAt(PicksPanel.Read(view.Store.State).Picks!));
        var hole = HoleHere(view);
        Assert.DoesNotContain("where you clicked", hole.Label, StringComparison.Ordinal);
        if (shape == "holed")
        {
            Assert.Contains("Click the face where the hole goes", hole.Unavailable ?? "", StringComparison.Ordinal);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task Only_what_the_selection_filter_lets_be_picked_is_listed_so_Enter_is_exactly_a_click()
    {
        var (window, view, _) = await Plate();
        view.Store.Dispatch(st => Commands.View(st, v => v with { Filter = ElementKinds.Edges }));
        await Settle(view);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        Assert.DoesNotContain(Panel(view).Entries, e => e.Element is { Kind: not ElementKind.Edge });
        Assert.Contains(Panel(view).Entries, e => e.Label == "Edges (12)" && e.Open == true); // the first kind allowed, open
        Assert.Equal(ElementKind.Edge, CurrentEntry(view).Element!.Value.Kind);
        await Press(window, view, Key.Right); // an edge's neighbours: only edges are picked, so no faces or ends
        Assert.DoesNotContain(Panel(view).Entries, e => e.Element is { Kind: not ElementKind.Edge });

        // The filter changed with the list open: built again.
        view.Store.Dispatch(st => Commands.View(st, v => v with { Filter = ElementKinds.All }));
        await Settle(view);
        Assert.Contains(Panel(view).Entries, e => e.Label?.StartsWith("Faces", StringComparison.Ordinal) == true);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Closed_with_the_keyboard_pointer_out_what_is_under_it_is_the_hover_again()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K);
        var under = view.Model.Session.Hover.Top?.Element;
        Assert.NotNull(under);
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        await Press(window, view, Key.Down);
        await Press(window, view, Key.Escape);
        Assert.Equal(under, view.Model.Session.Hover.Top?.Element);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Each_row_says_its_place_among_its_headings_rows_and_a_peeled_or_cut_away_face_says_so()
    {
        var (window, view, plate) = await Plate();
        var item = view.Model.Session.Scene.Find(plate.Id.Value)!;
        var top = new ElementRef(item.Id, ElementKind.Face, Enumerable.Range(0, item.FaceCount).First(f => item.BoundsOf(ElementKind.Face, f).Min.Z > item.Bounds.Max.Z - 1e-4f));
        view.Model.Session.Peeled = new HashSet<ElementRef> { top };
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        string Name(ElementRef e) => Avalonia.Automation.AutomationProperties.GetName(view.GetVisualDescendants().OfType<ListRow>().Single(r => r.Key as string == $"el:{e}"))!;
        Assert.EndsWith($", {top.Index + 1} of 6", Name(top), StringComparison.Ordinal);
        Assert.Contains(", peeled", Name(top), StringComparison.Ordinal);

        // A section keeping only what's below Z = 0: the top face is wholly cut away, and said so.
        view.Model.Session.Peeled = new HashSet<ElementRef>();
        view.Model.Session.Section = new Viewer.SectionPlane(System.Numerics.Vector3.UnitZ, 0);
        Panel(view).Refresh();
        Assert.Contains(", cut away by the section", Name(top), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Each_move_is_told_to_assistive_technology_as_a_change_of_the_lists_selection()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        var peer = ControlAutomationPeer.CreatePeerForElement(Panel(view).List);
        var told = 0;
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Automation.SelectionPatternIdentifiers.SelectionProperty)
            {
                told++;
            }
        };
        await Press(window, view, Key.Down);
        await Press(window, view, Key.Down);
        Assert.Equal(2, told);
        window.Close();
    }

    [AvaloniaFact]
    public async Task When_the_filter_takes_the_focused_row_away_the_first_kind_allowed_opens_its_first_row_focused_and_why_is_said()
    {
        var (window, view, _) = await Plate();
        await Press(window, view, Key.K, RawInputModifiers.Shift);
        Assert.Equal(ElementKind.Face, CurrentEntry(view).Element!.Value.Kind);
        view.Store.Dispatch(st => Commands.View(st, v => v with { Filter = ElementKinds.Edges }));
        await Settle(view);
        Assert.Equal(ElementKind.Edge, CurrentEntry(view).Element!.Value.Kind);
        Assert.Contains("Only edges can be picked now", view.Model.Note ?? "", StringComparison.Ordinal);
        window.Close();
    }
}
