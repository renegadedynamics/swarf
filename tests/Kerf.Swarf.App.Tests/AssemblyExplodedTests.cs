using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assembly drawn exploded (C35): each part out along the joint that holds it, with what hangs from it; the view's alone, and true to the
/// model in what is measured, picked, dragged and exported meanwhile.</summary>
public sealed class AssemblyExplodedTests
{
    private static readonly Node Plate = Assembled.Box("plate_s", 80, 50, 10), Small = Assembled.Box("small_s", 14, 10, 6);
    private static readonly Node Base = Assembled.Part("base", Plate), One = Assembled.Part("one", Small), Two = Assembled.Part("two", Small), Loose = Assembled.Part("loose", Small, Assembled.At(0, 60, 0));

    private static ElementRef Face(AppState s, Node part, Vector3 way) =>
        new(part.Id.Value, ElementKind.Face, ((PartValue)((PlacedValue)s.ResultOf(part.Id)!).Shape).Part.Faces().Select((f, i) => (N: f.NormalAt(), i)).First(f => f.N.X * way.X + f.N.Y * way.Y + f.N.Z * way.Z > 0.99).i);

    // A joint by two picks, as a maker makes one, with these inputs.
    private static async Task<AppState> Joined(AppState s, string type, (Node Part, Vector3 Way) moves, (Node Part, Vector3 Way) on, params (string, Argument)[] inputs)
    {
        s = Commands.AddJoint(s with { Picked = new PickList([Face(s, moves.Part, moves.Way), Face(s, on.Part, on.Way)]) }, Assembled.Registry, type);
        Assert.Null(s.Refusal);
        var joint = s.Selected!.Value;
        foreach (var (input, argument) in inputs)
        {
            s = Commands.SetArgument(s, joint, input, argument, Assembled.Registry);
        }

        return await Assembled.Evaluated(s.Graph, joint);
    }

    private static Task<AppState> Start(params Node[] parts) => Assembled.Evaluated(Graph.Of(Plate, Small, Assembled.Assembly("box", parts)));

    private static NodeId Box(AppState s) => s.Graph.EveryNode().Single(n => n.Operation == Flow.Assembly).Id;

    private static IReadOnlyDictionary<string, Vector3> Out(AppState s, float amount = 1)
    {
        var how = AssemblyExploded.Of(s, Box(s))!;
        var bodies = Shown.WholeOf(s, Box(s))!.Items.Select(i => SceneItem.FromShape(i.Id, i.Shape.Shape)).ToList();
        return Exploding.Along(bodies, amount, how.Holds, how.Still);
    }

    private static void Way(Vector3 way, Vector3 by) => Assert.True(by.Length() > 1 && Vector3.Distance(way, Vector3.Normalize(by)) < 1e-3f, $"It went {by}, not {way}.");

    [Theory]
    [InlineData("rigid")]
    [InlineData("revolute")]
    [InlineData("slider")]
    [InlineData("cylindrical")]
    [InlineData("planar")]
    [InlineData("ball")]
    public async Task Whatever_its_kind_a_joint_on_a_face_takes_its_part_off_that_face_and_what_hangs_from_it_too(string type)
    {
        var s = await Joined(await Start(Base, One, Two), type, (One, -Vector3.UnitZ), (Base, Vector3.UnitZ));
        s = await Joined(s, type, (Two, -Vector3.UnitX), (One, Vector3.UnitX));
        var by = Out(s);
        Assert.Equal(Vector3.Zero, by[Base.Id.Value]);
        Way(Vector3.UnitZ, by[One.Id.Value]);
        Way(Vector3.UnitX, by[Two.Id.Value] - by[One.Id.Value]);
    }

    [Fact]
    public async Task Parts_on_opposite_sides_go_opposite_ways_and_one_no_joint_holds_goes_straight_away()
    {
        var s = await Joined(await Start(Base, One, Two, Loose), "slider", (One, Vector3.UnitX), (Base, -Vector3.UnitX));
        s = await Joined(s, "slider", (Two, -Vector3.UnitX), (Base, Vector3.UnitX));
        var by = Out(s);
        Way(-Vector3.UnitX, by[One.Id.Value]);
        Way(Vector3.UnitX, by[Two.Id.Value]);
        Assert.True(by[Loose.Id.Value].Y > 5);
    }

