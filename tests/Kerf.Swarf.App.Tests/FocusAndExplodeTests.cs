using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Focus and exploded views (docs/picking-and-seeing.md, parts 2 and 3): one shape of a list or group solid and
/// picked on, the others ghosted round it, until Q, Esc or Show all shows them all again; and the shapes shown drawn
/// apart, only in the view.</summary>
public sealed class FocusAndExplodeTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double size) =>
        Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static async Task<AppState> Evaluated(Graph graph, NodeId select)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }

    [Fact]
    public async Task Focused_a_shape_shows_with_the_others_of_its_list_to_ghost()
    {
        var (a, b, c) = (Box("a", 10), Box("b", 12), Box("c", 14));
        var list = List("parts", a, b, c);
        var s = await Evaluated(Graph.Of(list), b.Id);

        Assert.Empty(Assert.IsType<Shown>(Shown.For(s)).Others); // not focused: b alone
        Assert.Equal(list.Id, Shown.FocusAmong(s, b.Id));

        var shown = Assert.IsType<Shown>(Shown.For(Commands.Focus(s, list.Id)));
        Assert.Equal(b.Id, shown.Node); // b is the one picked on
        Assert.False(shown.IsWhole);
        Assert.Equal([a.Id, c.Id], shown.Others.Select(o => o.Node!.Value));
        Assert.Equal(list.Id, shown.FocusedAmong);
    }

    [Fact]
    public async Task A_group_in_a_list_is_focused_on_by_its_shape_and_the_nearest_list_is_what_its_among()
    {
        var pin = Box("pin", 4);
        var inner = Group("peg", Box("head", 8), pin); // the group's shape: its last, the pin
        var list = List("parts", Box("plate", 30), inner);
        var s = await Evaluated(Graph.Of(list), inner.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(pin.Id, shown.Node);
        Assert.Equal(list.Id, Shown.FocusAmong(s, pin.Id)); // the peg group shows one shape, so nothing to ghost there

        var focused = Assert.IsType<Shown>(Shown.For(Commands.Focus(s, list.Id)));
        Assert.Equal("plate", s.Graph[Assert.Single(focused.Others).Node!.Value].Name);
    }

    [Fact]
    public async Task A_shape_on_its_own_has_nothing_to_focus_among()
    {
        var box = Box("box", 10);
        var s = await Evaluated(Graph.Of(box, Box("other", 12)), box.Id);
        Assert.Null(Shown.FocusAmong(s, box.Id)); // shown alone, never together with the other
    }

    [Fact]
    public async Task Focus_stays_while_the_selection_is_inside_and_leaving_selects_the_list_again()
    {
        var (a, b) = (Box("a", 10), Box("b", 12));
        var list = List("parts", a, b);
        var after = Box("after", 5);
        var s = Commands.Focus(await Evaluated(Graph.Of(list, after), a.Id), list.Id);

        var moved = Commands.Select(s, b.Id);
        Assert.Equal(list.Id, moved.View.Focus); // another of its shapes: still focused, on that one
        Assert.Equal([a.Id], Shown.For(moved)!.Others.Select(o => o.Node!.Value));

        Assert.Null(Commands.Select(s, after.Id).View.Focus); // outside: it ends

        var left = Commands.Unfocus(s);
        Assert.Null(left.View.Focus);
        Assert.Equal(list.Id, left.Selected); // all of them shown again, solid

        var shownAll = Commands.ShowAll(s);
        Assert.Null(shownAll.View.Focus);
        Assert.Equal(list.Id, shownAll.Selected);
    }

    // ----- In the app (headless)

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    [AvaloniaFact]
    public async Task Q_over_a_shape_of_a_list_focuses_on_it_the_rest_ghosted_and_Q_again_shows_them_all()
    {
        var (_, view) = Open();
        var (small, big) = (Box("small", 10), Box("big", 40)); // both at the origin: the big one round the small one
        var list = List("parts", small, big);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(list), "parts.swarf") with { Selected = list.Id });
        await Settle(view);
        var session = view.Model.Session;
        Assert.Equal(2, session.Scene.Items.Count);
        Assert.Empty(session.Ghosts);

        Assert.NotNull(view.Model.Focus()); // nothing under the cursor: it says what to do, and does nothing
        Assert.Null(view.Store.State.View.Focus);

        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        session.PointerMove(400, 300); // the middle: the big box's near face
        Assert.Equal(big.Id.Value, session.Hover.Top?.Element.Item);
        Assert.Null(view.Model.Focus());
        await Settle(view);

        Assert.Equal(big.Id, view.Store.State.Selected);
        Assert.Equal(list.Id, view.Store.State.View.Focus);
        Assert.Equal(2, session.Scene.Items.Count); // the small one still there, ghosted in grey
        var (ghost, look) = Assert.Single(session.Ghosts);
        var grey = look.Tint;
        Assert.Equal(small.Id.Value, ghost);
        Assert.True(MathF.Abs(grey.X - grey.Y) < 0.05f && MathF.Abs(grey.Y - grey.Z) < 0.05f);
        Assert.True(Find<Button>(view, "ShowAll").IsVisible);
        Assert.Contains("Focused among the 2 shapes", Find<TextBlock>(view, "ViewStatus").Text);

        // Picking is on the focused shape, as it is on any one node's.
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(big.Id.Value, ElementKind.Face, 0) }));
        await Settle(view);
        Assert.Single(view.Store.State.Picked);

        Assert.Null(view.Model.Focus()); // Q again
        await Settle(view);
        Assert.Null(view.Store.State.View.Focus);
        Assert.Equal(list.Id, view.Store.State.Selected);
        Assert.Empty(session.Ghosts);
        Assert.False(Find<Button>(view, "ShowAll").IsVisible);
    }

    [AvaloniaFact]
    public async Task The_explode_slider_draws_a_lists_shapes_apart_picked_where_drawn_and_kept_while_inside_it()
    {
        var (_, view) = Open();
        var (small, big) = (Box("small", 10), Box("big", 20)); // both at the origin
        var list = List("parts", small, big);
        var after = Box("after", 5);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(list, after), "parts.swarf") with { Selected = list.Id });
        await Settle(view);
        var session = view.Model.Session;
        var slider = Find<Slider>(view, "Explode");
        Assert.True(slider.IsEffectivelyVisible);
        Assert.False(session.Scene.Moved);

        slider.Value = 1;
        await Settle(view);
        Assert.Equal((list.Id, 1f), view.Store.State.View.Exploded);
        Assert.True(session.Scene.Moved);
        var moved = session.Scene.OffsetOf(small.Id.Value);
        Assert.True(moved.Length() > 10);
        Assert.Contains("Exploded", Find<TextBlock>(view, "ViewStatus").Text);

        // Hovering finds the small box where it's drawn, as its own face.
        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        var at = session.Camera.Project(moved, 800, 600)!.Value; // the small box's middle, moved
        session.PointerMove(at.X, at.Y);
        Assert.Equal(small.Id.Value, session.Hover.Top?.Element.Item);

        // Focused on one, still exploded: the other ghosted where it's drawn.
        view.Store.Dispatch(s => Commands.Focus(Commands.Select(s, small.Id), list.Id));
        await Settle(view);
        Assert.Equal(1f, view.Store.State.View.Exploded?.Amount);
        Assert.Equal(moved, session.Scene.OffsetOf(small.Id.Value));
        Assert.True(slider.IsEffectivelyVisible);

        // Exporting writes the model as it is, not exploded.
        var shown = Shown.For(view.Store.State)!;
        Assert.Same(Shown.ShapeOf(view.Store.State.ResultOf(small.Id)), shown.Shape); // the node's own shape, unmoved

        view.Store.Dispatch(s => Commands.Select(s, after.Id)); // outside the list: back together
        await Settle(view);
        Assert.Null(view.Store.State.View.Exploded);
        Assert.False(session.Scene.Moved);
        Assert.False(slider.IsEffectivelyVisible); // one shape shown: nothing to explode
    }

    [AvaloniaFact]
    public async Task Focus_on_a_shape_with_nothing_else_shown_says_theres_nothing_to_ghost()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync();
        await Settle(view);

        var problem = view.Model.Focus();
        Assert.Contains("nothing to ghost", problem);
        Assert.Null(view.Store.State.View.Focus);
    }
}
