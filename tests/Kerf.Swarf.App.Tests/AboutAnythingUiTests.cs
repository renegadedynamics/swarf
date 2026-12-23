using Avalonia.Controls;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Patterns and mirrors about the model in the app (22 November 2026): what a selected Mirror or pattern is about drawn
/// in the view (its plane a sheet, its axis a rod, its path a tube), ghosted as a Boolean's tool is and hidden with it;
/// and a picked flat face mirrored about in one step.
/// </summary>
public sealed class AboutAnythingUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);

    private static async Task<AppState> Evaluated(Graph graph, NodeId selected)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = selected }, graph, results, evaluating: false);
    }

    [Fact]
    public async Task A_mirrors_plane_is_a_thin_sheet_where_the_plane_is_and_a_rings_axis_a_rod_along_it()
    {
        // A 10 mm cube from z = 0 to 10 mirrored about XY + 12 (it lands from 14 to 24): the sheet is at z = 12, thin.
        var cube = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var plane = new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(12))));
        var mirror = N("op.mirror", ("shape", Ref(cube)), ("plane", plane));
        var sheet = Guides.For(await Evaluated(Graph.Of(cube, mirror), mirror.Id), mirror.Id)!.Shape.Bounds().Value;
        Assert.InRange((sheet.Minimum.Z + sheet.Maximum.Z) / 2, 12 - 1e-6, 12 + 1e-6);
        Assert.True(sheet.Maximum.Z - sheet.Minimum.Z < 0.1, "a sheet, thin");
        Assert.True(sheet.Maximum.X - sheet.Minimum.X > 10 - 1e-6, "across the result");

        // Six pins about Z through (30, 0): the rod's middle on x = 30, y = 0, upright.
        var pin = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
        var at = N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(40, 0, 0)));
        var axis = new Call("axis.through", 1, Node.Args(("axis", new Literal(AxisValue.Named("Z")!)), ("point", Literals.Vector(30, 0, 0))));
        var ring = N("op.pattern-circle", ("shape", Ref(at)), ("count", new Literal(new NumberValue(6, Dimension.None))), ("axis", axis));
        var rod = Guides.For(await Evaluated(Graph.Of(pin, at, ring), ring.Id), ring.Id)!.Shape.Bounds().Value;
        Assert.InRange((rod.Minimum.X + rod.Maximum.X) / 2, 30 - 1e-6, 30 + 1e-6);
        Assert.InRange((rod.Minimum.Y + rod.Maximum.Y) / 2, -1e-6, 1e-6);
        Assert.True(rod.Maximum.Z - rod.Minimum.Z > rod.Maximum.X - rod.Minimum.X, "upright");
    }

    [Fact]
    public async Task A_path_patterns_path_is_a_tube_along_it_and_a_failed_node_draws_nothing()
    {
        var path = Core.Sketching.SketchNodes.Create("line a (0, 0) (40, 0)\nfix a");
        var pin = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
        var row = N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", new Literal(new NumberValue(3, Dimension.None))));
        var tube = Guides.For(await Evaluated(Graph.Of(path, pin, row), row.Id), row.Id)!.Shape.Bounds().Value;
        Assert.InRange(tube.Minimum.X, -1e-3, 1e-3);
        Assert.InRange(tube.Maximum.X, 40 - 1e-3, 40 + 1e-3);

        // Too short for the copies: the node's error, and no guide drawn as though it had worked.
        var refused = N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", new Literal(new NumberValue(9, Dimension.None))),
            ("spacing-is", new Literal(new ChoiceValue("between"))), ("spacing", Mm(10)));
        var s = await Evaluated(Graph.Of(path, pin, refused), refused.Id);
        Assert.IsType<ErrorValue>(s.ResultOf(refused.Id));
        Assert.Null(Guides.For(s, refused.Id));
    }

    [Fact]
    public async Task Mirror_about_a_picked_face_mirrors_the_solid_about_it_joined_in_one_step()
    {
        // A 10 mm half from x = 0 to 10; its right face picked: a Mirror of it, joined, 0 to 20, one undo step.
        var half = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var placed = N("op.move", ("shape", Ref(half)), ("by", Literals.Vector(5, 0, 0)));
        var s = await Evaluated(Graph.Of(half, placed), placed.Id);
        var made = Commands.MirrorAbout(s, Registry.Default, SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), null, placed.Id);
        var mirror = made.Graph.Nodes[^1];
        Assert.Equal("op.mirror", mirror.Operation);
        Assert.IsType<Selector>(mirror.Arguments["plane"]);
        var results = await new Evaluator().Evaluate(made.Graph, TestContext.Current.CancellationToken);
        var whole = Assert.IsType<PartValue>(results[mirror.Id]).Part;
        Assert.InRange(whole.Volume, 2000 - 1e-6, 2000 + 1e-6);
        Assert.InRange(whole.Shape.Bounds().Value.Maximum.X, 20 - 1e-6, 20 + 1e-6);
        Assert.Equal(s.Graph, Commands.Undo(made).Graph);
    }

    [Fact]
    public async Task Plane_between_two_picked_faces_is_one_step_and_undoes_whole()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)));
        var s = await Evaluated(Graph.Of(plate), plate.Id);
        var made = Commands.AddForSelection(s, Registry.Default, "plane.between", Selects.Faces, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null, plate.Id);
        var between = made.Graph.Nodes[^1];
        Assert.Equal("plane.between", between.Operation);
        var results = await new Evaluator().Evaluate(made.Graph, TestContext.Current.CancellationToken);
        Assert.InRange(Assert.IsType<PlaneValue>(results[between.Id]).Plane.Origin.Z, 3 - 1e-6, 3 + 1e-6);
        Assert.Equal(s.Graph, Commands.Undo(made).Graph);
    }

    [Fact]
    public async Task The_guides_arrow_shows_the_way_a_row_runs_and_where_a_path_starts()
    {
        // A row along X, 10 apart: the rod's arrow at its +X end; −10 apart, at its −X end. A path drawn from (40, 0) back
        // to (0, 0): its arrow at (40, 0), where the copies start.
        foreach (var (spacing, tipAtPlusX) in new[] { (10.0, true), (-10.0, false) })
        {
            var pin = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
            var row = N("op.pattern-line", ("shape", Ref(pin)), ("count", new Literal(new NumberValue(3, Dimension.None))), ("spacing", Mm(spacing)));
            var guide = Guides.For(await Evaluated(Graph.Of(pin, row), row.Id), row.Id)!;
            var solids = guide.Solids().OrderBy(x => x.Volume).ToList();
            Assert.Equal(2, solids.Count);
            var cone = solids[0].Bounds().Value; // the arrow is the smaller
            var rod = solids[1].Bounds().Value;
            Assert.True(tipAtPlusX ? cone.Maximum.X > rod.Maximum.X - (rod.Maximum.X - rod.Minimum.X) / 4 : cone.Minimum.X < rod.Minimum.X + (rod.Maximum.X - rod.Minimum.X) / 4, "the arrow at the head");
        }

        var path = Core.Sketching.SketchNodes.Create("line a (40, 0) (0, 0)\nfix a");
        var peg = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
        var along = N("op.pattern-path", ("shape", Ref(peg)), ("path", Ref(path)), ("count", new Literal(new NumberValue(3, Dimension.None))));
        var tube = Guides.For(await Evaluated(Graph.Of(path, peg, along), along.Id), along.Id)!;
        var arrow = tube.Solids().OrderBy(x => x.Volume).First().Bounds().Value;
        Assert.True(arrow.Minimum.X > 35, "the arrow at the path's start, (40, 0)");
    }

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

    [AvaloniaFact]
    public async Task A_selected_mirror_shows_its_plane_ghosted_and_the_operands_toggle_hides_it()
    {
        var (_, view) = Open();
        var cube = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var mirror = N("op.mirror", ("shape", Ref(cube)), ("plane", new Literal(PlaneValue.Named("YZ")!)), ("result", new Literal(new ChoiceValue("join"))),
            ("target", Ref(cube)));
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(cube, mirror), "about.swarf"));
        view.Store.Dispatch(s => Commands.Select(s, mirror.Id));
        await Settle(view);

        var session = view.Model.Session;
        Assert.Contains($"{mirror.Id.Value}/guide", session.Scene.Items.Select(i => i.Id));
        Assert.Contains($"{mirror.Id.Value}/guide", session.Ghosts.Keys);

        view.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Name == "Operands").IsChecked = false;
        await Settle(view);
        Assert.DoesNotContain($"{mirror.Id.Value}/guide", session.Scene.Items.Select(i => i.Id));
    }
}