    [Fact]
    public async Task Where_the_fixed_part_is_the_one_said_to_move_the_other_goes_the_other_way()
    {
        // The plate moves by the joint's words, but it is fixed, so it is the small part the joint places.
        var s = await Joined(await Start(Base, One), "rigid", (One, -Vector3.UnitZ), (Base, Vector3.UnitZ));
        var joint = s.Graph[s.Selected!.Value];
        s = await Assembled.Evaluated(s.Graph.Replace(joint.WithArgument("move", joint.Arguments["against"]).WithArgument("against", joint.Arguments["move"])), joint.Id);
        Assert.IsType<AssemblyValue>(s.ResultOf(Box(s)));
        Way(Vector3.UnitZ, Out(s)[One.Id.Value]);
    }

    [Fact]
    public async Task A_slide_goes_the_way_its_limits_let_it_open()
    {
        var s = await Joined(await Start(Base, One), "slider", (One, -Vector3.UnitZ), (Base, Vector3.UnitZ), ("along", Assembled.Mm(-2)), ("along-least", Assembled.Mm(-40)), ("along-most", Assembled.Mm(5)));
        Way(-Vector3.UnitZ, Out(s)[One.Id.Value]);
    }

    [Fact]
    public async Task A_turned_assembly_goes_out_along_its_joints_as_they_are_turned()
    {
        var turned = Base with { Arguments = Assembled.Part("base", Plate, ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(90))).Arguments };
        var s = await Joined(await Start(turned, One), "revolute", (One, -Vector3.UnitZ), (turned, Vector3.UnitZ));
        Way(Vector3.UnitX, Out(s)[One.Id.Value]);
    }

    [Fact]
    public async Task With_nothing_grounded_one_still_stays_and_an_assembly_that_fails_is_not_exploded()
    {
        var s = await Start(Base, One, Loose);
        s = await Assembled.Evaluated(s.Graph.Replace(Base with { Suppressed = true }));
        var how = AssemblyExploded.Of(s, Box(s))!;
        Assert.Null(how.Still);
        var by = Out(s);
        Assert.Equal(2, by.Count);
        Assert.Single(by.Values, v => v == Vector3.Zero);

        s = await Assembled.Evaluated(s.Graph.Replace(Base.WithArgument("grounded", Assembled.Grounded.Item2)).Replace(One.WithArgument("grounded", Assembled.Grounded.Item2)));
        Assert.IsType<ErrorValue>(s.ResultOf(Box(s)));
        Assert.Null(AssemblyExploded.Of(s, Box(s)));
    }

    // ----- In the app (headless)

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60 * Machine.Slower);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted || !view.Model.Measures.Idle.IsCompleted);
    }

    private static async Task<(Window, MainView)> Open(Graph graph, NodeId? selected)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(graph, "box.swarf") with { Selected = selected });
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        return (window, view);
    }

    private static T Find<T>(MainView view, string name) where T : Control => view.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static async Task Explode(MainView view)
    {
        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = (Box(s), 1f) }));
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task Exploding_the_hinged_box_changes_nothing_but_the_view()
    {
        var graph = Examples.HingedBox();
        var id = graph.EveryNode().Single(n => n.Operation == Flow.Assembly).Id;
        var (window, view) = await Open(graph, id);
        Assert.True(Find<Slider>(view, "Explode").IsEffectivelyVisible);
        byte[] Stl() => Exports.Write(view.Store.State, ShapeFormat.Stl, id).Data;
        var (code, stl, size, before) = (CSharpExport.Export(view.Store.State.Graph), Stl(), view.Model.Measures.Current!.Readings, view.Store.State);

        Find<Slider>(view, "Explode").Value = 1;
        await Settle(view);
        var names = view.Store.State.Graph[id].Blocks[0].Nodes.Where(n => n.Operation == Flow.Part).ToDictionary(n => n.Name!, n => view.Model.Session.Scene.OffsetOf(n.Id.Value));
        Assert.Equal(Vector3.Zero, names["base"]);
        Assert.All(names.Values, by => Assert.True(Math.Abs(by.Y) < 1e-3 && Math.Abs(by.Z) < 1e-3, $"{by} isn't along the hinge"));
        Assert.True(names["lid"].X < -60 && names["pin 2"].X < names["lid"].X && names["pin 1"].X > 10, string.Join(", ", names)); // each clear of the last

        Assert.Same(before.Graph, view.Store.State.Graph);
        Assert.Equal(before.Edits, view.Store.State.Edits);
        Assert.Equal(code, CSharpExport.Export(view.Store.State.Graph));
        Assert.Equal(stl, Stl());
        Assert.Contains("Exploded", Find<TextBlock>(view, "ViewStatus").Text);
        // The size said is the model's, and says it isn't of what is drawn.
        Assert.Equal(size.SelectMany(r => r.Figures).Select(f => f.Text), view.Model.Measures.Current!.Readings.SelectMany(r => r.Figures).Select(f => f.Text));
        Assert.Contains("measured as modelled, not as drawn", view.Model.Measures.Current!.Note?.ToString());

        // A part is picked where it is drawn.
        var session = view.Model.Session;
        session.FitAll(animate: false);
        var lid = session.Scene.Items.Single(i => i.Id == view.Store.State.Graph.EveryNode().Single(n => n.Name == "lid" && n.Operation == Flow.Part).Id.Value);
        var at = session.Camera.Project(lid.Bounds.Moved(session.Scene.OffsetOf(lid.Id)).Centre, session.Width, session.Height)!.Value;
        session.PointerMove(at.X, at.Y);
        Assert.Equal(lid.Id, session.Hover.Top?.Element.Item);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_joint_selected_is_drawn_together_so_its_handle_is_true_and_the_assembly_is_exploded_again_after()
    {
        var s = await Joined(await Start(Base, One), "slider", (One, -Vector3.UnitZ), (Base, Vector3.UnitZ), ("along", Assembled.Mm(10)));
        var joint = s.Selected!.Value;
        var (window, view) = await Open(s.Graph, Box(s));
        await Explode(view);
        var session = view.Model.Session;
        Assert.True(session.Scene.Moved);

        view.Store.Dispatch(x => Commands.Select(x, joint));
        await Settle(view);
        Assert.False(session.Scene.Moved);
        Assert.False(Find<Slider>(view, "Explode").IsEffectivelyVisible);
        Assert.Contains("drawn together", Find<TextBlock>(view, "ViewStatus").Text);

        // Dragged up: the figure is what the part has moved.
        var grip = Assert.Single(session.Grips);
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        var press = Enumerable.Range(1, 60).Select(k => (tip.X, Y: tip.Y - k)).First(p => session.GripAt(p.X, p.Y) == grip.Id);
        session.PointerDown(press.X, press.Y, PointerButton.Left);
        session.PointerMove(press.X, press.Y - 40, Modifiers.None);
        await Settle(view);
        session.PointerUp(press.X, press.Y - 40, PointerButton.Left, Modifiers.None);
        await Settle(view);
        var along = ((NumberValue)((Literal)view.Store.State.Graph[joint].Arguments["along"]).Value).Number;
        Assert.True(along > 11, $"{along}");
        Assert.Equal(10 + along, ((PlacedValue)view.Store.State.ResultOf(One.Id)!).Place.Frame.Origin.Z, 6); // on the plate, 10 mm thick

        view.Store.Dispatch(x => Commands.Select(x, Box(x)));
        await Settle(view);
        Assert.True(session.Scene.Moved);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_part_focused_on_has_its_handles_where_it_is_drawn_and_a_drag_writes_how_far_it_was_dragged()
    {
        var (window, view) = await Open((await Start(Base, Loose)).Graph, null);
        await Explode(view);
        view.Store.Dispatch(s => Commands.Focus(Commands.Select(s, Loose.Id), Box(s)));
        await Settle(view);
        var session = view.Model.Session;
        var by = session.Scene.OffsetOf(Loose.Id.Value);
        Assert.True(by.Y > 5);
        session.LookAlong(new(0, 0, -1), animate: false);
        var handle = view.Model.NodeHandles.Single(h => h.Id.Contains("offset", StringComparison.Ordinal) && h.Grip.Part == "x");
        var grip = session.Grips.Single(g => g.Id == handle.Id);
        Assert.True(Vector3.Distance(grip.Tip, new Vector3(0, 60, 3) + by) < 0.01f || Vector3.Distance(grip.Tip, new Vector3(0, 60, 0) + by) < 0.01f, $"The handle is at {grip.Tip}, the part {by} from where it is.");

        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        var press = Enumerable.Range(1, 60).Select(k => (X: tip.X + k, tip.Y)).First(p => session.GripAt(p.X, p.Y) == grip.Id);
        var pixel = session.WorldPerPixel(grip.Tip);
        session.PointerDown(press.X, press.Y, PointerButton.Left);
        for (var k = 1; k <= 4; k++)
        {
            session.PointerMove(press.X + 30 * k, press.Y, Modifiers.Alt);
            await Settle(view);
            Assert.Equal(by, session.Scene.OffsetOf(Loose.Id.Value)); // as far out as it was, so the handle stays under the pointer
        }

        session.PointerUp(press.X + 120, press.Y, PointerButton.Left, Modifiers.Alt);
        await Settle(view);
        var x = ((PlacedValue)view.Store.State.ResultOf(Loose.Id)!).Place.Frame.Origin.X;
        Assert.InRange(x, 120 * pixel * 0.95, 120 * pixel * 1.05);
        Assert.NotEqual(by, session.Scene.OffsetOf(Loose.Id.Value)); // let go, its way out is from where it is now
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_joint_frames_mark_goes_with_the_part_it_is_on()
    {
        var s = await Joined(await Start(Base, One), "rigid", (One, -Vector3.UnitZ), (Base, Vector3.UnitZ));
        var frame = ((NodeReference)s.Graph[s.Selected!.Value].Arguments["move"]).Node;
        var (window, view) = await Open(s.Graph, Box(s));
        await Explode(view);
        view.Store.Dispatch(x => Commands.Focus(Commands.Select(x, One.Id), Box(x)));
        await Settle(view);
        view.Store.Dispatch(x => Commands.Select(x, frame));
        await Settle(view);
        var scene = view.Model.Session.Scene;
        Assert.True(scene.OffsetOf(One.Id.Value).Z > 1);
        Assert.Equal(scene.OffsetOf(One.Id.Value), scene.OffsetOf($"{frame.Value}/guide"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_assembly_of_one_part_has_nothing_to_explode_and_a_hidden_part_still_carries_what_hangs_from_it()
    {
        var (window, view) = await Open((await Start(Base)).Graph, null);
        Assert.False(Find<Slider>(view, "Explode").IsEffectivelyVisible);
        window.Close();

        var s = await Joined(await Start(Base, One, Two), "rigid", (One, -Vector3.UnitZ), (Base, Vector3.UnitZ));
        s = await Joined(s, "rigid", (Two, -Vector3.UnitX), (One, Vector3.UnitX));
        (window, view) = await Open(s.Graph, Box(s));
        await Explode(view);
        var before = view.Model.Session.Scene.OffsetOf(Two.Id.Value);
        view.Store.Dispatch(x => Bodies.Show(x, Bodies.Of(x, Shown.For(x)).Bodies.Single(b => b.Name == "one"), shown: false));
        await Settle(view);
        Assert.True(before.Length() > 1);
        Assert.Equal(before, view.Model.Session.Scene.OffsetOf(Two.Id.Value));
        window.Close();
    }
}
