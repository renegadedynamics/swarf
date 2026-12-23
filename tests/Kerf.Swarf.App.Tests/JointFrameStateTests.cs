using Avalonia.Headless.XUnit;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A joint's frame in the app (C34): made from what is picked on a part with the ways it needs written in, marked where its part is,
/// and kept in its assembly; and not offered to a maker until a joint can use it.</summary>
public sealed class JointFrameStateTests
{
    private static readonly Node Plate = Assembled.Box("plate", 60, 30, 10);
    private static readonly Node Drill = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(50)), ("align", new Literal(new ChoiceValue("centre")))).WithName("drill");
    private static readonly Node Lid = Assembled.N("op.cut", ("target", Assembled.Ref(Plate)), ("tool", Assembled.Ref(Drill))).WithName("lid");
    private static readonly Node On = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Lid)), Assembled.At(100, 0, 0), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", Assembled.Deg(90))).WithName("lid");
    private static readonly Node Other = Assembled.Part("other", Lid);
    private static readonly Node Box = Assembled.Assembly("box", On, Other);

    private static Task<AppState> State(NodeId? select = null) => Assembled.Evaluated(Graph.Of(Plate, Drill, Lid, Box), select ?? Box.Id);

    private static async Task<AppState> Picked(ElementKind kind, Func<ModelShape, int> which, NodeId? part = null)
    {
        var s = await State();
        var on = part ?? On.Id;
        return s with { Picked = new HashSet<ElementRef> { new(on.Value, kind, which(((PartValue)((PlacedValue)s.ResultOf(on)!).Shape).Part)) } };
    }

    private static int Face(ModelShape shape, Func<Face, bool> which) => shape.Faces().Select((f, i) => (f, i)).First(x => which(x.f)).i;

    private static int Edge(ModelShape shape, Func<Edge, bool> which) => shape.Edges().Select((e, i) => (e, i)).First(x => which(x.e)).i;

    private static string Said(AppState s, string name) => s.SelectedNode!.Arguments.GetValueOrDefault(name) is Literal { Value: ChoiceValue c } ? c.Choice : "";

    private static async Task<(AppState State, JointFrameValue Frame)> Made(AppState s)
    {
        s = Commands.AddNode(s, Assembled.Registry, Flow.JointFrame);
        Assert.Null(s.Refusal);
        GraphFile.Read(GraphFile.Write(s.Graph));
        // With what each selector selected, as the app has it, and what is owed paid.
        var told = new Dictionary<SelectorPlace, Value>();
        var results = await new Core.Evaluation.Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken, onSelection: r =>
        {
            lock (told)
            {
                told[r.Place] = r.Value;
            }
        });
        var after = Commands.WithResults(s, s.Graph, results, evaluating: false, told);
        return (after, Assert.IsType<JointFrameValue>(after.ResultOf(s.Selected!.Value)));
    }

    [Fact]
    public async Task Whatever_is_picked_on_a_part_gives_a_frame_at_once_with_its_ways_written_in()
    {
        var cases = new (string What, ElementKind Kind, Func<ModelShape, int> Which, string Points, string Zero)[]
        {
            ("the top", ElementKind.Face, s => Face(s, f => f.TryGetPlane(out _) && f.NormalAt().Z > 0.9), "out", "x"),
            ("an end", ElementKind.Face, s => Face(s, f => f.TryGetPlane(out _) && f.NormalAt().X < -0.9), "out", "y"),
            ("a rim", ElementKind.Edge, s => Edge(s, e => e.GeometryKind == GeometryKind.Circle), "out", "x"),
            ("the hole", ElementKind.Face, s => Face(s, f => f.GeometryKind == GeometryKind.Cylinder), "plus-z", "x"),
            ("an edge along X", ElementKind.Edge, s => Edge(s, e => e.GeometryKind == GeometryKind.Line && Math.Abs(e.PositionAt(0).X - e.PositionAt(1).X) > 1), "plus-x", "y"),
            ("an upright edge", ElementKind.Edge, s => Edge(s, e => e.GeometryKind == GeometryKind.Line && Math.Abs(e.PositionAt(0).Z - e.PositionAt(1).Z) > 1 && Math.Abs(e.PositionAt(0).X) > 5), "plus-z", "x"),
        };
        foreach (var (what, kind, which, points, zero) in cases)
        {
            var (s, frame) = await Made(await Picked(kind, which));
            Assert.True((points, zero) == (Said(s, "points"), Said(s, "zero")), $"{what}: {Said(s, "points")}, {Said(s, "zero")}");
            Assert.Equal(On.Id, frame.Part);
            Assert.Equal((points != "out", zero != "x"), (NodeText.Describe(s.Graph, Assembled.Registry, s.SelectedNode!).Contains(", points towards +", StringComparison.Ordinal),
                NodeText.Describe(s.Graph, Assembled.Registry, s.SelectedNode!).Contains(", zero from the part's Y", StringComparison.Ordinal)));
            // Beside its part, before the next.
            Assert.Equal([On.Id, s.Selected!.Value, Other.Id], s.Graph[Box.Id].Blocks[0].Nodes.Select(n => n.Id));
            // It remembers its pick, and is owed only what it took.
            Assert.DoesNotContain(frame.Warnings, w => w.Code == BuiltIn.SelectionChanged);
            Assert.NotNull(((Selector)s.SelectedNode!.Arguments["pick"]).Expect);
        }
    }

    [Fact]
    public async Task A_part_selected_gets_one_that_asks_for_its_pick_and_nothing_else_does()
    {
        var s = Commands.AddNode(await State(On.Id), Assembled.Registry, Flow.JointFrame);
        Assert.Equal(Flow.JointFrame, s.SelectedNode!.Operation);
        var after = await Assembled.Evaluated(s.Graph, s.Selected);
        Assert.Contains("Pick a face or an edge", Assert.IsType<ErrorValue>(after.ResultOf(s.Selected!.Value)) is var e ? e.Message + e.Try : "");

        async Task Refuses(AppState of, string says)
        {
            var now = Commands.AddNode(of, Assembled.Registry, Flow.JointFrame);
            Assert.Same(of.Graph, now.Graph);
            Assert.Contains(says, now.Refusal);
            await Task.CompletedTask;
        }

        await Refuses(await State(), "Pick a face or an edge on a part first");
        await Refuses(await State(Lid.Id), "Pick a face or an edge on a part first");
        await Refuses(await Picked(ElementKind.Vertex, _ => 0), "at the end of an edge");
        await Refuses(await Picked(ElementKind.Face, _ => 0, On.Id) is var one ? one with { Picked = new HashSet<ElementRef>(one.Picked) { new(Other.Id.Value, ElementKind.Face, 0) } } : one, "Pick one");
        await Refuses((await State()) with { Picked = new HashSet<ElementRef> { new(Lid.Id.Value, ElementKind.Face, 0) } }, "Pick a face or an edge on a part first");
    }

    [Fact]
    public async Task Selected_it_is_marked_on_its_part_where_that_is()
    {
        var (s, frame) = await Made(await Picked(ElementKind.Face, x => Face(x, f => f.TryGetPlane(out _) && f.NormalAt().Z > 0.9)));
        // The lid is turned a quarter about Y and 100 along X: its top looks along X.
        Assert.True(frame.Shown.ZDirection.X > 0.999, $"{frame.Shown}");
        var shown = Shown.For(s)!;
        Assert.Equal((On.Id, false), (shown.Node, shown.IsWhole));
        Assert.Equal([Other.Id], shown.Context.Select(c => c.Node!.Value));
        Assert.Contains("marked in the view", shown.Note?.ToString());
        var mark = Boxes.Of(Guides.Mark(s, s.Selected!.Value, shown.Shape)!).Box;
        Assert.True(mark.Minimum.X < frame.Shown.Origin.X && mark.Maximum.X > frame.Shown.Origin.X + 5, $"{mark} {frame.Shown}");
        Assert.Contains("frame on lid", NodeText.Output(frame));
        Assert.Contains("a joint's frame", Assert.ThrowsAny<Exception>(() => Exports.Target(s, Core.Export.ShapeFormat.Step)).Message);
    }

    [Fact]
    public async Task Its_pick_is_chosen_in_the_view_on_its_part()
    {
        var (s, _) = await Made(await Picked(ElementKind.Edge, x => Edge(x, e => e.GeometryKind == GeometryKind.Circle)));
        Assert.Null(Choose.CannotStart(s, s.Selected!.Value, "pick"));
        s = Choose.Start(s, Assembled.Registry, s.Selected!.Value, "pick");
        Assert.NotNull(s.Choosing);
        Assert.Equal(On.Id, Choose.Source(s, s.Choosing));
        Assert.Equal(On.Id.Value, Assert.Single(s.Picked).Item);
    }

    [Fact]
    public async Task A_selector_made_for_it_is_of_the_part_above_it()
    {
        var s = Commands.AddNode(await State(On.Id), Assembled.Registry, Flow.JointFrame);
        var pick = Registry.Default.Find(Flow.JointFrame)!.Parameter("pick")!;
        Assert.Equal((Argument)Assembled.Ref(On), Selectors.New(s, Assembled.Registry, s.Selected!.Value, pick)!.Of);
    }

    [Fact]
    public async Task It_stays_in_its_assembly()
    {
        var (s, _) = await Made(await Picked(ElementKind.Face, _ => 0));
        var frame = s.SelectedNode!;
        var outside = s.Graph.Remove(frame.Id).Append(frame);
        Assert.Contains("a joint's frame on a part of an assembly, and can't be anywhere else", Moves.BlockProblem(outside, Assembled.Registry));
        Assert.Null(Moves.BlockProblem(s.Graph, Assembled.Registry));
        // Its part gone, it says so.
        var after = await Assembled.Evaluated(Commands.DeleteNode(s, On.Id, Assembled.Registry).Graph, frame.Id);
        Assert.IsType<ErrorValue>(after.ResultOf(frame.Id));
    }

    [Fact]
    public void Its_memory_reads_as_a_frame()
    {
        var took = Expectation.OfFrame(Frame3D.At(new Point3D(1, 2, 3), new Vector3D(1, 0, 0), new Vector3D(0, 0, 1)), [0, 0, 0], new Part(new Kerf.Modeling.Box(1, 1, 1)));
        Assert.Equal("a frame at (1, 2, 3) mm, pointing along (0, 0, 1), its X along (1, 0, 0), in its part as that is drawn", Selectors.Took(took));
    }

    [AvaloniaFact]
    public void Nothing_offers_it_until_a_joint_can_use_it()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        Assert.True(Registry.Default.Find(Flow.JointFrame)!.NotOffered);
        Assert.DoesNotContain(view.PaletteCommands(), i => i.Id == Flow.JointFrame);
        Assert.Contains(view.PaletteCommands(), i => i.Id == Flow.Assembly);
    }
}
