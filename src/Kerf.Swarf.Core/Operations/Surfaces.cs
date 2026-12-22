using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a surface (docs/kerf-features.md, step 13) as one piece of code, which the nodes run and the C# export writes
/// into the class it exports (C9: it runs without Swarf), so the graph and the code can't disagree. Between the markers only
/// Kerf, System and LINQ are used, and every type is written as the exported file's usings find it.
/// <para>
/// The loft and the thickening are Kerf's. What is Swarf's: what each item of the list is as a section; that a surface which
/// closes on itself is refused, as it encloses a space and was meant for a solid; and that a surface with a corner in it is
/// thickened only to the side where its thickness meets there, as Kerf thickens it face by face and leaves the other open.
/// </para>
/// </summary>
public static class Surfaces
{
    /// <summary>A surface that closes on itself: nothing open round it, so it encloses a space.</summary>
    public const string Closed = "swarf.surface-closed";

    /// <summary>A surface thickened to the outside of a corner between two of its faces, which would leave a gap there.</summary>
    public const string CornerOpen = "swarf.thicken-corner-open";

    /// <summary>The warning of a surface thickened so far that two of its walls run into each other.</summary>
    public const string WallsMeet = "swarf.thicken-walls-meet";

    // <exported>
    // Two faces that turn by less than this where they meet have no corner there: ten times what Kerf holds a smooth join to.
    private const double Smooth = 1e-4;

    /// <summary>The surface through a list's items, as the exported code makes it: Kerf's warnings and Swarf's kept.</summary>
    public static Assembly Made(System.Collections.Generic.IEnumerable<object> items, ModelLoftOptions options, bool named = false) =>
        new((Shape)Loft([.. items], options, named));

    /// <summary>The surface through a list's items: Kerf's loft through curves, which are the sections' edges alone.</summary>
    /// <param name="named">Join corners is At named points.</param>
    public static Shell Loft(System.Collections.Generic.IReadOnlyList<object> items, ModelLoftOptions options, bool named = false)
    {
        var sections = SectionsOf(items);
        var open = sections.Any(s => s.Type != ShapeKind.Vertex && !IsClosed(s));
        if (open && options.CornerPairing == CornerPairing.DrawingOrder)
        {
            // An open curve in drawing order runs from the end it was drawn from: Kerf is told where, one for each section.
            options = options with { Seams = [.. sections.Select(s => new SectionPoint.Near(StartOf(s)))] };
        }

        if (named)
        {
            options = AtNames(items, sections, options, open);
        }

        var lofted = Warned.Value(Lofted(sections, options));
        Warned.Keep([.. Lofts.Held(lofted.Report, sections),
            .. named || items.Where((_, n) => sections[n].Type != ShapeKind.Vertex).Any(i => i is not Sketch) ? [] : Lofts.Unjoined(items, sections)]);
        if (lofted.Surface.Shells() is not [var shell])
        {
            throw new Refused("swarf.surface-apart", "The loft made more than one surface, so it was refused.", "Please report it, with the file.");
        }

        // Closed all round, it encloses a space, and a surface where a solid was meant is a part with nothing in it.
        if (BoundaryOf(shell).Count == 0)
        {
            throw new Refused("swarf.surface-closed", "The surface closes on itself all round, so it encloses a space, as a solid does.",
                "Use Loft for a solid of it; or leave an end open, by a closed curve first or last in place of a point.");
        }

        return shell;
    }

    // Kerf's loft, a direction that points back turned round, as a solid's is (Lofts.Lofted): a line gives no way along it.
    private static global::Kerf.Result<LoftedSurface> Lofted(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, int turned = 0)
    {
        Lofts.PointEnds(sections, options);
        var result = SurfaceLoft(sections, options);
        return turned < 2 && Lofts.TurnedRound(result.Diagnostics, options) is { } round ? Lofted(sections, round, turned + 1) : result;
    }

