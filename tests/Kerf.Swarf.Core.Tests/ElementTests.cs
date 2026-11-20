using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a selector selected when made, element by element (D6 of docs/format-4.md): each element's place and size
/// relative to the shape's box, with a margin of half the distance to the nearest look-alike it wasn't, and at most a
/// tenth of the box. The tests D6 names fix the behaviour: a swap to a look-alike warns, a box made taller, wider or
/// moved doesn't.
/// </summary>
public sealed class ElementTests
{
    private static Expectation Of(Part part, Selects of, IReadOnlyList<int> numbers) =>
        of == Selects.Edges
            ? Expectation.Of(new ShapeList<Edge>(numbers.Select(n => part.Edges()[n])), part)
            : Expectation.Of(new ShapeList<Face>(numbers.Select(n => part.Faces()[n])), part);

    private static IEnumerable<int[]> Pairs(int count) =>
        from a in Enumerable.Range(0, count) from b in Enumerable.Range(0, count) where a < b select new[] { a, b };

    // The rule before F7: one box round the whole selection, which may move or grow by its own size (and a millimetre).
    private static bool BoxAlone(Expectation then, Expectation now) =>
        now.Count == then.Count && now.Types.SequenceEqual(then.Types) &&
        Distance(now.Centre, then.Centre) <= Math.Max(1, Length(then.Size)) && Distance(now.Size, then.Size) <= Math.Max(1, Length(then.Size));

    private static double Distance(double[] a, double[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (a[i] - b[i])));

    private static double Length(double[] v) => Math.Sqrt(v.Sum(x => x * x));

    [Fact]
    public void On_a_box_narrowed_from_20_to_14_mm_every_numbered_pair_that_lands_on_other_edges_warns()
    {
        // D6's case: picked by number on a 20 mm box, which is then narrowed to 14 mm. A pair that now lands on other edges
        // must warn, whichever pair it was and whichever it lands on; the same pair must not. (D6 counted sixteen swaps
        // the box round a pair let pass; over every pair of a cube's edges it lets most of them pass.)
        Part wide = new Box(20, 20, 20), narrow = new Box(14, 20, 20);
        var silentBefore = 0;
        foreach (var then in Pairs(12))
        {
            var remembered = Of(wide, Selects.Edges, then);
            foreach (var now in Pairs(12))
            {
                var selected = Of(narrow, Selects.Edges, now);
                var difference = remembered.Differences(selected, "edges");
                if (now.SequenceEqual(then))
                {
                    Assert.True(difference is null, $"{string.Join(",", then)} on the narrowed box warned: {difference}");
                    continue;
                }

                silentBefore += BoxAlone(remembered, selected) ? 1 : 0;
                Assert.True(difference is not null, $"{string.Join(",", then)} remembered, {string.Join(",", now)} selected: no warning");
            }
        }

        // The box alone was silent for most of them: every pair here is a swap to edges it let pass.
        Assert.True(silentBefore >= 16, $"the box alone was silent for only {silentBefore}");
    }

    [Fact]
    public void A_pick_that_swaps_to_an_identical_hole_15_mm_away_on_a_200_mm_plate_warns()
    {
        // Two holes alike, 15 mm apart, on a 200 mm plate: a margin of 7.5 mm, not a tenth of the plate (20 mm).
        Part plate = new Box(200, 50, 5);
        var drilled = plate.Subtract(new Location(new Point3D(0, 0, 0)) * new Cylinder(3, 20)).Value
            .Subtract(new Location(new Point3D(15, 0, 0)) * new Cylinder(3, 20)).Value;
        var holes = drilled.Faces().Select((f, i) => (f, i)).Where(x => x.f.GeomType == GeomType.Cylinder).OrderBy(x => x.f.Center().X).Select(x => x.i).ToArray();
        Assert.Equal(2, holes.Length);
        var first = Of(drilled, Selects.Faces, [holes[0]]);
        var element = Assert.Single(first.Elements!);
        Assert.Equal(15.0 / 200 / 2, element.Margin, 6);
        Assert.Equal(0, element.At[0], 3);

        var difference = first.Differences(Of(drilled, Selects.Faces, [holes[1]]), "faces");
        Assert.NotNull(difference);
        Assert.Contains("the cylinder at (0, 0, 0) mm now at (15, 0, 0) mm", difference);

        // Both holes remembered; then one of them and a third alike, nearer the second: the second is matched to itself,
        // the third to what is left, which is far from where it was.
        var three = plate.Subtract(new Location(new Point3D(0, 0, 0)) * new Cylinder(3, 20)).Value
            .Subtract(new Location(new Point3D(15, 0, 0)) * new Cylinder(3, 20)).Value
            .Subtract(new Location(new Point3D(30, 0, 0)) * new Cylinder(3, 20)).Value;
        var bores = three.Faces().Select((f, i) => (f, i)).Where(x => x.f.GeomType == GeomType.Cylinder).OrderBy(x => x.f.Center().X).Select(x => x.i).ToArray();
        Assert.NotNull(Of(three, Selects.Faces, [bores[0], bores[1]]).Differences(Of(three, Selects.Faces, [bores[1], bores[2]]), "faces"));
        Assert.Null(Of(three, Selects.Faces, [bores[0], bores[1]]).Differences(Of(three, Selects.Faces, [bores[1], bores[0]]), "faces"));
    }

