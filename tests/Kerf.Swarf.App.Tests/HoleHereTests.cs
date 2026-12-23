using Kerf.Exchange;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// "Hole here" (the roadmap's phase 3; C15, proposed): a hole put at a point on a flat face, as one edit and one undo
/// step, snapped to the face's centre or a round edge's centre when the click is near one that lies on the face, and held
/// there by rule, so it follows what it was snapped to when the model changes; or fixed where it was clicked, and staying
/// there when the part moves along the face. Never snapped to an edge's middle, or into a hole.
/// </summary>
public sealed class HoleHereTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Plate(double length = 40) =>
        Node.Create("part.box", 1, ("length", Mm(length)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");

    // The plate moved along X: where "following" and "staying put" differ.
    private static Node Moved(Node plate, double x, NodeId? id = null)
    {
        var move = Node.Create("op.move", 1, ("shape", new NodeReference(plate.Id)), ("by", Literals.Vector(x, 0, 0))).WithName("moved");
        return id is { } kept ? move with { Id = kept } : move;
    }

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Evaluate(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static async Task<(AppState State, Part Solid, int Top)> Shown(Graph graph, NodeId source)
    {
        var s = AppState.Empty with { Graph = graph };
        var results = await Evaluate(s.Graph);
        var solid = Assert.IsType<PartValue>(results[source]).Part;
        return (s with { Results = results, ResultsOf = s.Graph }, solid, Highest(solid));
    }

    private static int Top(Part solid) =>
        Enumerable.Range(0, solid.Faces().Count).Single(i => Planes.FrameOf(solid.Faces()[i]) is { } p && p.ZDirection.Z > 0.99);

    private static SelectorSteps Rule(Part solid, int face) => SelectorSearch.Suggest(solid, Selects.Faces, [face], count: 1)[0];

    // Where the hole is: the centre of its rim, the smallest round edge.
    private static Vector2 HoleAt(Part drilled)
    {
        var rim = drilled.Edges().Where(e => e.GeometryKind == GeometryKind.Circle).OrderBy(e => e.Radius).First();
        var c = rim.ArcCenter!.Value;
        return new Vector2((float)c.X, (float)c.Y);
    }

    private static Part Drilled(IReadOnlyDictionary<NodeId, Value> results, NodeId hole) => results[hole] switch
    {
        PartValue p => p.Part,
        ErrorValue e => throw new Xunit.Sdk.XunitException($"The hole failed: {e.Code}: {e.Message}"),
        var v => throw new Xunit.Sdk.XunitException($"The hole gave {v}"),
    };

    private static Vector3 CentreOf(Part solid, int face)
    {
        var c = solid.Faces()[face].Center();
        return new Vector3((float)c.X, (float)c.Y, (float)c.Z);
    }

    [Fact]
    public async Task Near_the_faces_centre_it_snaps_there_and_follows_the_centre_when_the_plate_moves()
    {
        var plate = Plate();
        var moved = Moved(plate, 10);
        var (s, solid, top) = await Shown(Graph.Of(plate, moved), moved.Id);
        var centre = CentreOf(solid, top);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, centre + new Vector3(0.5f, -0.4f, 0), tolerance: 2));
        Assert.Equal(HoleSnap.FaceCentre, spot.Snap);
        Assert.Equal("at the face's centre", spot.Where);

        var undos = s.History.Undo.Count;
        var added = Commands.AddHoleHere(s, Registry, moved.Id, solid, top, Rule(solid, top), null, spot);
        Assert.Equal(undos + 1, added.History.Undo.Count); // one edit, one undo step
        var hole = Assert.IsType<NodeId>(added.Selected);
        Assert.Equal("op.hole", added.Graph[hole].Operation);
        Assert.Equal(["part.box", "op.move", "plane.of-face", Flow.Sketch, "op.hole"], added.Graph.Nodes.Select(n => n.Operation));
        var drilled = Drilled(await Evaluate(added.Graph), hole);
        Assert.True(drilled.Volume < solid.Volume);
        Assert.Equal(centre.X, HoleAt(drilled).X, 1e-3);
        Assert.Equal(centre.Y, HoleAt(drilled).Y, 1e-3);

        // The plate moved further along X: the hole goes with the face's centre.
        var after = await Evaluate(added.Graph.Replace(Moved(plate, 25, moved.Id)));
        Assert.Equal(centre.X + 15, HoleAt(Drilled(after, hole)).X, 1e-3);

        // Undo takes all of it back.
        Assert.Equal(["part.box", "op.move"], Commands.Undo(added).Graph.Nodes.Select(n => n.Operation));
    }

    [Fact]
    public async Task A_hole_put_here_can_be_threaded_or_an_inserts_pocket_and_its_row_comes_in()
    {
        // The simple case (22 November 2026): Hole here, then Kind Threaded and Thread M5; the M5 thread row is copied in, the
        // screw row the hole was first given goes, and the plate is tapped. Then Heat-set insert, M3.
        var plate = Plate();
        var moved = Moved(plate, 10);
        var (s, solid, top) = await Shown(Graph.Of(plate, moved), moved.Id);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, CentreOf(solid, top), tolerance: 2));
        var added = Commands.AddHoleHere(s, Registry, moved.Id, solid, top, Rule(solid, top), null, spot);
        var hole = added.Selected!.Value;
        var threaded = Commands.SetArgument(added, hole, "kind", new Literal(new ChoiceValue(BuiltIn.Threaded)), Registry);
        threaded = Commands.SetArgument(threaded, hole, "thread", new Literal(new ChoiceValue("M5")), Registry);
        Assert.NotNull(threaded.Graph.Row(TableKind.Threads, "M5"));
        Assert.Null(threaded.Graph.Row(TableKind.Screws, "M3"));
        var tapped = Drilled(await Evaluate(threaded.Graph), hole);
        Assert.True(tapped.Volume < solid.Volume);
        Assert.True(tapped.Faces().Count > solid.Faces().Count + 10); // a thread's turns, not one bore

        var pocket = Commands.SetArgument(threaded, hole, "kind", new Literal(new ChoiceValue(BuiltIn.Insert)), Registry);
        Assert.NotNull(pocket.Graph.Row(TableKind.Inserts, "M3"));
        Assert.True(Drilled(await Evaluate(pocket.Graph), hole).Volume < solid.Volume);
    }

    [Fact]
    public async Task A_hole_put_here_can_be_a_nut_trap_and_its_nut_row_comes_in()
    {
        // The simple case (23 November 2026): pick a face, Hole here, Kind Nut trap: an M3 nut's pocket with the bolt's hole
        // through, the M3 nut row copied in and the screw row the hole was first given gone, as nothing names it now.
        var plate = Plate();
        var moved = Moved(plate, 10);
        var (s, solid, top) = await Shown(Graph.Of(plate, moved), moved.Id);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, CentreOf(solid, top), tolerance: 2));
        var added = Commands.AddHoleHere(s, Registry, moved.Id, solid, top, Rule(solid, top), null, spot);
        var hole = added.Selected!.Value;
        var trap = Commands.SetArgument(added, hole, "kind", new Literal(new ChoiceValue(BuiltIn.Nut)), Registry);
        Assert.NotNull(trap.Graph.Row(TableKind.Nuts, "M3"));
        Assert.Null(trap.Graph.Row(TableKind.Screws, "M3"));
        var result = await Evaluate(trap.Graph);
        var trapped = Drilled(result, hole);
        Assert.True(trapped.Volume < solid.Volume - 5.7 * 5.7 * 0.8 * 2.6);
        Assert.Empty(result[hole].Warnings);
    }

    [Fact]
    public async Task Away_from_everything_it_is_fixed_where_clicked_and_stays_there_when_the_plate_moves()
    {
        var plate = Plate();
        var moved = Moved(plate, 10);
        var (s, solid, top) = await Shown(Graph.Of(plate, moved), moved.Id);
        var clicked = CentreOf(solid, top) + new Vector3(-9, 4, 0);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, clicked, tolerance: 2));
        Assert.Equal(HoleSnap.Clicked, spot.Snap);
        Assert.Contains("fixed where you clicked", spot.Follows, StringComparison.Ordinal);

        var added = Commands.AddHoleHere(s, Registry, moved.Id, solid, top, Rule(solid, top), null, spot);
        var hole = added.Selected!.Value;
        Assert.Equal(["part.box", "op.move", Flow.Sketch, "op.hole"], added.Graph.Nodes.Select(n => n.Operation));
        var at = HoleAt(Drilled(await Evaluate(added.Graph), hole));
        Assert.Equal(clicked.X, at.X, 1e-3);
        Assert.Equal(clicked.Y, at.Y, 1e-3);

        var after = await Evaluate(added.Graph.Replace(Moved(plate, 12, moved.Id)));
        var still = HoleAt(Drilled(after, hole));
        Assert.Equal(clicked.X, still.X, 1e-3);
        Assert.Equal(clicked.Y, still.Y, 1e-3);
    }

    [Fact]
    public async Task Near_an_edges_middle_it_isnt_snapped_there_as_a_hole_there_would_be_half_off_the_part()
    {
        var plate = Plate();
        var (_, solid, top) = await Shown(Graph.Of(plate), plate.Id);
        var edge = solid.Faces()[top].Edges().Where(e => e.GeometryKind == GeometryKind.Line).OrderByDescending(e => e.Center().X).First();
        var middle = new Vector3((float)edge.Center().X, (float)edge.Center().Y, (float)edge.Center().Z);
        var near = middle + new Vector3(-1, 0.3f, 0);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, near, tolerance: 2));
        Assert.Equal(HoleSnap.Clicked, spot.Snap);
        Assert.Equal(near.X, spot.At.X, 1e-4);
    }

    [Fact]
    public async Task On_a_round_face_the_round_edges_centre_comes_before_the_faces_own_and_follows_it()
    {
        var post = Node.Create("part.cylinder", 1, ("diameter", Mm(20)), ("height", Mm(10))).WithName("post");
        var moved = Moved(post, 10);
        var (s, solid, top) = await Shown(Graph.Of(post, moved), moved.Id);
        var centre = CentreOf(solid, top);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(solid, top, centre + new Vector3(0.2f, 0, 0), tolerance: 2));
        Assert.Equal(HoleSnap.RoundCentre, spot.Snap);
        var added = Commands.AddHoleHere(s, Registry, moved.Id, solid, top, Rule(solid, top), null, spot);
        var hole = added.Selected!.Value;
        Assert.Equal(["part.cylinder", "op.move", Flow.Sketch, "op.hole"], added.Graph.Nodes.Select(n => n.Operation));
        Assert.Equal(centre.X, HoleAt(Drilled(await Evaluate(added.Graph), hole)).X, 1e-3);
        var after = await Evaluate(added.Graph.Replace(Moved(post, 30, moved.Id)));
        Assert.Equal(centre.X + 20, HoleAt(Drilled(after, hole)).X, 1e-3);
    }

    [Fact]
    public async Task A_holes_own_rim_is_never_snapped_to_its_centre_being_in_the_hole()
    {
        var plate = Plate();
        var (s, solid, top) = await Shown(Graph.Of(plate), plate.Id);
        var centre = CentreOf(solid, top);
        var added = Commands.AddHoleHere(s, Registry, plate.Id, solid, top, Rule(solid, top), null, Commands.HoleSpotOn(solid, top, centre, 2)!);
        var drilled = Drilled(await Evaluate(added.Graph), added.Selected!.Value);
        var face = Top(drilled);
        var spot = Assert.IsType<HoleSpot>(Commands.HoleSpotOn(drilled, face, centre + new Vector3(0.3f, 0, 0), tolerance: 2));
        Assert.Equal(HoleSnap.Clicked, spot.Snap); // neither the rim's centre nor the face's, both in the hole
    }

    [Fact]
    public async Task A_face_that_isnt_flat_or_isnt_there_has_no_spot()
    {
        var post = Node.Create("part.cylinder", 1, ("diameter", Mm(20)), ("height", Mm(10)));
        var solid = Assert.IsType<PartValue>((await Evaluate(Graph.Of(post)))[post.Id]).Part;
        var side = Enumerable.Range(0, solid.Faces().Count).Single(i => solid.Faces()[i].GeometryKind == GeometryKind.Cylinder);
        Assert.Null(Commands.HoleSpotOn(solid, side, Vector3.Zero, 1));
        Assert.Null(Commands.HoleSpotOn(solid, 99, Vector3.Zero, 1));
    }

    // The highest face facing up, however the solid came (an imported one's faces are numbered as its file has them).
    private static int Highest(Part solid) =>
        Enumerable.Range(0, solid.Faces().Count).Where(i => Planes.FrameOf(solid.Faces()[i]) is { } p && p.ZDirection.Z > 0.99)
                  .OrderByDescending(i => solid.Faces()[i].Center().Z).First();

    // The flat top face of a solid with several, the one furthest along X.
    private static int TopAtMostX(Part solid) =>
        Enumerable.Range(0, solid.Faces().Count).Where(i => Planes.FrameOf(solid.Faces()[i]) is { } p && p.ZDirection.Z > 0.99)
                  .OrderByDescending(i => solid.Faces()[i].Center().X).First();

    private static async Task<Vector2> DrilledAtCentre(Graph graph, NodeId source, Func<Part, int> face)
    {
        var (s, solid, _) = await Shown(graph, source);
        var top = face(solid);
        var centre = CentreOf(solid, top);
        var spot = Commands.HoleSpotOn(solid, top, centre, 2)!;
        Assert.Equal(HoleSnap.FaceCentre, spot.Snap);
        var added = Commands.AddHoleHere(s, Registry, source, solid, top, Rule(solid, top), null, spot);
        var at = HoleAt(Drilled(await Evaluate(added.Graph), added.Selected!.Value));
        Assert.Equal(centre.X, at.X, 1e-3);
        Assert.Equal(centre.Y, at.Y, 1e-3);
        return at;
    }

    [Fact]
    public async Task On_an_imported_solid_a_patterns_copy_and_a_mirrored_part_it_drills_at_the_faces_centre()
    {
        // Imported: a box written as STEP by Kerf and brought in, kept in the document.
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(global::Kerf.Construction.Primitives.Box(30, 20, 6).Value.Shape, stream, StepWriteOptions.Default with { Timestamp = "2026-11-22T00:00:00" }, TestContext.Current.CancellationToken).IsSuccess);
        var imported = Node.Create(BuiltIn.ImportStepId, 1, ("file", new Literal(Core.Imports.ImportFiles.Embedded("box.step", stream.ToArray()))));
        await DrilledAtCentre(Graph.Of(imported), imported.Id, Highest);

        // A pattern's copy: the second of two plates.
        var plate = Plate(20);
        var pattern = Node.Create("op.pattern-line", 1, ("shape", new NodeReference(plate.Id)), ("count", new Literal(new NumberValue(2, Dimension.None))),
            ("direction", new Literal(AxisValue.Named("X")!)), ("spacing", Mm(50)));
        var copy = await DrilledAtCentre(Graph.Of(plate, pattern), pattern.Id, TopAtMostX);
        Assert.Equal(50, copy.X, 1e-3);

        // A mirrored part: the plate moved along X and mirrored across YZ.
        var moved = Moved(plate, 30);
        var mirrored = Node.Create("op.mirror", 1, ("shape", new NodeReference(moved.Id)), ("plane", new Literal(PlaneValue.Named("YZ")!)));
        var half = await DrilledAtCentre(Graph.Of(plate, moved, mirrored), mirrored.Id, Top);
        Assert.Equal(-30, half.X, 1e-3);
    }
}
