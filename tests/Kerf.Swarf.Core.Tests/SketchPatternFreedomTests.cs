using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a sketch with patterns or offsets says is free is true (C20's one-way rule): every sketch with one, kept or made
/// here, that solves is dragged entity by entity, its copies made again at each drag as sketch mode makes them. Where it
/// says fully constrained, no drag moves anything; where it names what is free, a drag of one of those moves it, and a drag of
/// anything else moves nothing.
/// </summary>
public sealed class SketchPatternFreedomTests
{
    private static readonly string[] Made =
    [
        "line base (-50, 0) (100, 0)\nfix base\ncircle hole (5, 0) 2\nradius hole = 2 mm\non hole.center base\npattern-line row of hole count 4 spacing 10 mm\npoint p (40, 3)\ncoincident p row[3]/hole.center",
        "line base (-50, 0) (100, 0)\nfix base\ncircle hole (5, 0) 2\nradius hole = 2 mm\non hole.center base\npattern-line row of hole count 4 spacing 10 mm\nline t (20, 5) (40, 5)\ntangent t row[2]/hole",
        "line base (-50, 0) (100, 0)\nfix base\ncircle hole (5, 0) 2\nradius hole = 2 mm\non hole.center base\npattern-line row of hole count 3 spacing 10 mm\npattern-line grid of row count 2 spacing 10 mm angle 90°",
        "circle hole (0, 0) 2\nfix hole\npattern-line row of hole count 3 spacing 10 mm\nline t (0, 5) (30, 6)\ntangent t row[1]/hole",
        "line bottom (0, 0) (40, 0)\nline right (40, 0) (40, 20)\nline top (40, 20) (0, 20)\nline left (0, 20) (0, 0)\ncoincident bottom.end right.start\ncoincident right.end top.start\n" +
        "coincident top.end left.start\ncoincident left.end bottom.start\nfix bottom\nhorizontal top\nvertical left\nvertical right\noffset wall of bottom right top left distance 2 mm outside\n" +
        "point q (10, 24)\non q wall/top",
        // The soak's own three (SoakTests), as they are drawn there.
        "line bottom (0, 0) (100, 0)\nline right (100, 0) (100, 30)\nline top (100, 30) (0, 30)\nline left (0, 30) (0, 0)\ncoincident bottom.end right.start\n" +
        "coincident right.end top.start\ncoincident top.end left.start\ncoincident left.end bottom.start\ncoincident bottom.start origin\nhorizontal bottom\nhorizontal top\n" +
        "vertical left\nvertical right\nlength: length bottom = 100 mm\nheight: length left = 30 mm\ncircle hole (8, 15) 2\nradius hole = 2 mm\n" +
        "hdistance left.start hole.center = 8 mm\nvdistance bottom.start hole.center = 15 mm\npattern-line row of hole count 5 spacing 8 mm\n" +
        "line post (50, 5) (50, 25) construction\nvertical post\nvdistance bottom.start post.start = 5 mm\nlength post = 20 mm\ntangent post row[1]/hole",
        "circle rim (0, 0) 30\ncoincident rim.center origin\nradius rim = 30 mm\ncircle bolt (20, 0) 2.5\nradius bolt = 2.5 mm\ndistance rim.center bolt.center = 20 mm\n" +
        "horizontal rim.center bolt.center\npattern-circle ring of bolt count 6 angle 360°",
        "line bottom (0, 0) (40, 0)\nline right (40, 0) (40, 20)\nline top (40, 20) (0, 20)\nline left (0, 20) (0, 0)\ncoincident bottom.end right.start\n" +
        "coincident right.end top.start\ncoincident top.end left.start\ncoincident left.end bottom.start\ncoincident bottom.start origin\nhorizontal bottom\nhorizontal top\n" +
        "vertical left\nvertical right\nlength bottom = 40 mm\nlength left = 20 mm\noffset wall of bottom right top left distance 2 mm inside",
    ];

    public static TheoryData<string> Sketches()
    {
        var data = new TheoryData<string>();
        foreach (var text in Made)
        {
            data.Add(text);
        }

        var forms = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "files", "4", "forms");
        foreach (var path in Directory.GetFiles(forms, "*.swarf").Order(StringComparer.Ordinal))
        {
            var graph = Files.GraphFile.Read(File.ReadAllBytes(path));
            foreach (var sketch in graph.AllNodes().Where(n => n.Operation == Operations.Flow.Sketch && SketchNodes.NodesOf(n).Any(SketchNodes.IsDerived)))
            {
                data.Add(SketchNodes.Text(sketch).Text);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Sketches))]
    public void What_is_said_to_be_free_moves_and_nothing_else_does(string text)
    {
        var solving = SketchInput.Of(Sketch(text)).Input!.Solve(new Dictionary<string, Value>());
        Assert.Null(solving.DerivedRefused);
        Assert.True(solving.Solved!.Value.TryGetValue(out var solution));
        var free = solution.FreeEntities.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var rules = SketchDerived.RulesOf(solution);
        foreach (var entity in solution.Entities.Where(e => !e.IsReference))
        {
            // Each of its points dragged in turn: a free entity moves for one of them at least; one that isn't, for none, and
            // nothing else moves either.
            var movedAtAll = false;
            foreach (var (point, at) in SketchGeometry.Points(entity))
            {
                var step = solution.Sketch.Solve(new SketchSolveOptions { Drag = [new SketchDrag(point, new Point2D(at.X + 0.37, at.Y + 0.21))] }, TestContext.Current.CancellationToken);
                Assert.True(step.TryGetValue(out var dragged), $"{point}: the drag didn't solve");
                var again = SketchDerived.Again(dragged, rules) ?? dragged;
                var moved = solution.Entities.Where(e => Moved(e, again.Entity(e.Id))).Select(e => e.Id).ToList();
                movedAtAll |= moved.Contains(entity.Id);
                Assert.True(free.Contains(entity.Id) || moved.Count == 0,
                    $"{entity.Id} is said not to be free (free: {string.Join(", ", free)}), and a drag of {point} moved {string.Join(", ", moved)}");
            }

            Assert.True(!free.Contains(entity.Id) || movedAtAll, $"{entity.Id} is said to be free, and no drag of its points moves it");
        }

        if (free.Count == 0)
        {
            Assert.True(solution.IsFullyConstrained);
        }
    }

    private static bool Moved(SketchEntity a, SketchEntity b) =>
        SketchGeometry.Points(a).Zip(SketchGeometry.Points(b)).Any(z => Math.Abs(z.First.At.X - z.Second.At.X) > 1e-6 || Math.Abs(z.First.At.Y - z.Second.At.Y) > 1e-6) ||
        a is SketchCircle c && b is SketchCircle d && Math.Abs(c.Radius - d.Radius) > 1e-6;
}