    [Theory]
    [InlineData("taller")]
    [InlineData("wider")]
    [InlineData("moved")]
    public void A_box_made_taller_wider_or_moved_warns_of_nothing_it_selected(string change)
    {
        Part box = new Box(30, 20, 10);
        Part changed = change switch
        {
            "taller" => new Box(30, 20, 40),
            "wider" => new Box(30, 55, 10),
            _ => new Location(new Point3D(40, -25, 7)) * new Box(30, 20, 10),
        };

        foreach (var of in new[] { Selects.Edges, Selects.Faces })
        {
            var count = of == Selects.Edges ? 12 : 6;
            var sets = Enumerable.Range(0, count).Select(n => new[] { n }).Concat(Pairs(count)).Append([.. Enumerable.Range(0, count)]);
            foreach (var set in sets)
            {
                var difference = Of(box, of, set).Differences(Of(changed, of, set), of == Selects.Edges ? "edges" : "faces");
                Assert.True(difference is null, $"{change}, {of} {string.Join(",", set)}: {difference}");
            }
        }
    }

    [Fact]
    public void A_margin_is_half_the_way_to_the_nearest_look_alike_and_at_most_a_tenth_of_the_box()
    {
        // A box's edges: the nearest edge like each is a whole box side away, so each has the widest margin.
        Part box = new Box(30, 20, 10);
        Assert.All(Of(box, Selects.Edges, [.. Enumerable.Range(0, 12)]).Elements!, e => Assert.Equal(Expectation.WidestMargin, e.Margin));

        // The top of a box with a step: the step's top is a flat face much like it, a little lower.
        Part stepped = box.Add(new Location(new Point3D(0, 0, 6)) * new Box(30, 20, 2)).Value;
        Assert.All(Of(stepped, Selects.Edges, [.. Enumerable.Range(0, stepped.Edges().Count)]).Elements!, e => Assert.InRange(e.Margin, 0, Expectation.WidestMargin));
    }

    [Fact]
    public void The_elements_survive_the_file_and_a_file_without_them_is_refused()
    {
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        Part box = new Box(30, 20, 10);
        var then = Expectation.Of(top.Edges(box), box);
        Assert.Equal(4, then.Elements!.Count);
        var json = GraphFile.Write(Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then)));
        Assert.Contains("\"elements\"", json);
        Assert.Contains("\"margin\": 0.1", json);
        Assert.Equal(then, Assert.IsType<Selector>(GraphFile.Read(json).Nodes[1].Arguments["select"]).Expect);

        // The reader is strict: no elements, too few, an unknown field, a margin past a tenth of the box.
        var file = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var expect = file["nodes"]![1]!["arguments"]!["select"]!["expect"]!.AsObject();
        expect.Remove("elements");
        Assert.Contains("\"elements\" is missing", Assert.Throws<GraphFileException>(() => GraphFile.Read(file.ToJsonString())).Message);
        Assert.Contains("unknown field \"near\"", Assert.Throws<GraphFileException>(() => GraphFile.Read(json.Replace("\"margin\": 0.1,", "\"margin\": 0.1, \"near\": 1,"))).Message);
        Assert.Contains("its margin is a fraction", Assert.Throws<GraphFileException>(() => GraphFile.Read(json.Replace("\"margin\": 0.1,", "\"margin\": 0.5,"))).Message);
        var fewer = Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then with { Elements = then.Elements!.Take(3).ToArray() }));
        Assert.Contains("4 here, not 3", Assert.Throws<GraphFileException>(() => GraphFile.Write(fewer)).Message);
    }

    [Fact]
    public void More_than_64_are_remembered_as_their_first_64_and_still_checked_by_count()
    {
        // A plate drilled with 70 holes: the circles of their rims, 140 edges, keep the first 64.
        Part plate = new Box(400, 40, 4);
        for (var i = 0; i < 70; i++)
        {
            plate = plate.Subtract(new Location(new Point3D(-190 + i * 5.5, 0, 0)) * new Cylinder(1, 20)).Value;
        }

        var circles = SelectorSteps.Parse(".Where(GeomType.Circle)").Edges(plate);
        var then = Expectation.Of(circles, plate);
        Assert.Equal(140, then.Count);
        Assert.Equal(Expectation.MostElements, then.Elements!.Count);
        Assert.Null(then.Differences(then, "edges"));
    }
}
