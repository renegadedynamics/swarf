using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Measuring what's picked (the roadmap's "Measure and context"), against values worked out by hand: a 40 × 30 × 20 box,
/// a cylinder of diameter 12, two holes 25 apart centre to centre, a wedge whose faces meet at 60°, a corner and a face;
/// in a millimetre document and an inch one. Each pairing says what kind of distance it is. The figures come from Kerf's
/// exact geometry, never the view's mesh: a cylinder's diameter is exactly 12.
/// </summary>
public sealed class MeasuringTests
{
    private static readonly Settings Mm = Settings.Default, Inch = new(NumberUnit.Inch);

    // A 40 × 30 × 20 box, centred on the origin as Kerf makes one: from (-20, -15, -10) to (20, 15, 10).
    private static readonly Part Block = new Box(40, 30, 20);

    private static ElementRef Face(ModelShape s, Func<Face, bool> which) => new("x", ElementKind.Face, Index(s.Faces(), which));

    private static ElementRef Edge(ModelShape s, Func<Edge, bool> which) => new("x", ElementKind.Edge, Index(s.Edges(), which));

    private static ElementRef Corner(ModelShape s, Func<Point3D, bool> which) => new("x", ElementKind.Vertex, Index(s.Vertices(), v => which(v.Center())));

    private static int Index<T>(IReadOnlyList<T> all, Func<T, bool> which)
    {
        for (var i = 0; i < all.Count; i++)
        {
            if (which(all[i]))
            {
                return i;
            }
        }

        throw new InvalidOperationException("No such element.");
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

    private static Func<Face, bool> Normal(double x, double y, double z) => f => f.GeomType == GeomType.Plane && f.NormalAt() is var n &&
                                                                                 Near(n.X, x) && Near(n.Y, y) && Near(n.Z, z);

    private static Func<Edge, bool> Along(double x, double y, double z, double atY, double atZ) => e => e.GeomType == GeomType.Line &&
        new Vector3D(e.StartPoint(), e.EndPoint()) is var d && Near(Math.Abs(d.X), x) && Near(Math.Abs(d.Y), y) && Near(Math.Abs(d.Z), z) &&
        Near(e.Center().Y, atY) && Near(e.Center().Z, atZ);

    private static string Of(Measurement m, string label) => string.Join(" × ", m.Readings.Single(r => r.Label == label).Figures.Select(f => f.Text));

    // ----- One thing

    [Fact]
    public void A_box_s_edge_its_length_in_millimetres_and_inches()
    {
        var bounds = Block.Shape.Bounds();
        Assert.Equal((-20, -15, -10), (bounds.Min.X, bounds.Min.Y, bounds.Min.Z));
        var edge = Edge(Block, Along(40, 0, 0, -15, -10));
        var mm = Measuring.Picks(Block, [edge], Mm, "block");
        Assert.Equal("40 mm", Of(mm, "Length"));
        Assert.StartsWith($"Edge {edge.Index} of block", mm.Title, StringComparison.Ordinal);
        Assert.Null(mm.Mark); // one thing: its highlight is enough
        Assert.Equal("1.574803 in", Of(Measuring.Picks(Block, [edge], Inch, "block"), "Length")); // 40 / 25.4, to six places in inches
    }

    [Fact]
    public void A_box_s_face_its_area_and_its_sides()
    {
        var top = Face(Block, Normal(0, 0, 1));
        var m = Measuring.Picks(Block, [top], Mm, "block");
        Assert.Equal("1200 mm²", Of(m, "Area"));
        Assert.Equal("40 mm × 30 mm", Of(m, "Size"));
        Assert.Contains("flat", m.Title, StringComparison.Ordinal);
        Assert.Equal("1.86 in²", Of(Measuring.Picks(Block, [top], Inch, "block"), "Area")); // 1200 / 645.16
    }

    [Fact]
    public void A_corner_its_position()
    {
        var corner = Corner(Block, p => Near(p.X, 20) && Near(p.Y, 15) && Near(p.Z, 10));
        var m = Measuring.Picks(Block, [corner], Mm, "block");
        var position = m.Readings.Single(r => r.Label == "Position").Figures;
        Assert.Equal(["X", "Y", "Z"], position.Select(f => f.Prefix));
        Assert.Equal(["20 mm", "15 mm", "10 mm"], position.Select(f => f.Text));
        Assert.Contains("(20, 15, 10) mm", m.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cylinder_s_diameter_is_exact_not_its_mesh_s()
    {
        // A cylinder of diameter 12: Kerf's surface, not the triangles the view draws, which fall inside the circle.
        Part pin = new Cylinder(6, 10);
        var side = Face(pin, f => f.GeomType == GeomType.Cylinder);
        var m = Measuring.Picks(pin, [side], Mm, "pin");
        Assert.Equal("12 mm", Of(m, "Diameter"));
        Assert.Equal("6 mm", Of(m, "Radius"));
        Assert.Contains("cylinder", m.Title, StringComparison.Ordinal);

        // The mesh's widest chord is shorter: measuring it would be wrong, and by more than the figures show.
        var mesh = SceneItem.FromMesh("pin", pin.Triangulate());
        var widest = mesh.Points.Max(p => MathF.Sqrt(p.X * p.X + p.Y * p.Y)) * 2;
        Assert.True(widest <= 12.0001f);

        var rim = Edge(pin, e => e.GeomType == GeomType.Circle && Near(e.Center().Z, 5));
        var circle = Measuring.Picks(pin, [rim], Mm, "pin");
        Assert.Equal("12 mm", Of(circle, "Diameter"));
        Assert.Equal("37.6991 mm", Of(circle, "Circumference")); // 12π
        Assert.DoesNotContain(circle.Readings, r => r.Label == "Angle"); // a whole circle has no arc's angle
        Assert.Equal("0.472441 in", Of(Measuring.Picks(pin, [side], Inch, "pin"), "Diameter")); // 12 / 25.4
    }

    [Fact]
    public void An_arc_its_angle()
    {
        // A quarter of a cylinder: its curved edges are quarter circles, 90°.
        Part quarter = new Cylinder(10, 5, arcSize: 90);
        var arc = Edge(quarter, e => e.GeomType == GeomType.Circle);
        var m = Measuring.Picks(quarter, [arc], Mm, "quarter");
        Assert.Equal("90°", Of(m, "Angle"));
        Assert.Equal("20 mm", Of(m, "Diameter"));
        Assert.Equal("15.708 mm", Of(m, "Length")); // 10 × π/2
    }

    // ----- Two things, and the kind of distance each pairing gives

    [Fact]
    public void Two_parallel_faces_their_perpendicular_distance()
    {
        var m = Measuring.Picks(Block, [Face(Block, Normal(0, 0, 1)), Face(Block, Normal(0, 0, -1))], Mm, "block");
        Assert.Equal(Measuring.Perpendicular, m.Readings[0].Label);
        Assert.Equal("20 mm", m.Readings[0].Figures[0].Text);
        Assert.Equal("20 mm apart, parallel", m.Headline);
        var line = Assert.Single(Assert.IsType<Viewer.MeasureMark>(m.Mark).Lines);
        Assert.Equal(20, System.Numerics.Vector3.Distance(line.From, line.To), 4);
        Assert.Equal("0.787402 in", Measuring.Picks(Block, [Face(Block, Normal(0, 0, 1)), Face(Block, Normal(0, 0, -1))], Inch, "block").Readings[0].Figures[0].Text);
    }

    [Fact]
    public void Two_parallel_edges_their_perpendicular_distance()
    {
        var m = Measuring.Picks(Block, [Edge(Block, Along(40, 0, 0, -15, -10)), Edge(Block, Along(40, 0, 0, 15, -10))], Mm, "block");
        Assert.Equal(Measuring.Perpendicular, m.Readings[0].Label);
        Assert.Equal("30 mm", m.Readings[0].Figures[0].Text);
    }

    [Fact]
    public void Two_corners_their_straight_distance_and_its_parts()
    {
        var a = Corner(Block, p => Near(p.X, -20) && Near(p.Y, -15) && Near(p.Z, -10));
        var b = Corner(Block, p => Near(p.X, 20) && Near(p.Y, 15) && Near(p.Z, 10));
        var m = Measuring.Picks(Block, [a, b], Mm, "block");
        Assert.Equal(Measuring.StraightDistance, m.Readings[0].Label);
        Assert.Equal("53.8516 mm", m.Readings[0].Figures[0].Text); // √(40² + 30² + 20²) = √2900
        Assert.Equal(["40 mm", "30 mm", "20 mm"], m.Readings[1].Figures.Select(f => f.Text));
        Assert.Equal(["X", "Y", "Z"], m.Readings[1].Figures.Select(f => f.Prefix));
    }

    [Fact]
    public void A_corner_and_a_face_the_perpendicular_distance_to_its_plane()
    {
        var corner = Corner(Block, p => Near(p.X, 20) && Near(p.Y, 15) && Near(p.Z, 10));
        var m = Measuring.Picks(Block, [corner, Face(Block, Normal(0, 0, -1))], Mm, "block");
        Assert.Equal(Measuring.Perpendicular, m.Readings[0].Label);
        Assert.Equal("20 mm", m.Readings[0].Figures[0].Text);
        // The far side: 40 mm across, square to it.
        var across = Measuring.Picks(Block, [corner, Face(Block, Normal(-1, 0, 0))], Mm, "block");
        Assert.Equal("40 mm", across.Readings[0].Figures[0].Text);
    }

    /// <summary>A plate 60 × 30 × 10 with two holes of diameter 6, 25 apart centre to centre: a bolt pattern.</summary>
    private static Part Plate(double apart = 25) =>
        new Box(60, 30, 10) - new Cylinder(3, 20).Translate(new Vector3D(-apart / 2, 0, 0)) - new Cylinder(3, 20).Translate(new Vector3D(apart / 2, 0, 0));

    [Fact]
    public void Two_holes_centre_to_centre_and_nearest()
    {
        var plate = Plate();
        var left = Face(plate, f => f.GeomType == GeomType.Cylinder && f.Center().X < 0);
        var right = Face(plate, f => f.GeomType == GeomType.Cylinder && f.Center().X > 0);
        var m = Measuring.Picks(plate, [left, right], Mm, "plate");
        Assert.Equal(Measuring.CentreToCentre, m.Readings[0].Label);
        Assert.Equal("25 mm", m.Readings[0].Figures[0].Text);
        Assert.Equal(Measuring.Nearest, m.Readings[1].Label);
        Assert.Equal("19 mm", m.Readings[1].Figures[0].Text); // 25 − 3 − 3, rim to rim
        Assert.Equal("25 mm centre to centre", m.Headline);
        // Drawn between the axes.
        var line = Assert.Single(Assert.IsType<Viewer.MeasureMark>(m.Mark).Lines);
        Assert.Equal(25, System.Numerics.Vector3.Distance(line.From, line.To), 4);
        Assert.Equal(0, MathF.Abs(line.From.Y) + MathF.Abs(line.To.Y), 4);

        // The same by the holes' rims, circular edges on the top face.
        var leftRim = Edge(plate, e => e.GeomType == GeomType.Circle && e.Center().X < 0 && Near(e.Center().Z, 5));
        var rightRim = Edge(plate, e => e.GeomType == GeomType.Circle && e.Center().X > 0 && Near(e.Center().Z, 5));
        var rims = Measuring.Picks(plate, [leftRim, rightRim], Mm, "plate");
        Assert.Equal(Measuring.CentreToCentre, rims.Readings[0].Label);
        Assert.Equal("25 mm", rims.Readings[0].Figures[0].Text);
        // A rim and the other hole's wall, too.
        Assert.Equal("25 mm", Measuring.Picks(plate, [leftRim, right], Mm, "plate").Readings[0].Figures[0].Text);
    }

    [Fact]
    public void Two_holes_an_inch_apart_in_an_inch_document()
    {
        var plate = Plate(25.4);
        var holes = plate.Faces().Select((f, i) => (f, i)).Where(p => p.f.GeomType == GeomType.Cylinder).Select(p => new ElementRef("x", ElementKind.Face, p.i)).ToList();
        var m = Measuring.Picks(plate, holes, Inch, "plate");
        Assert.Equal("1 in", m.Readings[0].Figures[0].Text);
        Assert.Equal("1 in centre to centre", m.Headline);
    }

    [Fact]
    public void A_hole_and_a_side_the_distance_from_its_axis()
    {
        var plate = Plate();
        var left = Face(plate, f => f.GeomType == GeomType.Cylinder && f.Center().X < 0);
        var m = Measuring.Picks(plate, [left, Face(plate, Normal(-1, 0, 0))], Mm, "plate");
        Assert.Equal(Measuring.FromAxis, m.Readings[0].Label);
        Assert.Equal("17.5 mm", m.Readings[0].Figures[0].Text); // the side at x = −30, the axis at x = −12.5
    }

    /// <summary>A wedge whose sloping face meets its base at 60°: 20 high, so it leans in 20 / tan 60° along X.</summary>
    private static Part Wedge() => new Kerf.Modeling.Wedge(40, 20, 30, 20 / Math.Tan(Math.PI / 3), 0, 40, 30);

    [Fact]
    public void Two_faces_at_60_degrees_their_angle_as_seen_and_the_other_way()
    {
        var wedge = Wedge();
        var baseFace = Face(wedge, Normal(0, -1, 0));
        var slope = Face(wedge, f => f.GeomType == GeomType.Plane && f.NormalAt() is var n && n.X < -0.1 && n.Y > 0.1);
        var m = Measuring.Picks(wedge, [baseFace, slope], Mm, "wedge");
        Assert.Equal(Measuring.AngleBetween, m.Readings[0].Label);
        Assert.Equal(["60°", "120°"], m.Readings[0].Figures.Select(f => f.Text));
        Assert.Equal(Measuring.Nearest, m.Readings[1].Label);
        Assert.Equal("0 mm", m.Readings[1].Figures[0].Text); // they meet
        // Drawn as an arc, with its value on it.
        var arc = Assert.IsType<Viewer.MeasureMark>(m.Mark);
        Assert.Equal("60°", arc.Label);
        Assert.True(arc.Lines.Count(l => !l.Dashed) >= 16);
    }

    [Fact]
    public void Two_straight_edges_not_parallel_their_angle()
    {
        var m = Measuring.Picks(Block, [Edge(Block, Along(40, 0, 0, -15, -10)), Edge(Block, e => e.GeomType == GeomType.Line &&
            new Vector3D(e.StartPoint(), e.EndPoint()) is var d && Near(Math.Abs(d.Z), 20) && Near(e.Center().X, -20) && Near(e.Center().Y, -15))], Mm, "block");
        Assert.Equal(Measuring.AngleBetween, m.Readings[0].Label);
        Assert.Equal("90°", m.Readings[0].Figures[0].Text);
    }

    [Fact]
    public void Otherwise_the_nearest_distance()
    {
        // A sphere's face and a box's: nothing more to say than how near they come.
        Part ball = new Sphere(5);
        var both = (ball + new Box(4, 4, 4).Translate(new Vector3D(20, 0, 0)));
        var sphere = Face(both, f => f.GeomType == GeomType.Sphere);
        var side = Face(both, Normal(-1, 0, 0));
        var m = Measuring.Picks(both, [sphere, side], Mm, "both");
        Assert.Equal(Measuring.Nearest, m.Readings[0].Label);
        Assert.Equal("13 mm", m.Readings[0].Figures[0].Text); // the box's near side at x = 18, the ball's at x = 5
    }

    // ----- Several, and the whole

    [Fact]
    public void Several_their_totals_and_the_box_round_them()
    {
        var top = Block.Edges().Select((e, i) => (e, i)).Where(p => Near(p.e.Center().Z, 10)).Select(p => new ElementRef("x", ElementKind.Edge, p.i)).ToList();
        var m = Measuring.Picks(Block, top, Mm, "block");
        Assert.Equal("140 mm", Of(m, "4 edges, in all")); // 40 + 30 + 40 + 30
        Assert.Equal(["40 mm", "30 mm", "0 mm"], m.Readings.Single(r => r.Label == "The box round them").Figures.Select(f => f.Text));
    }

    [Fact]
    public void The_whole_shape_its_size_volume_and_area()
    {
        var m = Measuring.Overall(Block, Mm, "block");
        Assert.Equal("40 × 30 × 20 mm", m.Headline);
        Assert.Equal(["40 mm", "30 mm", "20 mm"], m.Readings[0].Figures.Select(f => f.Text));
        Assert.Equal("24000 mm³", Of(m, "Volume"));
        Assert.Equal("5200 mm²", Of(m, "Area")); // 2 × (1200 + 800 + 600)
        var inches = Measuring.Overall(new Box(50.8, 25.4, 12.7), Inch, "block");
        Assert.Equal("2 × 1 × 0.5 in", inches.Headline);
        Assert.Equal("1 in³", Of(inches, "Volume"));
    }

    [Fact]
    public void A_pick_the_shape_hasnt_got_is_said_not_measured()
    {
        var m = Measuring.Picks(Block, [new ElementRef("x", ElementKind.Face, 99)], Mm, "block");
        Assert.NotNull(m.Problem);
        Assert.Empty(m.Readings);
        Assert.Contains("pick again", m.Problem, StringComparison.Ordinal);
    }
}
