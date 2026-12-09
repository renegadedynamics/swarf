using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Tests;
using Kerf.Topology;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The box seam's readers in the state and the assistant (C32), each with a part Kerf can't bound (the damaged bowl, whose
/// box is the whole space) as a node's result: Check fit, the face on the bed and the print checks, the guides, and what
/// the assistant is told and shown. None takes ±1e100 for a figure.
/// </summary>
public sealed class BoxSeamStateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Part Bowl() => new(DamagedShapes.UnboundedBowl().Solids().Select(s => (Shape)s));

    // A graph of one box node, "bowl", its result the damaged bowl (with a far box beside it, where given), as a Kerf fault
    // could give it.
    private static async Task<(AppState State, Node Node, Part Part)> WithBowl(bool beside = false)
    {
        var node = Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("bowl");
        var graph = Graph.Of(node);
        var results = new Dictionary<NodeId, Value>(await new Evaluator().Evaluate(graph, Token));
        var bowl = Bowl();
        var part = beside ? new Part([(Shape)bowl.Solids().First(), (Shape)new Box(10, 10, 10).Moved(Placement.Translation(new Kerf.Geometry.Vector3D(100, 0, 0))).Solids().First()]) : bowl;
        results[node.Id] = Evaluator.Bounded(new PartValue(part));
        return (Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false), node, part);
    }

    [Fact]
    public async Task Check_fit_never_clears_a_pair_by_a_box_Kerf_cant_give_and_draws_none()
    {
        var (s, _, _) = await WithBowl(beside: true);
        var report = FitChecks.Run(s, 0.2, cancellationToken: Token);
        Assert.Null(report.Bodies[0].Box); // never ±1e100 to draw or zoom to
        Assert.NotNull(report.Bodies[1].Box);
        var pair = Assert.Single(report.Pairs);
        Assert.Equal("swarf.fit-gap", pair.Code); // measured exactly: 66 mm, not cleared by a box
        Assert.InRange(pair.Distance!.Value, 60, 70);
    }

    [Fact]
    public async Task The_face_chosen_for_the_bed_isnt_turned_onto_by_a_box_Kerf_cant_give_and_the_print_checks_say_why()
    {
        var (s, node, bowl) = await WithBowl();
        // The flat top of the bowl (its turned face is 0; its flat ends follow), as a maker would pick it.
        var top = bowl.Faces().Select((f, i) => (f, i)).Where(x => x.f.TryGetPlane(out _)).MaxBy(x => x.f.Center().Y).i;
        var chosen = PrintFace.PutOnBed(s, bowl, top);
        Assert.Null(chosen.Refusal);
        // The settings changed, the bowl kept as the node's result, as the Kerf fault would give it again.
        var put = Commands.WithResults(chosen, chosen.Graph, new Dictionary<NodeId, Value>(s.Results), evaluating: false);
        var wayUp = PrintFace.Of(put, node.Id, bowl);
        Assert.False(wayUp.Turned);
        // Refused by the first reader of the part's box on the way (confirming the face by how the part lies from it).
        // In Swarf's words, saying what is known, and Kerf's reason after (Kerf 0.10.0-offline.19 gives one).
        Assert.EndsWith($": {Boxes.Of(bowl).Said}", wayUp.Doubt, StringComparison.Ordinal);
        Assert.Contains($"{Boxes.Words}. Kerf: The box may be larger than the shape", wayUp.Doubt, StringComparison.Ordinal);
        var text = PrintChecks.Text(PrintChecks.Run(put, Printer.Default, cancellationToken: Token), id => id.Value);
        Assert.DoesNotContain("E+", text, StringComparison.Ordinal); // no 1E+100 mm below it, no figure of the box
        Assert.Contains(Boxes.Words, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mirrors_guide_on_a_part_Kerf_cant_bound_is_none_never_2e100_wide()
    {
        var box = Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("box");
        var mirror = Node.Create("op.mirror", Registry.Default.Find("op.mirror")!.Version, ("shape", new NodeReference(box.Id))).WithName("mirrored");
        var graph = Graph.Of(box, mirror);
        var results = new Dictionary<NodeId, Value>(await new Evaluator().Evaluate(graph, Token));
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        Assert.NotNull(Guides.For(s, mirror.Id)); // a part Kerf bounds has its sheet
        results[mirror.Id] = new PartValue(Bowl());
        Assert.Null(Guides.For(Commands.WithResults(s, graph, results, evaluating: false), mirror.Id));
    }

    [Fact]
    public async Task The_assistant_is_told_a_parts_place_is_unknown_and_its_picture_drawn_by_its_edges_said()
    {
        var (s, node, _) = await WithBowl();
        var tools = new AssistantTools(new Fixed(s));
        var described = await tools.Describe(node.Name!, Token);
        Assert.Contains($"where it lies unknown ({Boxes.Words}. Kerf: ", described, StringComparison.Ordinal);
        Assert.DoesNotContain("E+", described, StringComparison.Ordinal);
        Assert.Contains(Boxes.Words, described, StringComparison.Ordinal); // and the node's warning

        var drawn = await tools.Picture(node.Name, cancellationToken: Token);
        Assert.Equal(Pictures.Unbounded, drawn.Note);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], drawn.Png[..4]);
    }

    [Fact]
    public void A_shape_neither_it_nor_its_edges_bounded_isnt_drawn_and_the_assistant_is_told_why()
    {
        // A face on an unbounded plane with no edges at all: Kerf's box is open, and there is no edge to take a fineness by.
        var plane = new Part(new Shape[] { (Shape)global::Kerf.Construction.ShapeFactory.FromPlane(new Plane3D(new CoordinateSystem(Frame3D.XY))).Value });
        var refused = Assert.Throws<AssistException>(() => Pictures.Draw(plane));
        Assert.StartsWith("Swarf can't draw the result: Kerf can't bound the shape", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_turned_face_of_a_part_Kerf_cant_bound_is_offered_its_rules_and_placing_by_it_is_refused_saying_why()
    {
        var (s, node, bowl) = await WithBowl();
        // Picked for a fillet, its rules are offered as ever; only the "nearest its box's middle" rule can't be (C32).
        var rules = Choose.Suggest(bowl, Kerf.Swarf.Core.Selection.Selects.Faces, [0]);
        Assert.NotEmpty(rules);

        // Placed against, or by: refused in Swarf's words, the store never faulted.
        var other = Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("block");
        var graph = Graph.Of(node, other);
        var results = new Dictionary<NodeId, Value>(s.Results) { [other.Id] = new PartValue(new Box(5, 5, 5)) };
        var both = Commands.WithResults(s with { Graph = graph }, graph, results, evaluating: false);
        var placed = Commands.AddPlacement(both, Registry.Default, new PlacedPick(other.Id, Kerf.Swarf.Core.Selection.SelectorSteps.Numbered([0]), null),
                                           new PlacedPick(node.Id, rules[0], null, 0), "against");
        Assert.StartsWith($"Bowl can't be placed by a face: {Boxes.Words}. Kerf: ", placed.Refusal, StringComparison.Ordinal);
        Assert.Same(graph, placed.Graph);
    }

    // A workspace whose state is given, for a tool to read.
    private sealed class Fixed(AppState state) : IWorkspace
    {
        public Registry Registry => Registry.Default;

        public AppState State { get; private set; } = state;

        public IPreferences? Makers => null;

        public void Apply(Func<AppState, AppState> command) => State = command(State);

        public Task Settle(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
