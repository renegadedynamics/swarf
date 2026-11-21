using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A sketch's snapshot on the command line's file workspace (D11, C20; decided after the soak, 21 November 2026): a file
/// whose sketch holds model edges with no place stored, as an assistant, a hand or Swarf's own tools write one. The
/// workspace's store fills it from the file's own evaluation, as the app's does; a command that only reads never writes
/// the file and says so; one that edits saves it filled, the snapshot of the file as it was opened.
/// </summary>
public sealed class SnapshotOnTheCommandLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-snapshot-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A 60 × 30 × 8 plate, a sketch on its top holding its left and front top edges, a hole 10 mm in from each, drawn at
    // (−18, −3): nothing stored, and its selectors remembering what they select, as the tools write them.
    private static async Task<Graph> Plate()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8))).WithName("plate");
        Selector Edges(string steps) => new(Selects.Edges, new NodeReference(plate.Id), SelectorSteps.Parse(steps), null);
        var sketch = Node.Create(Flow.Sketch, 1, ("plane", new Selector(Selects.Faces, new NodeReference(plate.Id), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null)))
            .WithBlocks(Block.Of(SketchNodes.Nodes)).WithName("holes");
        sketch = ModelEdges.Add(sketch, Edges(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = ModelEdges.Add(sketch, Edges(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"), "front").Sketch;
        sketch = SketchNodes.Add(sketch, ["circle hole (-18, -3) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "diameter hole = 6 mm"]).Sketch!;
        // What its selectors select remembered, so the file owes nothing but the snapshot: filled, then the model edges'
        // places taken out again, as a file written without them holds it.
        var filled = await Kerf.Swarf.State.Selectors.Filled(Graph.Of(plate, sketch), new Evaluator(), TestContext.Current.CancellationToken);
        var unstored = filled.Replace(StrippedOfPlaces(Sketch(filled)));
        Assert.True(Snapshot.Owes(Sketch(unstored)));
        return unstored;
    }

    private static Node Sketch(Graph graph) => graph.Nodes.Single(n => n.Operation == Flow.Sketch);

    [Fact]
    public async Task A_read_never_writes_the_file_and_says_so_and_an_edit_saves_the_snapshot_of_the_file_as_opened()
    {
        var path = Path.Combine(_folder, "plate.swarf");
        var text = GraphFile.Write(await Plate());
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        Assert.True(Snapshot.Owes(Sketch(GraphFile.Read(text))));

        foreach (var read in new[] { "check", "show" })
        {
            var said = await Program.Run([read, path], Path.Combine(_folder, "data"));
            // One note, true for a command that only reads: what was worked out for the reply isn't in the file, and what
            // stores it. Not the store's "remembered now", which would say the opposite two lines before it (the review).
            Assert.Contains("NOTE 1 sketch in this file (holes) holds model edges with no place stored. Where they are was worked out for this " +
                            "reply and is not in the file, as this command only reads: an editing command, or opening the file in Swarf and saving it, " +
                            "stores them.", said);
            Assert.DoesNotContain(State.AppStore.SnapshotsFilled(["holes"]), said);
            Assert.Single(said.Split('\n'), l => l.Contains("model edges", StringComparison.Ordinal));
            Assert.Equal(text, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        }

        // An edit saves it: the snapshot is the file's as it was opened (the left edge at x = −30), though the edit made
        // the plate 30 long; so the hole, read back and worked out, is followed to 10 mm inside the left edge, at x = −5.
        var set = await Program.Run(["set", path, "plate", "length=30 mm"], Path.Combine(_folder, "data"));
        // The reply says what the file gained besides the edit: the fill, and that the file now holds it.
        Assert.Contains("NOTE " + State.AppStore.SnapshotsFilled(["holes"]), set);
        Assert.Contains("NOTE The file now also holds where the model edges of 1 sketch are", set);
        var saved = GraphFile.Read(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(Snapshot.Owes(Sketch(saved)));
        var left = SketchNodes.NodesOf(Sketch(saved)).Single(n => n.Name == "left");
        Assert.Equal(-30, ModelEdges.Projection.Stored(left)!.Points[0].X, 9);
        var results = await new Evaluator().Evaluate(saved, TestContext.Current.CancellationToken);
        var hole = SketchNodes.NodesOf(Sketch(saved)).Single(n => n.Name == "hole");
        Assert.Equal(-5, ((VectorValue)((GroupValue)results[hole.Id]).Named["center"]).X, 6);
        Assert.DoesNotContain("NOTE", await Program.Run(["check", path], Path.Combine(_folder, "data")));
    }

    private static Node StrippedOfPlaces(Node sketch) =>
        SketchNodes.NodesOf(sketch).Where(ModelEdges.Is).Aggregate(sketch, (k, e) =>
            SketchNodes.With(k, e.Id, n => n with { Arguments = ModelEdges.StoredArguments.Aggregate(n.Arguments, (a, name) => a.Remove(name)) }));
}