    /// <summary>What Kerf is given for a list's items: one run of curves each, or a point (a vector, or a sketch of one point
    /// alone) first or last; refused by its place in the list where it is neither.</summary>
    public static System.Collections.Generic.List<Shape> SectionsOf(System.Collections.Generic.IReadOnlyList<object> items)
    {
        if (items.Count < 2)
        {
            throw new Refused("swarf.loft", $"A surface loft needs at least two sections; the list has {items.Count}.",
                "Put the curves to loft through in the list's block, in order, each where it belongs.");
        }

        var sections = items.Select((item, n) => item switch
        {
            Vector3D v => PointAt(new Point3D(v.X, v.Y, v.Z)),
            Point3D p => PointAt(p),
            Sketch s when s.Faces().Count == 0 && s.Edges().Count == 0 && s.Vertices() is [var only] => PointAt(only.Center()),
            Sketch s => OfSketch(s, n + 1),
            System.Collections.Generic.IEnumerable<Curve> curves => OneRun(SpaceCurves.Path(curves), n + 1),
            // Edges picked on a shape, which go in a list with the shape they are of.
            System.ValueTuple<ModelShape, ShapeList<Edge>> picked => OneRun(SpaceCurves.Path(picked.Item2.Cast<IShape1D>()), n + 1),
            _ => throw new Refused("swarf.wrong-argument", $"Sections must all be curves (sketches of them, curve nodes, or edges picked on a solid), or a point first or last; section {n + 1} is none of them.",
                "Take it out of the list, or draw its curve as a sketch. For a solid through closed shapes, use Loft."),
        }).ToList();
        for (var n = 1; n < sections.Count - 1; n++)
        {
            if (sections[n].Type == ShapeKind.Vertex)
            {
                throw new Refused("swarf.loft", $"Section {n + 1} is a point, and a loft can close to a point only at its first or last section.",
                    "Move the point to the start or the end of the list, or make two lofts that meet at it.");
            }
        }

        if (sections.All(s => s.Type == ShapeKind.Vertex))
        {
            throw new Refused("swarf.loft", "Both sections are points, so there is nothing to loft: at least one must be a curve.", "Add a curve between the two points.");
        }

        return sections;
    }

    // A sketch's one run of curves: its open curves end to end, or the outline of its one shape.
    private static Shape OfSketch(Sketch sketch, int number)
    {
        var faces = sketch.Faces();
        var bounding = faces.SelectMany(f => f.Edges()).ToList();
        var loose = sketch.Edges().Where(e => !bounding.Any(b => b.IsSame(e))).ToList();
        if (loose.Count > 0 && faces.Count > 0)
        {
            throw new Refused("swarf.loft", $"Section {number} has open curves and a closed shape in it, and a surface goes through one or the other.", "Draw each in a sketch of its own.");
        }

        if (loose.Count > 0)
        {
            return OneRun(SpaceCurves.Path(loose.Cast<IShape1D>()), number);
        }

        return faces.Count switch
        {
            0 => throw new Refused("swarf.loft", $"Section {number} is an empty sketch, so there's nothing to loft through.", "Draw a curve in it: lines, arcs or splines joined end to end."),
            1 when faces[0].InnerWires().Count == 0 => (Shape)Warned.Value(faces[0].OuterWire()),
            1 => throw new Refused("swarf.loft", $"Section {number} has a hole in it, and a surface goes through one run of curves at each section.", "Take the hole out; or use Loft, which makes a solid with a hole through it."),
            _ => throw new Refused("swarf.loft", $"Section {number} has {faces.Count} separate shapes, and a surface goes through one run of curves at each section.", "Draw each in a sketch of its own, and make a surface of each."),
        };
    }

    private static Shape OneRun(System.Collections.Generic.IReadOnlyList<Wire> wires, int number) => wires.Count == 1 ? (Shape)wires[0]
        : throw new Refused("swarf.loft", $"Section {number}'s curves are {wires.Count} separate runs, and a surface goes through one run of curves at each section.",
            "Join them end to end, or draw each in a sketch of its own and make a surface of each.");

    private static Shape PointAt(Point3D p) => global::Kerf.Construction.ShapeFactory.VertexAt(p);

    private static bool IsClosed(Shape section) => section.TryAs(out Wire _) && StartOf(section).DistanceTo(EndOf(section)) <= 1e-6;

    private static Point3D StartOf(Shape section) => section.TryAs(out Wire wire) ? wire.StartPoint() : section.Center();

    private static Point3D EndOf(Shape section) => section.TryAs(out Wire wire) ? wire.EndPoint() : section.Center();

