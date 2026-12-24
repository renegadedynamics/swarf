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
/// The loft is Kerf's. What is Swarf's: what each item of the list is as a section; and that a surface which closes on itself
/// is refused, as it encloses a space and was meant for a solid. Its thickening is <see cref="ThickenedFaces"/>'s.
/// </para>
/// </summary>
public static class Surfaces
{
    /// <summary>A surface that closes on itself: nothing open round it, so it encloses a space.</summary>
    public const string Closed = "swarf.surface-closed";

    // <exported>
    /// <summary>The surface through a list's items, as the exported code makes it: Kerf's warnings and Swarf's kept.</summary>
    /// <param name="sectionsOff">Which items of the sections' List are off, counted from 1, as a loft of a solid says.</param>
    /// <param name="gone">Gives the names a section's points lost on the way to it (PointNames.GoneFrom), for one at named points.</param>
    /// <param name="seconds">How long it may take, where it carries on a curvature (<see cref="Lofts.InTime"/>).</param>
    public static Assembly Made(System.Collections.Generic.IEnumerable<object> items, ModelLoftOptions options, bool named = false, int[]? sectionsOff = null,
        System.Func<object, System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)>>? gone = null, double seconds = 20)
    {
        System.Collections.Generic.IReadOnlyList<object> given = [.. items];
        var made = new Assembly((Shape)Loft(given, options, named, seconds));
        if (Lofts.LeftOut("sections", sectionsOff ?? []) is { } off)
        {
            Warned.Add("swarf.loft-item-off", off);
        }

        if (named && gone is not null && Lofts.Without(given.SelectMany(gone)) is { } without)
        {
            Warned.Add("swarf.loft-names-dropped", without);
        }

        return made;
    }

    /// <summary>The surface through a list's items: Kerf's loft through curves, which are the sections' edges alone.</summary>
    /// <param name="named">Join corners is At named points.</param>
    /// <param name="seconds">How long it may take, where it carries on a curvature (<see cref="Lofts.InTime"/>).</param>
    public static Shell Loft(System.Collections.Generic.IReadOnlyList<object> items, ModelLoftOptions options, bool named = false, double seconds = 20)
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

        var lofted = Lofts.InTime(options, seconds, o => Warned.Value(Lofted(sections, o)));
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

        // <not-exported>
        Finds.AddOrUpdate(items, new LoftFound(lofted.Surface, lofted.Report, sections, options));
        // </not-exported>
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

    /// <summary>A value where no surface goes, as it is; one that is a surface, or a list with one in it, refused by name, where
    /// the code can't tell before it runs.</summary>
    public static T None<T>(T given, string input) => !Holds(given) ? given
        : throw new Refused("swarf.surface-not-taken", $"{input} can't take {(given is Assembly ? "a surface" : "a list with a surface in it")}: a surface has no thickness and encloses nothing.",
            "Thicken the surface to make a solid of it, and use that; or Split a solid along it.");

    /// <summary>A list where none goes: refused for a surface in it, or else as what it is.</summary>
    public static T Unfit<T>(object given, string input, string wrong) => None(given, input) is var _ ? throw new Refused("swarf.wrong-argument", wrong) : default(T)!;

    /// <summary>The same, for an input that takes a surface but no list.</summary>
    public static T NotListed<T>(object given, string input, string wrong) => One(given, input) is var _ ? throw new Refused("swarf.wrong-argument", wrong) : default(T)!;

    /// <summary>A value where a surface goes but no list, as it is; a list with a surface in it is refused, saying which it is.</summary>
    public static T One<T>(T given, string input)
    {
        if (given is Assembly || given is not System.Collections.Generic.IEnumerable<object> items || items.Select((x, i) => (x, i)).FirstOrDefault(p => Holds(p.x)) is not (not null, var at))
        {
            return given;
        }

        throw new Refused("swarf.surface-not-taken", $"{input} takes one surface, not a list: item {at + 1} of the list is {(items.ElementAt(at) is Assembly ? "a surface" : "a list with a surface in it")}.", OneOnly);
    }

    public const string OneOnly = "Choose the surface itself, not the list it is in. For several, add one of these for each.";

    /// <summary>A surface mirrored, on its own: which way each face faces is mirrored with it, so what Out was is Out still.</summary>
    public static Assembly Mirrored(Assembly surface, Frame3D plane)
    {
        var made = surface.Mirrored(plane);
        if (OntoItself(made, surface) is var (said, _))
        {
            Warned.Add("swarf.mirror-same", said);
        }

        return made;
    }

    /// <summary>The same, where the code can't tell before it runs whether it is a surface or a solid.</summary>
    public static ModelShape Mirrored(ModelShape given, Frame3D plane) => given is Assembly surface ? Mirrored(surface, plane) : given.Mirrored(plane);

    /// <summary>What to say of a mirror that lies on the surface itself, and what to try; null where it doesn't. A flat surface
    /// in the plane stays where it is, but the way it faces is turned over.</summary>
    public static (string Said, string Try)? OntoItself(Assembly made, Assembly surface)
    {
        if (!LiesOn(made, surface))
        {
            return null;
        }

        var face = made.Faces()[0];
        var at = face.Center();
        return surface.Faces().MinBy(f => ((Shape)f).DistanceTo(at))!.NormalAt(at).Dot(face.NormalAt(at)) < 0
            ? ("The surface lies in the plane it is mirrored about, so it stays where it is, and only the side it faces changes: Thicken's Out and In change places.",
                "If you meant to make a copy of it, mirror it about a plane beside it. If you only wanted to thicken it the other way, change Thicken's Direction instead.")
            : ("The mirror lies on the surface itself: the plane cuts it into two halves that mirror each other, so mirroring changes nothing.",
                "Mirror it about a plane beside it, or along its edge.");
    }

    /// <summary>Whether a surface of another's area lies on it all over: places across each of its faces, none off the other.</summary>
    public static bool LiesOn(Assembly one, Assembly other)
    {
        double[] across = [0.03, 0.27, 0.5, 0.73, 0.97];
        return System.Math.Abs(one.Area - other.Area) <= 1e-6 * System.Math.Max(1, other.Area) &&
               one.Faces().All(f => (from u in across from v in across select f.PositionAt(u, v)).Where(p => f.IsInside(p, 1e-6)).All(p => other.DistanceTo(p) <= 1e-5));
    }

    /// <summary>What is mirrored to be joined to a solid, cut from it or intersected with it, where the code can't tell before it
    /// runs that it is no surface.</summary>
    public static Part Solid(object given) => given is Assembly ? throw NotCombined() : (Part)given;

    /// <summary>A mirrored surface asked to be joined, cut or intersected.</summary>
    public static Refused NotCombined() => new("swarf.surface-not-taken",
        "A mirrored surface can't be joined to a solid, cut from it or intersected with it: a surface has no thickness and encloses nothing.",
        "Set Result to New solid, which gives the mirrored surface on its own; or Thicken the surface first, and mirror the solid that makes.");

    private static bool Holds(object? given) => given is Assembly || (given is System.Collections.Generic.IEnumerable<object> items && items.Any(Holds));

    /// <summary>A shape whose edges or faces are selected, where the code can't tell before it runs that it is no surface.</summary>
    public static ModelShape Selectable(object given, string what) => given is Assembly
        ? throw new Refused("swarf.surface-not-taken", $"The {what} are selected of a solid or a sketch, not a surface: a surface has no thickness and encloses nothing.",
            "Thicken the surface to make a solid of it, and use that; or Split a solid along it.")
        : (ModelShape)given;
    // </exported>

    // What each surface's loft did, by the list it was given: the exported code has no use for it, so it isn't handed back beside the shell.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<object>, LoftFound> Finds = [];

    /// <summary>What the loft through this list (the one given to <see cref="Loft"/>, not another like it) did; null where it made none.</summary>
    internal static LoftFound? FoundOf(IReadOnlyList<object> items) => Finds.TryGetValue(items, out var found) ? found : null;
}
