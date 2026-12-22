using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The rest of the model behind the selected node, and the bodies' bar, in the app (headless): ghosted, never
/// picked, turned off and on by Model and G; each body its own colour, hidden by its eye and shown again by A.</summary>
public sealed class ModelBehindUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.Measures.Idle.IsCompleted);
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    [AvaloniaFact]
    public async Task A_step_in_the_middle_has_the_model_ghosted_behind_it_which_isnt_picked_and_G_hides()
    {
        var (_, view) = Open();
        // A small block, and the model it leads to: the block moved up onto a big plate, joined.
        var block = Box("block", 10);
        var plate = Box("plate", 60);
        var up = N("op.move", ("shape", new NodeReference(block.Id)), ("by", Literals.Vector(0, 0, 60))).WithName("raised");
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(up.Id))).WithName("model");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, plate, up, end), "model.swarf") with { Selected = block.Id });
        await Settle(view);
        var session = view.Model.Session;

        var ghost = end.Id.Value + Shown.ContextSuffix;
        Assert.Equal([block.Id.Value, ghost], session.Scene.Items.Select(i => i.Id));
        Assert.True(session.Ghosts.ContainsKey(ghost));
        Assert.False(session.Ghosts.ContainsKey(block.Id.Value)); // the step itself solid
        Assert.Contains("the rest of the model (model) ghosted behind it", Find<TextBlock>(view, "ViewStatus").Text);
        Assert.True(Find<Avalonia.Controls.Primitives.ToggleButton>(view, "ModelBehind").IsChecked);

        // The plate is only the ghost's: a point on it picks nothing, and the block, solid, is picked.
        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        var onPlate = session.Camera.Project(new Vector3(25, 25, 60), 800, 600)!.Value;
        Assert.Null(session.PickAt(onPlate.X, onPlate.Y, ElementKinds.All).Top);
        var onBlock = session.Camera.Project(new Vector3(5, 5, 10), 800, 600)!.Value;
        Assert.Equal(block.Id.Value, session.PickAt(onBlock.X, onBlock.Y, ElementKinds.All).Top?.Element.Item);

        // What's measured is the step: its size, never the model's.
        Assert.Same(Shown.ShapeOf(view.Store.State.ResultOf(block.Id)), Shown.For(view.Store.State)!.Shape);

        // G, as Model in the bar: gone, then back.
        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.False(view.Store.State.View.ModelBehind);
        Assert.Equal([block.Id.Value], session.Scene.Items.Select(i => i.Id));
        Assert.Empty(session.Ghosts);
        Assert.False(Find<Avalonia.Controls.Primitives.ToggleButton>(view, "ModelBehind").IsChecked);
        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.Contains(ghost, session.Scene.Items.Select(i => i.Id));

        // The model's result selected: the view as it always was, its own shape and (a join) its tool, no rest of the
        // model, no bar of bodies.
        view.Store.Dispatch(s => Commands.Select(s, end.Id));
        await Settle(view);
        Assert.Equal([end.Id.Value, end.Id.Value + "/tool"], session.Scene.Items.Select(i => i.Id));
        Assert.Equal([end.Id.Value + "/tool"], session.Ghosts.Keys);
        Assert.Empty(session.Bodies);
        Assert.False(Find<Border>(view, "BodiesPanel").IsVisible);
    }

    [AvaloniaFact]
    public async Task Each_body_has_its_colour_and_an_eye_that_hides_it_in_the_view_only()
    {
        var (_, view) = Open();
        var left = Box("left", 10);
        var right = Box("right", 10);
        var moved = N("op.move", ("shape", new NodeReference(right.Id)), ("by", Literals.Vector(40, 0, 0)));
        var pair = N("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(left, right, moved, pair), "pair.swarf") with { Selected = pair.Id });
        await Settle(view);
        var session = view.Model.Session;

        Assert.True(Find<Border>(view, "BodiesPanel").IsVisible);
        var bodies = Assert.Single(session.Bodies);
        Assert.Equal(pair.Id.Value, bodies.Key);
        Assert.Equal([0, 1], bodies.Value.Colours);
        Assert.Empty(bodies.Value.Hidden);
        var graph = view.Store.State.Graph;

        Find<Button>(view, $"Body.{pair.Id.Value}.1").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal([1], session.Bodies[pair.Id.Value].Hidden);
        Assert.Same(graph, view.Store.State.Graph); // the view's alone: no edit, nothing to undo or save
        Assert.False(view.Store.State.Dirty);
        Assert.Contains("1 body hidden in the view", Find<TextBlock>(view, "ViewStatus").Text);
        Assert.True(Find<Button>(view, "ShowAll").IsVisible);

        view.Store.Dispatch(Commands.ShowAll); // A
        await Settle(view);
        Assert.Empty(session.Bodies[pair.Id.Value].Hidden);
    }

    [AvaloniaFact]
    public async Task The_guides_picture_shows_the_bracket_ghosted_round_its_boss()
    {
        var (_, view) = Open();
        var run = DocScenes.Run(view, "view-model-behind");
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (!run.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The scene didn't finish.");
        }

        Assert.Null(await run); // the scene's own failure, if it failed, rather than what is then missing
        await Settle(view);
        var s = view.Store.State;
        Assert.Equal("boss", s.SelectedNode?.Name);
        var end = s.Graph.Nodes[^1];
        Assert.Equal("bracket", end.Name);
        Assert.Contains(end.Id.Value + Shown.ContextSuffix, view.Model.Session.Ghosts.Keys);
    }

    private static (Node Left, Node Right, Node Moved, Node Pair) Pair()
    {
        var left = Box("left", 10);
        var right = Box("right", 10);
        var moved = N("op.move", ("shape", new NodeReference(right.Id)), ("by", Literals.Vector(40, 0, 0)));
        var pair = N("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        return (left, right, moved, pair);
    }

    [AvaloniaFact]
    public async Task A_hidden_body_says_what_it_still_counts_for_hides_its_pins_and_show_all_goes_with_it()
    {
        var (_, view) = Open();
        var (left, right, moved, pair) = Pair();
        var list = N(Core.Operations.Flow.List).WithName("parts").WithBlocks(Block.Of("items", Box("lone", 5)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(left, right, moved, pair, list), "pair.swarf") with { Selected = pair.Id });
        await Settle(view);
        var session = view.Model.Session;
        var bodies = view.Model.BodiesShown;
        var rightBody = bodies.Bodies.Single(b => b.Print.Centre.X > 20);

        // A measurement pinned on the right box's face.
        var map = BodyMap.Of(Shown.ShapeOf(view.Store.State.ResultOf(pair.Id))!);
        // Two faces of the right box, its top and bottom, so the measurement is a distance drawn between them.
        var rightFaces = Enumerable.Range(0, map.Faces.Length).Where(f => map.Faces[f] == rightBody.Index).ToList();
        var item = session.Scene.Find(pair.Id.Value)!;
        var top = rightFaces.MaxBy(f => item.BoundsOf(ElementKind.Face, f).Min.Z);
        var bottom = rightFaces.MinBy(f => item.BoundsOf(ElementKind.Face, f).Max.Z);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(pair.Id.Value, ElementKind.Face, top), new(pair.Id.Value, ElementKind.Face, bottom) }));
        await Settle(view);
        await Settle(view);
        Assert.Null(view.Model.PinMeasurement());
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef>()));
        await Settle(view);
        Assert.NotEmpty(session.Measures);

        view.Store.Dispatch(s => Bodies.Show(s, rightBody, shown: false));
        await Settle(view);
        Assert.Empty(session.Measures); // the pin hidden with its body
        var note = Find<TextBlock>(view, "BodiesNote");
        Assert.True(note.IsVisible);
        Assert.Equal(ModelView.HiddenStillCounts, note.Text);
        var status = Find<TextBlock>(view, "ViewStatus").Text!;
        Assert.Contains("still part of the model: measured in its size and checked against the bed, left out of an export", status);
        Assert.Contains("1 pinned measurement hidden with its body", status);
        Assert.True(Find<Button>(view, "ShowAll").IsVisible);

        // Another node selected: nothing drawn is hidden, so Show all isn't offered, and what was hidden is let go of.
        view.Store.Dispatch(s => Commands.Select(s, list.Id));
        await Settle(view);
        Assert.False(Find<Button>(view, "ShowAll").IsVisible);
        Assert.Empty(view.Store.State.View.HiddenBodies);
    }

    [AvaloniaFact]
    public async Task The_view_keeps_its_size_as_the_list_of_bodies_comes_and_goes()
    {
        var (_, view) = Open();
        var (a, b) = (Box("a", 10), N("op.move", ("shape", new NodeReference(Box("b", 10).Id)), ("by", Literals.Vector(30, 0, 0))));
        var bBox = Box("b", 10) with { Id = ((NodeReference)b.Arguments["shape"]).Node };
        var list = N(Core.Operations.Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, bBox, b));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(list), "parts.swarf") with { Selected = list.Id });
        await Settle(view);
        Assert.True(view.Model.BodiesShown.Several);
        Assert.True(Find<Border>(view, "BodiesPanel").IsVisible);
        // The view and the status line under it together: the line's own sentence may take two lines or one (it always
        // could, as what it says changes); the list of bodies takes nothing from either.
        var bar = Find<StatusBarPanel>(view, "ViewBar");
        var size = view.Model.ViewerControl.Bounds.Size;
        var together = size.Height + bar.Bounds.Height;

        view.Store.Dispatch(s => Commands.Select(s, a.Id)); // one of its shapes: one body, no list
        await Settle(view);
        Assert.False(Find<Border>(view, "BodiesPanel").IsVisible);
        Assert.Equal(size.Width, view.Model.ViewerControl.Bounds.Width);
        Assert.Equal(together, view.Model.ViewerControl.Bounds.Height + bar.Bounds.Height, 3);
    }

    // From Kerf 0.10.0-offline.22 (its decisions 5201 to 5203) a part none of whose faces meshes fails, where it gave an
    // empty mesh: one such shape drawn beside the one shown (here the join's tool, ghosted) is left out, and said, never
    // taking the view with it; what was thrown is said as whose it is (C10), in the line's tip.
    [AvaloniaTheory]
    [InlineData("refusal", "Kerf: ")]
    [InlineData("bug", "Kerf met a fault of its own meshing it, a bug in Kerf, not a problem with the model; please report it (kerf.engine-fault).")]
    [InlineData("cant-tell", "A fault in Swarf or in Kerf (Swarf can't tell which here), not in the model; please report it: NullReferenceException")]
    [InlineData("swarf", "A fault in Swarf's own code, not in Kerf or the model; please report it: InvalidOperationException")]
    public async Task A_shape_drawn_beside_the_one_shown_that_cant_be_meshed_is_left_out_and_said_as_whose_it_is(string kind, string tip)
    {
        var (_, view) = Open();
        var block = Box("block", 10);
        var plate = Box("plate", 60);
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(block.Id))).WithName("model");
        Action thrower = kind switch
        {
            // Kerf's refusal it marks (a direction of no length); a bug in Kerf it marks (a colour out of range); a bug it
            // doesn't mark, where this build can't read the frames that would say whose (as the web app compiled ahead of
            // time); Swarf's own.
            "refusal" => () => _ = new Kerf.Geometry.Direction3D(0, 0, 0),
            // A bug in Kerf by its own mark: a failed result holding kerf.engine-fault, read (Kerf 0.12, its decision 3370, says
            // Whose.Bug of it). A colour out of range was one before 0.12, and is now the caller's (its decision 3368).
            "bug" => () => _ = Kerf.Result<int>.Failure(Kerf.Diagnostic.Error(Kerf.DiagnosticCode.EngineFault, "A planted fault.")).Value,
            "cant-tell" => Kerf.Testing.Inside.Thrower.Null,
            _ => () => throw new InvalidOperationException("Swarf's own."),
        };
        ModelView.BesideThrows = shape => view.Store.State.ResultOf(block.Id) is PartValue p && ReferenceEquals(p.Part, shape) ? thrower : null;
        using var frames = kind == "cant-tell" ? Core.KerfFaults.DroppingFrames() : null;
        try
        {
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, plate, end), "model.swarf") with { Selected = end.Id });
            await Settle(view);
            Assert.Contains(end.Id.Value, view.Model.Session.Scene.Items.Select(i => i.Id)); // the join, shown
            Assert.Null(view.Model.LoadFailure);
            var status = Find<TextBlock>(view, "ViewStatus");
            Assert.Contains("A shape drawn with it " + ModelView.BesideMeshFailed, status.Text);
            // Kerf's words, and whose it is, in the tip, never on the line.
            Assert.DoesNotContain("Kerf:", status.Text);
            var said = ToolTip.GetTip(status) as string ?? "";
            Assert.Contains(tip, said, StringComparison.Ordinal);
            if (kind != "bug")
            {
                Assert.DoesNotContain("kerf.engine-fault", said, StringComparison.Ordinal);
            }
        }
        finally
        {
            ModelView.BesideThrows = null;
        }
    }

    [AvaloniaFact]
    public async Task A_model_that_cant_be_meshed_leaves_the_step_shown_says_so_and_is_tried_afresh_when_it_changes()
    {
        var (_, view) = Open();
        var block = Box("block", 10);
        var plate = Box("plate", 60);
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(block.Id))).WithName("model");
        var failing = true;
        ModelView.FailMeshing = shape => failing && view.Store.State.Graph.Find(end.Id) is not null &&
                                         view.Store.State.ResultOf(end.Id) is PartValue p && ReferenceEquals(p.Part, shape);
        try
        {
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(block, plate, end), "model.swarf") with { Selected = block.Id });
            await Settle(view);
            var session = view.Model.Session;
            Assert.Equal([block.Id.Value], session.Scene.Items.Select(i => i.Id)); // the step, shown
            Assert.Null(view.Model.LoadFailure); // never blamed for the model
            var status = Find<TextBlock>(view, "ViewStatus");
            Assert.Contains(ModelView.ContextMeshFailed, status.Text);
            // No exception's words on the line a maker reads: Kerf's are in its tip.
            Assert.DoesNotContain("as a test asked", status.Text);
            Assert.Equal("Kerf: meshing failed, as a test asked", ToolTip.GetTip(status));

            failing = false;
            view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(plate with { Arguments = Node.Args(("length", Mm(61)), ("width", Mm(60)), ("height", Mm(60))) })));
            await Settle(view);
            Assert.Contains(end.Id.Value + Shown.ContextSuffix, session.Scene.Items.Select(i => i.Id));
            Assert.DoesNotContain("couldn't be drawn", Find<TextBlock>(view, "ViewStatus").Text);
        }
        finally
        {
            ModelView.FailMeshing = null;
        }
    }
}