    // Joined at the sections' named points: a line of the surface from each to the one of its name on the next section. A name
    // at an end of every open section also says which end each runs from.
    private static ModelLoftOptions AtNames(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, bool open)
    {
        const double same = 1e-6;
        var edged = Enumerable.Range(0, sections.Count).Where(n => sections[n].Type != ShapeKind.Vertex).ToList();
        var names = edged.SelectMany(n => items[n] is Sketch s ? s.Tags : []).Distinct(System.StringComparer.Ordinal).Order(System.StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            throw new Refused("swarf.loft-no-names", "The loft joins at named points, and no section has one.",
                "Name the point to join on every section, with the same name: in the sketch, or with Name a point. Or set Join corners to By shape.");
        }

        Point3D At(int n, string name)
        {
            if (items[n] is not Sketch sketch)
            {
                throw new Refused("swarf.loft-name-missing", $"Section {n + 1} isn't a sketch, so it has no named points, and a loft that joins at named points needs each name on every section.",
                    "Draw that section as a sketch, or set Join corners to By shape or In drawing order.");
            }

            var tagged = sketch.TaggedPoints(name);
            if (!tagged.IsSuccess)
            {
                throw new Refused("swarf.loft-name-missing", $"Section {n + 1} has no point named {name}, which another section has. A loft that joins at named points needs each name on every section.",
                    $"Name the point of section {n + 1} that {name} is to join, or take the name {name} off the others.");
            }

            var points = Warned.Value(tagged).Select(t => t.Point).Where(p => sections[n].DistanceTo(p) <= same).ToList();
            return points.Count == 0 ? throw new Refused("swarf.loft-name-missing", $"The point named {name} isn't on section {n + 1}'s curve, so nothing there can be joined.", "Name an end or a corner of the curve, or a point on it.")
                : points.Any(p => p.DistanceTo(points[0]) > same) ? throw new Refused("swarf.loft-name-twice", $"Section {n + 1} has more than one point named {name}, so which one to join can't be told.", "Give each point a name of its own.")
                : points[0];
        }

        var at = names.ToDictionary(name => name, name => edged.ToDictionary(n => n, n => At(n, name)));
        bool Ends(string name) => edged.All(n => at[name][n].DistanceTo(StartOf(sections[n])) <= same || at[name][n].DistanceTo(EndOf(sections[n])) <= same);
        if (open && names.FirstOrDefault(Ends) is { } end)
        {
            options = options with { Seams = [.. Enumerable.Range(0, sections.Count).Select(n => new SectionPoint.Near(edged.Contains(n) ? at[end][n] : sections[n].Center()))] };
        }

        // Two ends are joined by where the curves start and stop, whatever is asked; a corner between is told.
        return options with
        {
            Connectors = [.. names.Where(name => !(open && Ends(name))).SelectMany(name => edged.Where(n => edged.Contains(n + 1)).Select(n =>
                new LoftConnector(n, new SectionPoint.Near(at[name][n]), new SectionPoint.Near(at[name][n + 1]))))],
        };
    }

    /// <summary>The open edges round a surface: those that one face has, and once. The line a face that closes on itself meets
    /// itself along is in it twice.</summary>
    public static System.Collections.Generic.IReadOnlyList<Edge> BoundaryOf(Shell shell)
    {
        var used = shell.Faces().SelectMany(f => f.Wires().SelectMany(w => w.Edges())).ToList();
        return [.. shell.Edges().Where(e => used.Count(u => u.IsSame(e)) == 1)];
    }

    /// <summary>
    /// A surface made solid by giving it a thickness, all of it to one side of itself or this much to each: Kerf's Thicken,
    /// which thickens each face square to itself and joins them. At a corner between two faces the thicknesses meet on the
    /// inside of the turn; on the outside they part, leaving a gap from the corner out, so the solid would be in pieces that
    /// touch along an edge, or have a groove along it, and it is refused.
    /// </summary>
    /// <param name="meets">What to warn of where two walls run into each other; null where none do.</param>
    public static global::Kerf.Result<Part> Thickened(Shell surface, double thickness, bool eachSide, out string? meets)
    {
        meets = null;
        foreach (var (at, outside) in Corners(surface))
        {
            // The outside of the turn is the side the normals part on.
            if (eachSide || outside == thickness > 0)
            {
                throw new Refused("swarf.thicken-corner-open", $"The surface has a corner in it at ({F(at.X)}, {F(at.Y)}, {F(at.Z)}), and a thickness on the outside of it would leave a gap along it.",
                    (eachSide ? $"Choose {(outside ? "In" : "Out")} for the Direction, the inside of the corner" : "Thicken it the other way (In in place of Out, or Out in place of In), to the inside of the corner") +
                    ", if every corner turns that way; or round the corners in the curves the surface goes through.");
            }
        }

        var result = Kerf.Modeling.Operations.Thicken((Shape)surface, thickness, new ModelThickenOptions { BothDirections = eachSide });
        if (result.IsSuccess && Meeting(surface, thickness, eachSide) is { } met)
        {
            meets = $"The thickness is more than there is room for: two walls of the surface run into each other near ({F(met.X)}, {F(met.Y)}, {F(met.Z)}), and are joined there.";
        }

        return result;
    }

    /// <summary>A surface thickened to the side <paramref name="towards"/> points: the whole of it one way, so every face of it
    /// must face that way, or every one away.</summary>
    public static global::Kerf.Result<Part> ThickenedTowards(Shell surface, double thickness, Axis3D towards, out string? meets)
    {
        var up = towards.Direction.ToVector();
        var ways = surface.Faces().Select(f => FaceRules.FacesAlong(f, up)).ToList();
        return ways.Distinct().Count() == 1 ? Thickened(surface, ways[0] ? thickness : -thickness, false, out meets)
            : throw new Refused(FaceRules.ThickenNoSide, "Part of the surface faces that way and part of it away, so it has no one side to thicken to.",
                "Choose another way for Towards, or choose Out or In for the Direction.");
    }

