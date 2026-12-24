using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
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

    private static Func<Face, bool> Normal(double x, double y, double z) => f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n &&
                                                                                 Near(n.X, x) && Near(n.Y, y) && Near(n.Z, z);

    private static Func<Edge, bool> Along(double x, double y, double z, double atY, double atZ) => e => e.GeometryKind == GeometryKind.Line &&
        new Vector3D(e.StartPoint(), e.EndPoint()) is var d && Near(Math.Abs(d.X), x) && Near(Math.Abs(d.Y), y) && Near(Math.Abs(d.Z), z) &&
        Near(e.Center().Y, atY) && Near(e.Center().Z, atZ);

    private static string Of(Measurement m, string label) => string.Join(" × ", m.Readings.Single(r => r.Label == label).Figures.Select(f => f.Text));

    // ----- One thing

    [Fact]
    public void A_box_s_edge_its_length_in_millimetres_and_inches()
    {
        var bounds = Block.Shape.Bounds().Value;
        Assert.Equal((-20, -15, -10), (bounds.Minimum.X, bounds.Minimum.Y, bounds.Minimum.Z));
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
        var side = Face(pin, f => f.GeometryKind == GeometryKind.Cylinder);
        var m = Measuring.Picks(pin, [side], Mm, "pin");
        Assert.Equal("12 mm", Of(m, "Diameter"));
        Assert.Equal("6 mm", Of(m, "Radius"));
        Assert.Contains("cylinder", m.Title, StringComparison.Ordinal);

        // The view's mesh has its corners on the surface but its flat triangles cut inside it: halfway along a triangle's
        // side between two corners on the rim it is nearer the axis than 6. Measured across those flats, as anything
        // working from the mesh would, the cylinder is narrower than 12, by far more than the figures' places; the
        // measurement above is exact because it isn't taken from the mesh.
        var mesh = SceneItem.FromMesh("pin", pin.Triangulate());
        float Radius(uint v) => MathF.Sqrt(mesh.Vertices[v * SceneItem.VertexStride] * mesh.Vertices[v * SceneItem.VertexStride] +
                                           mesh.Vertices[v * SceneItem.VertexStride + 1] * mesh.Vertices[v * SceneItem.VertexStride + 1]);
        System.Numerics.Vector3 At(uint v) => new(mesh.Vertices[v * SceneItem.VertexStride], mesh.Vertices[v * SceneItem.VertexStride + 1], mesh.Vertices[v * SceneItem.VertexStride + 2]);
        var onRim = new List<float>();
        for (var t = 0; t < mesh.Indices.Length; t += 3)
        {
            foreach (var (a, b) in new[] { (mesh.Indices[t], mesh.Indices[t + 1]), (mesh.Indices[t + 1], mesh.Indices[t + 2]), (mesh.Indices[t + 2], mesh.Indices[t]) })
            {
                if (MathF.Abs(Radius(a) - 6) < 1e-3f && MathF.Abs(Radius(b) - 6) < 1e-3f && System.Numerics.Vector3.Distance(At(a), At(b)) > 1e-3f)
                {
                    var middle = (At(a) + At(b)) / 2;
                    onRim.Add(MathF.Sqrt(middle.X * middle.X + middle.Y * middle.Y));
                }
            }
        }

        Assert.NotEmpty(onRim);
        Assert.Equal(12, 2 * Enumerable.Range(0, mesh.Vertices.Length / SceneItem.VertexStride).Max(v => Radius((uint)v)), 3); // its corners: on the surface
        Assert.True(2 * onRim.Min() < 11.99f, $"Across the mesh's flats it is {2 * onRim.Min()}, not less than 12 as expected.");

        var rim = Edge(pin, e => e.GeometryKind == GeometryKind.Circle && Near(e.Center().Z, 5));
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
        Part quarter = new Cylinder(10, 5, sweepAngle: Angle.FromDegrees(90));
        var arc = Edge(quarter, e => e.GeometryKind == GeometryKind.Circle);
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
        new Box(60, 30, 10) - new Cylinder(3, 20).Translated(new Vector3D(-apart / 2, 0, 0)) - new Cylinder(3, 20).Translated(new Vector3D(apart / 2, 0, 0));

    [Fact]
    public void Two_holes_centre_to_centre_and_nearest()
    {
        var plate = Plate();
        var left = Face(plate, f => f.GeometryKind == GeometryKind.Cylinder && f.Center().X < 0);
        var right = Face(plate, f => f.GeometryKind == GeometryKind.Cylinder && f.Center().X > 0);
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
        var leftRim = Edge(plate, e => e.GeometryKind == GeometryKind.Circle && e.Center().X < 0 && Near(e.Center().Z, 5));
        var rightRim = Edge(plate, e => e.GeometryKind == GeometryKind.Circle && e.Center().X > 0 && Near(e.Center().Z, 5));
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
        var holes = plate.Faces().Select((f, i) => (f, i)).Where(p => p.f.GeometryKind == GeometryKind.Cylinder).Select(p => new ElementRef("x", ElementKind.Face, p.i)).ToList();
        var m = Measuring.Picks(plate, holes, Inch, "plate");
        Assert.Equal("1 in", m.Readings[0].Figures[0].Text);
        Assert.Equal("1 in centre to centre", m.Headline);
    }

    [Fact]
    public void A_hole_and_a_side_the_distance_from_its_axis()
    {
        var plate = Plate();
        var left = Face(plate, f => f.GeometryKind == GeometryKind.Cylinder && f.Center().X < 0);
        var m = Measuring.Picks(plate, [left, Face(plate, Normal(-1, 0, 0))], Mm, "plate");
        Assert.Equal(Measuring.FromAxis, m.Readings[0].Label);
        Assert.Equal("17.5 mm", m.Readings[0].Figures[0].Text); // the side at x = −30, the axis at x = −12.5
    }

    /// <summary>A wedge whose sloping face meets its base at 60°: 20 high, so it leans in 20 / tan 60° along X.</summary>
    private static Part Wedge() => new Kerf.Modeling.Wedge(40, 20, 30, (20 / Math.Tan(Math.PI / 3), 0), (40, 30));

    [Fact]
    public void Two_faces_at_60_degrees_their_angle_as_seen_and_the_other_way()
    {
        var wedge = Wedge();
        var baseFace = Face(wedge, Normal(0, -1, 0));
        var slope = Face(wedge, f => f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && n.X < -0.1 && n.Y > 0.1);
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
        var m = Measuring.Picks(Block, [Edge(Block, Along(40, 0, 0, -15, -10)), Edge(Block, e => e.GeometryKind == GeometryKind.Line &&
            new Vector3D(e.StartPoint(), e.EndPoint()) is var d && Near(Math.Abs(d.Z), 20) && Near(e.Center().X, -20) && Near(e.Center().Y, -15))], Mm, "block");
        Assert.Equal(Measuring.AngleBetween, m.Readings[0].Label);
        Assert.Equal("90°", m.Readings[0].Figures[0].Text);
    }

    [Fact]
    public void Otherwise_the_nearest_distance()
    {
        // A sphere's face and a box's: nothing more to say than how near they come.
        Part ball = new Sphere(5);
        var both = (ball + new Box(4, 4, 4).Translated(new Vector3D(20, 0, 0)));
        var sphere = Face(both, f => f.GeometryKind == GeometryKind.Sphere);
        var side = Face(both, Normal(-1, 0, 0));
        var m = Measuring.Picks(both, [sphere, side], Mm, "both");
        Assert.Equal(Measuring.Nearest, m.Readings[0].Label);
        Assert.Equal("13 mm", m.Readings[0].Figures[0].Text); // the box's near side at x = 18, the ball's at x = 5
    }

    [Fact]
    public void Inches_to_six_places_read_back_exactly_down_to_a_sixty_fourth()
    {
        // 1/64 in is 0.015625 in: six places hold it whole. 1/128 in (0.0078125 in) needs seven, so it's rounded like any
        // length, to the even last place.
        Part sixtyFourth = new Box(25.4 / 64, 10, 10);
        Assert.Equal("0.015625 in", Of(Measuring.Picks(sixtyFourth, [Edge(sixtyFourth, Along(25.4 / 64, 0, 0, -5, -5))], Inch, "x"), "Length"));
        Part hundredTwentyEighth = new Box(25.4 / 128, 10, 10);
        Assert.Equal("0.007812 in", Of(Measuring.Picks(hundredTwentyEighth, [Edge(hundredTwentyEighth, Along(25.4 / 128, 0, 0, -5, -5))], Inch, "x"), "Length"));
    }

    /// <summary>A block with a bore along X, 6 across, opened out to 10 across for its last 10: two holes on one axis
    /// lying on their side, where neither has a top.</summary>
    private static Part Counterbored()
    {
        Part bore = new Cylinder(3, 80).Rotated(Axis3D.YAxis, Angle.FromDegrees(90));
        Part wider = new Cylinder(5, 20).Rotated(Axis3D.YAxis, Angle.FromDegrees(90)).Translated(new Vector3D(30, 0, 0));
        return new Box(60, 30, 30) - bore - wider;
    }

    [Fact]
    public void Two_holes_on_one_axis_say_so_with_no_distance_along_it_from_a_face_whose_place_on_it_is_arbitrary()
    {
        var part = Counterbored();
        var narrow = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 3));
        var wide = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 5));
        var m = Measuring.Picks(part, [narrow, wide], Mm, "block");
        Assert.Equal(Measuring.SharedAxis, m.Readings[0].Label);
        Assert.Empty(m.Readings[0].Figures); // no figure whose meaning the maker can't know
        Assert.Equal(["6 mm", "10 mm"], m.Readings.Single(r => r.Label == "Diameters").Figures.Select(f => f.Text));
        Assert.Equal("2 mm", Of(m, Measuring.Nearest)); // 5 − 3, at the step between them
        Assert.DoesNotContain(m.Readings, r => r.Label is Measuring.CentreToCentre or "Along the axis");
    }

    [Fact]
    public void Two_circles_on_one_axis_the_distance_between_their_planes()
    {
        // The narrow bore's two rims: where it enters (x = −30) and where it opens out (x = 20). A circle lies in one plane,
        // so this is well defined whichever way the axis points.
        var part = Counterbored();
        var entry = Edge(part, e => e.GeometryKind == GeometryKind.Circle && Near(e.Radius!.Value, 3) && Near(e.Center().X, -30));
        var step = Edge(part, e => e.GeometryKind == GeometryKind.Circle && Near(e.Radius!.Value, 3) && Near(e.Center().X, 20));
        var m = Measuring.Picks(part, [entry, step], Mm, "block");
        Assert.Equal(Measuring.BetweenCircles, m.Readings[0].Label);
        Assert.Equal("50 mm", m.Readings[0].Figures[0].Text);
        var line = Assert.Single(Assert.IsType<Viewer.MeasureMark>(m.Mark).Lines);
        Assert.Equal(50, System.Numerics.Vector3.Distance(line.From, line.To), 4);
    }

    // ----- Pins found again in a changed shape

    private static Views.Pin PinOn(ModelShape shape, params (int Index, Shape Element)[] picks) =>
        new(1, new Core.Graphs.NodeId("x"), [.. picks.Select(p => new ElementRef("x", ElementKind.Face, p.Index))], [.. picks.Select(p => p.Element)], shape,
            Measurement.Cannot("t", "t"), Views.PinState.Current);

    [Fact]
    public void A_box_made_taller_is_followed_by_number_and_said_to_be()
    {
        Part before = new Box(40, 30, 20);
        Part after = new Box(40, 30, 24);
        var found = Views.ViewMeasures.Refind(PinOn(before, (0, before.Faces()[0]), (1, before.Faces()[1])), after);
        Assert.NotNull(found);
        Assert.Equal([0, 1], found.Value.Picks.Select(p => p.Index));
        Assert.True(found.Value.Followed);
    }

    [Fact]
    public void Picks_found_again_under_new_numbers_are_kept_in_order()
    {
        // Both faces are the very same faces in the new shape, under numbers in the other order: kept sorted, as a fresh
        // pick is, each with its own element, so the pin is the same measurement as picking them again.
        Part was = new Box(40, 30, 20);
        Part now = new Box(40, 30, 20);
        var found = Views.ViewMeasures.Refind(PinOn(was, (0, now.Faces()[3]), (1, now.Faces()[0])), now);
        Assert.NotNull(found);
        Assert.Equal([0, 3], found.Value.Picks.Select(p => p.Index));
        Assert.True(found.Value.Elements[0].IsSame(now.Faces()[0]));
        Assert.True(found.Value.Elements[1].IsSame(now.Faces()[3]));
    }

    [Fact]
    public void A_failed_measurement_is_titled_as_what_it_measured()
    {
        Measurement Throws() => throw new InvalidOperationException("no");
        Assert.Equal("Size of plate (node 1)", Views.ViewMeasures.Safely([], "plate (node 1)", Settings.Default, Throws).Title);
        Assert.Equal("Picks on plate (node 1)", Views.ViewMeasures.Safely([new("1", ElementKind.Face, 0)], "plate (node 1)", Settings.Default, Throws).Title);
    }

    [Fact]
    public void Two_picks_that_would_land_on_one_face_are_not_found()
    {
        // The first pick's face is the very same face in the new shape, but under the second's number; the second was
        // made afresh. Following it by its number would put both on one face, and its number is in doubt anyway.
        Part now = new Box(40, 30, 20);
        Part was = new Box(40, 30, 20);
        Assert.Null(Views.ViewMeasures.Refind(PinOn(was, (0, now.Faces()[1]), (1, was.Faces()[1])), now));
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
        Assert.Contains(HowSure.AddedUp, m.Sure);
        var inches = Measuring.Overall(new Box(50.8, 25.4, 12.7), Inch, "block");
        Assert.Equal("2 × 1 × 0.5 in", inches.Headline);
        Assert.Equal("1 in³", Of(inches, "Volume"));
    }

    [Fact]
    public void A_volume_and_area_Kerf_cant_confirm_are_measured_unconfirmed_and_said_why()
    {
        // Kerf's own switch for its tests (MeasureOperations.s_confirmNothing, thread-static): every confirmation on this
        // thread fails, as on NIST CTC-02's face 369. Measure said "Kerf couldn't measure the block", with no size at all.
        var m = Kerf.Swarf.Tests.KerfConfirmsNothing.While(() => Measuring.Overall(new Box(40, 30, 20), Mm, "block"));

        Assert.Null(m.Problem);
        Assert.Equal("40 × 30 × 20 mm", m.Headline);
        Assert.Equal("24000 mm³ (unconfirmed)", Of(m, "Volume"));
        Assert.Equal("5200 mm² (unconfirmed)", Of(m, "Area"));
        Assert.DoesNotContain(HowSure.AddedUp, m.Sure); // it isn't so of these
        Assert.Contains(m.Warnings, w => w.StartsWith("Kerf couldn't confirm this volume to 1 part in 1,000,000", StringComparison.Ordinal));
        Assert.Contains(m.Warnings, w => w.StartsWith("Kerf couldn't confirm this area to 1 part in 1,000,000", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pick_the_shape_hasnt_got_is_said_not_measured()
    {
        var m = Measuring.Picks(Block, [new ElementRef("x", ElementKind.Face, 99)], Mm, "block");
        Assert.NotNull(m.Problem);
        Assert.Empty(m.Readings);
        Assert.Contains("pick again", m.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nearest_distance_Kerf_couldnt_prove_says_so_with_the_least_it_may_be()
    {
        // A Ø5.8 peg in a Ø6 hole through a plate, tilted by 1e-5 rad: Kerf finds the two 0.0999 apart and can't prove the
        // least (Kerf 0.10.0-offline.7), which may be as little as 0.0993. The figure is given as found, never as proved.
        Part part = new Box(20, 20, 10) - new Cylinder(3, 30) + new Cylinder(2.9, 20).Rotated(Axis3D.XAxis, Angle.FromDegrees(0.000573));
        var hole = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 3));
        var peg = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 2.9));
        var m = Measuring.Picks(part, [hole, peg], Mm, "parts");
        var nearest = m.Readings.Single(r => r.Label == Measuring.Nearest);
        Assert.StartsWith("0.0999", nearest.Figures[0].Text, StringComparison.Ordinal);
        Assert.StartsWith(Measuring.NotProved + "; the nearest may be as little as 0.099", nearest.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nearest_distance_Kerf_proved_says_nothing_more()
    {
        Part part = new Box(20, 20, 10) - new Cylinder(3, 30) + new Cylinder(2.9, 20);
        var hole = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 3));
        var peg = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 2.9));
        var m = Measuring.Picks(part, [hole, peg], Mm, "parts");
        Assert.DoesNotContain(m.Readings, r => r.Note?.Contains(Measuring.NotProved, StringComparison.Ordinal) == true);
        Assert.Equal("0.1 mm", Of(m, Measuring.Nearest));
    }

    [Fact]
    public void A_nearest_distance_Kerf_warned_inexact_is_unproved_and_says_the_warning()
    {
        // Kerf 0.10.0-offline.8 may keep an approximation past its tolerance in any watched result, its distance among them
        // (forced here, as no ordinary case meets it): the figure is then not proved the nearest, and the warning is said.
        Part part = new Box(20, 20, 10) - new Cylinder(3, 30) + new Cylinder(2.9, 20);
        var hole = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 3));
        var peg = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 2.9));
        using (Core.Values.KerfSeam.Adding(Kerf.Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words.").WithValue("largest", 0.001).WithValue("tolerance", 1e-7)))
        {
            var m = Measuring.Picks(part, [hole, peg], Mm, "parts");
            var nearest = m.Readings.Single(r => r.Label == Measuring.Nearest);
            // Measured through the approximation, the figure is only about the distance: nothing claimed of the nearest.
            Assert.Equal(Measuring.Approximate, nearest.Note);
            Assert.DoesNotContain("at most", m.Headline, StringComparison.Ordinal);
            Assert.StartsWith("Kerf kept an approximation in the measurement", Assert.Single(m.Warnings), StringComparison.Ordinal);
            // Every figure taken from the two points Kerf found is "about": the reading, and the label on the view's line
            // between them.
            Assert.Equal("about 0.1 mm", m.Mark!.Label);
            Assert.All(m.Readings.Where(r => r.Figures.Any(f => f.Text == nearest.Figures[0].Text)), r => Assert.Equal(Measuring.Approximate, r.Note));
        }

        // Plain, the line's label is the figure alone.
        Assert.Equal("0.1 mm", Measuring.Picks(part, [hole, peg], Mm, "parts").Mark!.Label);
    }

    [Fact]
    public void A_nearest_distance_Kerf_couldnt_prove_labels_its_line_at_most()
    {
        Part part = new Box(20, 20, 10) - new Cylinder(3, 30) + new Cylinder(2.9, 20).Rotated(Axis3D.XAxis, Angle.FromDegrees(0.000573));
        var hole = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 3));
        var peg = Face(part, f => f.GeometryKind == GeometryKind.Cylinder && f.Radius is { } r && Near(r, 2.9));
        var m = Measuring.Picks(part, [hole, peg], Mm, "parts");
        // The plate is 10 thick about the origin and the peg turned θ = 1.0001e-5 rad about X through it, so the faces are
        // nearest at the hole's rims, 3 cos θ − 5 sin θ − 2.9 = 0.09994999 apart: half a last place over 0.0999 (and a hair
        // under 0.09995), which Kerf finds. "0.0999 mm" to the nearest is the reading as found; said "at most", a bound, it
        // is rounded up, "0.1 mm", never "0.0999 mm", which would be under what Kerf found; and the line's label gives the
        // found figure beside its bound, so the two figures read as one distance.
        var faces = ((ModelShape)part).Faces();
        var found = Core.Operations.Distances.Between((Shape)faces[hole.Index], (Shape)faces[peg.Index], cancellationToken: TestContext.Current.CancellationToken).Apart!.Value.Found;
        var theta = 0.000573 * Math.PI / 180;
        Assert.Equal(3 * Math.Cos(theta) - 5 * Math.Sin(theta) - 2.9, found, 1e-9);
        Assert.InRange(found, 0.0999, 0.09995);
        Assert.Equal("0.0999 mm", Of(m, Measuring.Nearest));
        Assert.Equal("at most 0.1 mm (found 0.0999 mm)", m.Mark!.Label);
        // A headline made of the nearest distance (a pair with no geometry of its own to say) says the same.
        Assert.Equal("at most 0.1 mm nearest (found 0.0999 mm)", Measuring.NearestHeadline(Mm, found, Measuring.Unproved));
        Assert.Equal("at most 0.0999 mm nearest", Measuring.NearestHeadline(Mm, 0.0999, Measuring.Unproved));
        Assert.Equal("0.0999 mm nearest", Measuring.NearestHeadline(Mm, 0.09994999, null));
        Assert.Equal(m.Mark!.Label, Measuring.NearestLabel(Mm, found, Measuring.Unproved));
    }

    [Fact]
    public void A_bound_measure_says_is_rounded_to_its_safe_side_in_either_unit()
    {
        // Check fit's M5 bolt 5e-5 mm aside: Kerf finds it 0.09984265097576354 mm off and can't prove the nearest, so the
        // figure is a most. To the nearest it is 0.0998, under what Kerf found; "at most" rounds it up, "as little as" down.
        const double found = 0.09984265097576354;
        Assert.Equal("0.0998 mm", Measuring.Length(Mm, found));
        Assert.Equal("0.0999 mm", Measuring.MostLength(Mm, found));
        Assert.Equal("0.0998 mm", Measuring.LeastLength(Mm, found));
        // In inches, 0.0039308130 in, at six places.
        Assert.Equal("0.003931" + Inch.Length.Written, Measuring.MostLength(Inch, found));
        Assert.Equal("0.00393" + Inch.Length.Written, Measuring.LeastLength(Inch, found));
        // Core's rule: never across the next place, however near; a figure on the places is said as it is.
        Assert.Equal("0.1001 mm", Measuring.MostLength(Mm, 0.1 + 1e-12));
        Assert.Equal("0.0999 mm", Measuring.LeastLength(Mm, 0.1 - 1e-10));
        Assert.Equal("0.1 mm", Measuring.MostLength(Mm, 0.1));
        Assert.Equal("0.1 mm", Measuring.LeastLength(Mm, 0.1));
    }

    [Fact]
    public void Two_corners_figures_are_their_own_points_not_kerfs_found_ones()
    {
        // Two corners' straight distance and its figures along each axis are of the corners' own vertices, which no
        // approximation moves, so they stay plain; the distance's warning is still said beside them.
        var a = Corner(Block, p => Near(p.X, -20) && Near(p.Y, -15) && Near(p.Z, -10));
        var b = Corner(Block, p => Near(p.X, 20) && Near(p.Y, 15) && Near(p.Z, 10));
        var plain = Measuring.Picks(Block, [a, b], Mm, "the block");
        using (Core.Values.KerfSeam.Adding(Kerf.Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words.").WithValue("largest", 0.001).WithValue("tolerance", 1e-7)))
        {
            var m = Measuring.Picks(Block, [a, b], Mm, "the block");
            static string Said(Reading r) => $"{r.Label}: {string.Join(", ", r.Figures.Select(f => $"{f.Prefix} {f.Text}"))} ({r.Note})";
            Assert.Equal(plain.Readings.Select(Said), m.Readings.Select(Said));
            Assert.Contains(m.Readings, r => r.Label == "Along each axis");
            Assert.Equal(plain.Headline, m.Headline);
            Assert.StartsWith("Kerf kept an approximation in the measurement", Assert.Single(m.Warnings), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_measure_that_failed_where_whose_fault_cant_be_told_says_so_never_Swarfs_or_Kerfs_alone()
    {
        // A build that can't read the frames (the web app compiled ahead of time) says a failed measure may be a fault in
        // Swarf or Kerf, or Kerf refusing it, with what was thrown and its code for Report a problem…, never Swarf's alone
        // nor "not a problem with your model".
        Exception thrown;
        try
        {
            throw new InvalidOperationException("Thrown somewhere.");
        }
        catch (InvalidOperationException e)
        {
            thrown = e;
        }

        Assert.StartsWith("Swarf couldn't measure the box: a fault in Swarf's own code", Measuring.CouldntMeasure(thrown, "the box", NumberUnit.Millimetre), StringComparison.Ordinal);
        using (Core.KerfFaults.DroppingFrames())
        {
            var said = Measuring.CouldntMeasure(thrown, "the box", NumberUnit.Millimetre);
            Assert.Equal("Swarf couldn't measure the box. Swarf can't tell whether this is a fault in Swarf or Kerf, or Kerf refusing it: Thrown somewhere. (swarf.measure-fault-unknown)", said);
            Assert.Equal(Core.Operations.Volumes.UnknownFault, FaultCodes.In(said));
        }
    }
}