    /// <summary>What a Thicken's Faces are, where the exported code can't tell before it runs, thickened as the node does.</summary>
    /// <param name="given">A surface, a sketch, or faces picked on a shape.</param>
    /// <param name="towards">The way To one side goes; null for the other directions.</param>
    public static Part Thicken(object given, double thickness, bool eachSide = false, Axis3D? towards = null)
    {
        if (given is Assembly surface)
        {
            var shell = surface.Shells()[0];
            string? meets;
            var made = Warned.Kept(towards is { } way ? ThickenedTowards(shell, thickness, way, out meets) : Thickened(shell, thickness, eachSide, out meets)).Value;
            if (meets is not null)
            {
                Warned.Add("swarf.thicken-walls-meet", meets);
            }

            return made;
        }

        var faces = given switch
        {
            Sketch sketch => sketch.Faces(),
            System.ValueTuple<ModelShape, ShapeList<Face>> picked => picked.Item2,
            _ => (System.Collections.Generic.IEnumerable<Face>)given,
        };
        return Warned.Kept(towards is { } side ? FaceRules.ThickenedTowards(faces, thickness, side)
            : Kerf.Modeling.Operations.Thicken(faces, thickness, new ModelThickenOptions { BothDirections = eachSide })).Value;
    }

    /// <summary>A shape whose edges or faces are selected, where the code can't tell before it runs that it is no surface.</summary>
    public static ModelShape Selectable(object given, string what) => given is Assembly
        ? throw new Refused("swarf.surface-not-taken", $"The {what} are selected of a solid or a sketch, not a surface: a surface has no thickness and encloses nothing.",
            "Thicken the surface to make a solid of it, and use that; or Split a solid along it.")
        : (ModelShape)given;

    // The corners between two faces of a surface: a place on each, and whether its outside, where the thicknesses part, is
    // the side the faces point to.
    private static System.Collections.Generic.IEnumerable<(Point3D At, bool Out)> Corners(Shell surface)
    {
        var faces = surface.Faces();
        foreach (var edge in surface.Edges())
        {
            if (faces.Where(f => f.Edges().Any(e => e.IsSame(edge))).ToList() is not [var one, var other] || edge.Length < 1e-6)
            {
                continue;
            }

            // Not at its ends, where a surface that closes to a point has no normal.
            foreach (var t in new[] { 0.5, 0.1, 0.9, 0.3, 0.7, 0.01, 0.99 })
            {
                var at = edge.PositionAt(t);
                var (n1, n2) = (one.NormalAt(at), other.NormalAt(at));
                if (n1.Cross(n2).Magnitude <= Smooth && n1.Dot(n2) > 0)
                {
                    continue;
                }

                // Into the first face from the edge, square to it: whichever of the two ways the face is nearer.
                var along = edge.TangentAt(t);
                var into = n1.Cross(along) * (1 / n1.Cross(along).Magnitude);
                var step = System.Math.Min(1e-2, edge.Length / 100);
                if (((Shape)one).DistanceTo(at + into * -step) < ((Shape)one).DistanceTo(at + into * step))
                {
                    into *= -1;
                }

                yield return (at, into.Dot(n2) < 0);
                break;
            }
        }
    }

    // Where the far side of one wall is nearer than the thickness to a wall that isn't beside it: each is grown over the
    // other. A wall folded back on itself is Kerf's to refuse, which it does.
    private static Point3D? Meeting(Shell surface, double thickness, bool eachSide)
    {
        var faces = surface.Faces().ToList();
        foreach (var face in faces)
        {
            var beside = face.Vertices().ToList();
            var apart = faces.Where(f => f != face && !f.Vertices().Any(v => beside.Any(b => b.IsSame(v)))).ToList();
            foreach (var other in apart)
            {
                foreach (var (u, v) in from u in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 } from v in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 } select (u, v))
                {
                    var at = face.PositionAt(u, v);
                    foreach (var way in eachSide ? new[] { thickness, -thickness } : [thickness])
                    {
                        var far = at + face.NormalAt(u, v) * way;
                        if (((Shape)other).DistanceTo(far) < System.Math.Abs(thickness) * (1 - 1e-6) - 1e-6)
                        {
                            return far;
                        }
                    }
                }
            }
        }

        return null;
    }

    // A figure as a maker reads it.
    private static string F(double x) => (System.Math.Abs(x) < 5e-5 ? 0 : x).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    // </exported>
}
