using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// <b>Make editable</b> (C28, proposed 23 November 2026): an imported drawing (an SVG or a DXF, fixed to its file) made an
/// ordinary sketch of Swarf's own geometry, in its place, so that a maker can move a hole or widen a slot. Exactness first:
/// every curve of the drawing becomes the geometry that is the same curve (a line a line, an arc an arc, a Bézier or a
/// B-spline a control-point spline of the same degree and points), or the drawing isn't made editable and the curves that
/// can't be are named, with why. Nothing is approximated.
/// <para>
/// Constraints, conservatively: only what the file makes certain. Ends that meet in the file (within the importer's own
/// <see cref="DrawingSketch.Closes"/>) are made one point and held <c>coincident</c>; a line exactly level or upright in the
/// file is held <c>horizontal</c> or <c>vertical</c>. Nothing else is inferred. What is left free is free.
/// </para>
/// <para>
/// Everything is checked before it is given (<see cref="Check"/>): the sketch is solved, and refused if the solve fails,
/// holds anything twice, moves any point further than <see cref="DrawingSketch.Closes"/>, or leaves any curve further than
/// <see cref="Exactly"/> from the file's own; and its faces are compared with the drawing's, face for face, by area and
/// place, and refused where they differ, saying why.
/// </para>
/// <para>
/// Its faces are the drawing's because the sketch's Faces from is Every closed path (<see cref="SketchFaces"/>, draft 32):
/// a closed curve inside another is a hole. A face of a loop and its holes is those loops, the file's own curves; any other
/// face (filled shapes united, a filled shape crossing itself kept by its fill rule, outlines that cross cut into pieces) is
/// its outline as Kerf made it, the pieces of the file's curves that bound it, each piece exactly the curve it is part of.
/// </para>
/// </summary>
public static class EditableDrawing
{
    /// <summary>The most curves a drawing made editable may have: a sketch's every curve is solver geometry, drawn with its
    /// handles and solved on every edit, so past this the sketch would be slow to work with (measured: see
    /// <c>EditableCostTests</c>), and the drawing is better kept fixed to its file.</summary>
    public const int MaxCurves = 2_000;

    /// <summary>How far a curve of the sketch may be from the file's own and be the same curve: the rounding of the sums
    /// that turn one form into the other (an arc's ends from its angles, a B-spline cut into its spans), and no more.</summary>
    public const double Exactly = 1e-9;

    /// <summary>The sketch's faces wouldn't be the drawing's: an open curve that divides a face, or joins others into one.</summary>
    public const string FacesCode = "swarf.editable-faces";

    /// <summary>A curve a sketch's geometry can't be exactly: an elliptical arc, a rational spline, a degree past three.</summary>
    public const string InexactCode = "swarf.editable-inexact";

    /// <summary>Ends that meet in the file in a chain wider than a sketch makes one point.</summary>
    public const string EndsCode = "swarf.editable-ends";

    /// <summary>More curves than <see cref="MaxCurves"/>.</summary>
    public const string TooLargeCode = "swarf.editable-too-large";

    /// <summary>The sketch as made isn't the drawing: its solve failed or held something twice, a point moved, a curve
    /// isn't the file's, or its faces differ. Each a refusal, never a sketch given.</summary>
    public const string DiffersCode = "swarf.editable-differs";

    /// <summary>Counts of what a drawing made editable holds, for the maker to be told.</summary>
    public sealed record Tally
    {
        public int Lines { get; init; }
        public int Arcs { get; init; }
        public int Circles { get; init; }
        public int Ellipses { get; init; }
        public int Splines { get; init; }

        /// <summary>Of those, construction: an outline with no fill where the file fills others.</summary>
        public int Construction { get; init; }

        /// <summary>Faces taken by their outline as Kerf made them (filled shapes united, outlines that cross), not loop by loop.</summary>
        public int Outlined { get; init; }

        /// <summary>Closed paths of the file that bound no face (a filled shape's subpath that changes nothing it paints): left out.</summary>
        public int NoFace { get; init; }

        /// <summary>Curves the file draws twice (a side two of its faces share), kept once.</summary>
        public int Shared { get; init; }

        /// <summary>Whether its Faces from is Every closed path (else Every region).</summary>
        public bool EveryClosedPath { get; init; }

        public int Coincident { get; init; }
        public int Horizontal { get; init; }
        public int Vertical { get; init; }

        /// <summary>How far the first solve moved a point, at most: nothing for a file whose ends meet exactly.</summary>
        public double Moved { get; init; }

        /// <summary>How far a curve of the sketch is from the file's own, at most.</summary>
        public double Deviation { get; init; }

        public int Curves => Lines + Arcs + Circles + Ellipses + Splines;

        /// <summary>The curves in words, by kind: "4 lines, 2 arcs and a circle".</summary>
        public string Words
        {
            get
            {
                var parts = new List<string>();
                void Add(int n, string one, string many)
                {
                    if (n > 0)
                    {
                        parts.Add(n == 1 ? $"1 {one}" : Invariant($"{n:N0} {many}"));
                    }
                }

                Add(Lines, "line", "lines");
                Add(Arcs, "arc", "arcs");
                Add(Circles, "circle", "circles");
                Add(Ellipses, "ellipse", "ellipses");
                Add(Splines, "spline", "splines");
                return parts.Count switch
                {
                    0 => "nothing",
                    1 => parts[0],
                    _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
                };
            }
        }
    }

    /// <summary>A drawing made a sketch: the sketch node (its id, name and plane the import's), what it holds, and what the
    /// import left out of the file (text, images, by kind and count), which the sketch hasn't either.</summary>
    public sealed record Made(Node Sketch, Tally Tally, IReadOnlyDictionary<string, int> LeftOut)
    {
        /// <summary>What Kerf warned of in making and checking it (its faces, the sketch's solve, the points inside its faces
        /// that keep them), in Swarf's words, for the maker to be told with what it became: never dropped, as this work is
        /// no node's.</summary>
        public IReadOnlyList<Notice> Warnings { get; init; } = [];
    }

    // ----- The curves, as the sketch will hold them

    // One curve of the sketch: its kind, its points (a line's start and end; an arc's centre, start and end; a circle's
    // centre; an ellipse's centre and major axis's end; a spline's control points), a circle's radius or an ellipse's minor
    // radius, and where its ends are among its points. Ends are moved where they meet another's (Joined), so mutable.
    private sealed class Curve(string kind, P2[] points, double size = 0)
    {
        public string Kind { get; } = kind;
        public P2[] Points { get; } = points;
        public double Size { get; } = size;
        public string Name { get; set; } = "";
        public bool Construction { get; init; }

        /// <summary>The file's piece it is (part of), and, for a piece cut into several, which of them and over what
        /// part of the piece's own parameter.</summary>
        public required Piece From { get; init; }

        public (double From, double To) Span { get; init; } = (0, 1);

        /// <summary>Level or upright in the file, exactly: a line's ends of one Y, or of one X.</summary>
        public bool Level { get; init; }
        public bool Upright { get; init; }

        public int? StartAt => Kind switch { "line" or "spline" => 0, "arc" => 1, _ => null };
        public int? EndAt => Kind switch { "line" => 1, "spline" => Points.Length - 1, "arc" => 2, _ => null };

        // An arc's ends are where its circle puts them; a line's and a spline's can be moved to meet another's exactly.
        public bool Rigid => Kind == "arc";
    }

    // A curve of the file that the sketch's geometry can't be exactly, and why, for the refusal.
    private sealed record NotExact(Piece Piece, string Why);

    /// <summary>An Import drawing node made editable, its drawing read from its file as the node reads it (its Unit and
    /// Faces from as they are set); or why it can't be.</summary>
    public static (Made? Made, ErrorValue? Refused) Of(Node import, CancellationToken cancellationToken = default)
    {
        var (drawing, facesFrom, problem) = BuiltIn.DrawingOf(import, cancellationToken);
        if (drawing is null)
        {
            return (null, problem);
        }

        var name = (import.Arguments.GetValueOrDefault("file") as Literal)?.Value is FileValue file ? file.Name : "The drawing";
        return Of(import, drawing, name, facesFrom, cancellationToken);
    }

    /// <summary>
    /// A drawing made editable: a sketch node in place of <paramref name="import"/> (its id, name, plane and whether it is
    /// suppressed), its curves as the file's, joined where the file's meet; or the refusal, saying why, naming what can't be
    /// made. Bounded: the drawing's own limits, then <see cref="MaxCurves"/>; stopped when asked.
    /// </summary>
    public static (Made? Made, ErrorValue? Refused) Of(Node import, DrawingData drawing, string name, DrawingSketch.FacesFrom facesFrom,
        CancellationToken cancellationToken = default)
    {
        // This work is no node's, so what Kerf warns in it is gathered here (KerfWarnings.Gathered, as a node's work is) and
        // said with the answer, on the sketch made or on the refusal.
        var ((made, refused), warnings) = KerfWarnings.Gathered(() => Making(import, drawing, name, facesFrom, cancellationToken));
        var said = Said(warnings);
        return said.Count == 0 ? (made, refused)
            : made is not null ? (made with { Warnings = said }, refused)
            : (made, refused is null ? null : refused with { Warnings = [.. refused.Warnings, .. said] });
    }

    /// <summary>Kerf's warnings in Swarf's words, for the sketch made of the drawing, each said once.</summary>
    private static IReadOnlyList<Notice> Said(IReadOnlyList<Diagnostic> warnings) =>
        Explain.Notices("make-editable", null, null,
                        [.. Notice.Of(warnings).GroupBy(n => (n.Code, n.Detail)).Select(g => g.First() with { Count = g.Sum(n => n.Count) })],
                        noun: "sketch made of the drawing");

    private static (Made? Made, ErrorValue? Refused) Making(Node import, DrawingData drawing, string name, DrawingSketch.FacesFrom facesFrom,
        CancellationToken cancellationToken)
    {
        // Counted before Kerf makes any of the drawing's faces, so a drawing of thousands of curves is refused at once.
        var planned = DrawingSketch.Plan(drawing, name, cancellationToken, facesFrom);
        if (planned.Problem is { } problem)
        {
            return (null, problem);
        }

        var estimate = planned.Loops.Concat(planned.Open).Concat(planned.Construction).SelectMany(l => l).Sum(Count);
        if (estimate > MaxCurves)
        {
            return (null, TooLarge(name, estimate));
        }

        var (drawn, plan, faces) = DrawingSketch.Built(drawing, name, cancellationToken, facesFrom);
        if (drawn is not SketchValue drawingSketch)
        {
            return (null, drawn as ErrorValue ?? new ErrorValue(DiffersCode, $"{name}'s own sketch couldn't be made, so nothing can be compared with it."));
        }

        var curves = new List<Curve>();
        var inexact = new List<NotExact>();
        void Convert(IReadOnlyList<Piece> path, bool construction)
        {
            foreach (var piece in path)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (made, why) = Converted(piece, construction);
                if (why is not null)
                {
                    inexact.Add(new NotExact(piece, why));
                }
                else
                {
                    curves.AddRange(made);
                }
            }
        }

        // A face of a loop and its holes, and the faces of outlines that cross or touch (the import's Every closed path cuts
        // them where they cross), are the file's own loops. A face the drawing makes of filled shapes together (united, or a
        // shape crossing itself kept by its fill rule) is its outline as Kerf made it: the pieces of the file's curves that
        // bound it, as its loops would make other faces under either of a sketch's Faces from.
        var taken = new SortedSet<int>();
        var (outlined, outlining) = (0, new HashSet<int>());
        for (var k = 0; k < plan.Faces.Count; k++)
        {
            if (plan.Faces[k] is DrawingSketch.FaceOf or DrawingSketch.RegionsOf { Keep: DrawingSketch.Keep.Levels or DrawingSketch.Keep.Every })
            {
                taken.UnionWith(LoopsOf(plan.Faces[k]));
                continue;
            }

            outlining.UnionWith(LoopsOf(plan.Faces[k]));
            foreach (var face in faces[k])
            {
                outlined++;
                foreach (var edge in face.Edges())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (piece, why) = PieceOf(edge);
                    if (why is not null)
                    {
                        inexact.Add(new NotExact(piece!, why));
                    }
                    else
                    {
                        Convert([piece!], false);
                    }
                }
            }
        }

        foreach (var i in taken)
        {
            Convert(plan.Loops[i], false);
        }

        // A filled shape's subpath that changes nothing it paints bounds no face: left out, and said.
        var bounding = Enumerable.Range(0, plan.Loops.Count).Count(i => plan.Loops[i].Count > 0 && !taken.Contains(i) && !outlining.Contains(i));
        foreach (var open in plan.Open)
        {
            Convert(open, false);
        }

        foreach (var line in plan.Construction)
        {
            Convert(line, true);
        }

        if (inexact.Count > 0)
        {
            return (null, Inexact(inexact, name));
        }

        // Nothing drawn twice: a side two faces share in the file (two squares side by side, each its own closed path) is
        // one curve, which both faces then have, as a sketch's regions do (the review: a side drawn twice came apart when
        // one copy was dragged, and the two copies' Horizontal held it twice).
        var shared = Once(curves);
        if (curves.Count > MaxCurves)
        {
            return (null, TooLarge(name, curves.Count));
        }

        Name(curves);
        var (coincident, apart) = Joined(curves, cancellationToken);
        var places = apart.Select(Point).Distinct(StringComparer.Ordinal).ToList();
        if (apart.Count > 0)
        {
            return (null, new ErrorValue(EndsCode,
                $"{name} can't be made editable: ends that meet in the file near {string.Join(", ", places.Take(3))}{(places.Count > 3 ? Invariant($" and {places.Count - 3:N0} more places") : "")} " +
                $"lie in a chain wider than a sketch makes one point ({InWords.Figure(DrawingSketch.Closes, DrawingSketch.N(DrawingSketch.Closes))} mm), so Swarf can't join them without moving one further than that.")
            {
                Try = "Join the ends in the program that made the file (snap them to one point), and import it again.",
            });
        }

        var tally = new Tally
        {
            Lines = curves.Count(c => c.Kind == "line"), Arcs = curves.Count(c => c.Kind == "arc"), Circles = curves.Count(c => c.Kind == "circle"),
            Ellipses = curves.Count(c => c.Kind == "ellipse"), Splines = curves.Count(c => c.Kind == "spline"), Construction = curves.Count(c => c.Construction),
            Coincident = coincident.Count, Horizontal = curves.Count(c => c.Level), Vertical = curves.Count(c => c.Upright && !c.Level),
            Outlined = outlined, NoFace = bounding, Shared = shared,
        };

        // The Faces from that holds it exactly: Every closed path, a curve inside another a hole, as a drawing means and a
        // hole drawn later is one; else Every region, where its faces are every region its curves enclose (two faces side by
        // side, outlines that cross, each piece a face). Neither: refused, saying why each can't.
        var reasons = new List<string>();
        foreach (var closedPaths in new[] { true, false })
        {
            var sketch = Sketch(import, curves, coincident, closedPaths);
            var (checkedTally, fault, cant) = Check(sketch, curves, drawingSketch, plan, name, tally with { EveryClosedPath = closedPaths }, closedPaths);
            if (fault is not null)
            {
                return (null, fault);
            }

            if (cant is null)
            {
                return (new Made(sketch, checkedTally!, new SortedDictionary<string, int>(plan.LeftOut.ToDictionary(k => k.Key, k => k.Value), StringComparer.Ordinal)), null);
            }

            reasons.Add($"{(closedPaths ? "By Every closed path" : "By Every region")}, {cant}");
        }

        // Faces its fill rule paints of shapes that overlap (two crescents, a star's points), meeting only at points or
        // along their edges round a middle it leaves unpainted: said so, plainly, with how each choice fails as the detail.
        if (outlined > 0 && reasons.Count > 0 && reasons[0].Contains("meet exactly one other", StringComparison.Ordinal))
        {
            return (null, new ErrorValue(FacesCode,
                Invariant($"{name} can't be made editable: its faces are what its fill rule paints of filled shapes that overlap, {outlined:N0} ") +
                "faces that meet only at points or along their edges round a middle left unpainted, a hole that no closed outline of its own bounds. A sketch can't hold that.")
            {
                Detail = InWords.NotKerfs(string.Join(" ", reasons)),
                Try = "Keep it fixed to its file, and draw what you want to change in a sketch of your own over it; or, in the program that made it, " +
                      "make the shapes into one path with its holes (Path, Union or Combine), and import it again.",
            });
        }

        return (null, new ErrorValue(FacesCode,
            $"{name} can't be made editable: neither of a sketch's Faces from gives its faces exactly. {string.Join(" ", reasons)}")
        {
            Try = "Keep it fixed to its file, and draw what you want to change in a sketch of your own over it; or, in the program that made it, " +
                  "draw it so that its faces either nest (holes in plates) or meet side by side, not both, and end open lines at the outlines.",
        });
    }

    // How many of a sketch's curves a piece of the file becomes, at most: a B-spline's spans where it is cut into them.
    private static int Count(Piece piece) => piece is SplinePiece s ? Math.Max(1, s.Control.Count - s.Degree) : 1;

    private static ErrorValue TooLarge(string name, int count) => new(TooLargeCode,
        Invariant($"{name} would be a sketch of {count:N0} curves, more than the {MaxCurves:N0} Swarf makes editable: a sketch solves and draws every one of them at each change, which would be slow."))
    {
        Try = "Keep it fixed to its file and draw over it in a sketch of your own, or simplify it in the program that made it (fewer, longer curves) and import it again.",
    };

    // Curves that are the same curve (the same kind, at the same place, either way along), kept once: how many went.
    private static int Once(List<Curve> curves)
    {
        static string Key(Curve c)
        {
            static string R(P2 p) => Invariant($"{Math.Round(p.X, 6)},{Math.Round(p.Y, 6)}");
            var points = c.Points.Select(R).ToList();
            var reversed = Enumerable.Reverse(points).ToList();
            // A line and a spline are the same either way along: the smaller spelling is the key.
            var way = c.Kind is "line" or "spline" && string.CompareOrdinal(string.Join(";", reversed), string.Join(";", points)) < 0 ? reversed : points;
            return Invariant($"{c.Kind}|{c.Construction}|{string.Join(";", way)}|{Math.Round(c.Size, 6)}");
        }

        static bool Same(Curve a, Curve b)
        {
            static bool Near(P2 x, P2 y) => (x - y).Length <= 1e-9;
            if (a.Kind != b.Kind || a.Construction != b.Construction || a.Points.Length != b.Points.Length || Math.Abs(a.Size - b.Size) > 1e-9)
            {
                return false;
            }

            var forward = a.Points.Zip(b.Points).All(p => Near(p.First, p.Second));
            var backward = a.Kind is "line" or "spline" && a.Points.Zip(b.Points.Reverse()).All(p => Near(p.First, p.Second));
            return forward || backward;
        }

        var seen = new Dictionary<string, List<Curve>>(StringComparer.Ordinal);
        var kept = new List<Curve>();
        foreach (var c in curves)
        {
            var key = Key(c);
            if (seen.TryGetValue(key, out var alike) && alike.Any(o => Same(o, c)))
            {
                continue;
            }

            (seen.TryGetValue(key, out var list) ? list : seen[key] = []).Add(c);
            kept.Add(c);
        }

        var gone = curves.Count - kept.Count;
        curves.Clear();
        curves.AddRange(kept);
        return gone;
    }

    // The loops a face's recipe is made of.
    private static IEnumerable<int> LoopsOf(DrawingSketch.Recipe recipe) => recipe switch
    {
        DrawingSketch.FaceOf f => [f.Outer, .. f.Holes],
        DrawingSketch.RegionsOf r => r.Loops,
        DrawingSketch.United u => u.Parts.SelectMany(LoopsOf),
        _ => [],
    };

    // An edge of a face Kerf made, as a piece of the kind it is, exactly: a line, an arc or a circle, a whole ellipse, a
    // Bézier curve or a B-spline between its ends; or why it can't be (an elliptical arc, a rational curve).
    private static (Piece? Piece, string? Why) PieceOf(Edge edge)
    {
        var curve = edge.AsCurve();
        var (u0, u1) = (curve.Range.Minimum, curve.Range.Maximum);
        static P2 P(Point3D p) => new(p.X, p.Y);
        var (a, b, m) = (P(curve.Evaluate(u0)), P(curve.Evaluate(u1)), P(curve.Evaluate(0.5 * (u0 + u1))));
        if (curve.TryGetLine(out _))
        {
            return (new LinePiece(a, b), null);
        }

        if (curve.TryGetCircle(out var circle))
        {
            var c = P(circle.Origin);
            if (u1 - u0 >= (2 * Math.PI) - 1e-9)
            {
                return (new ConicPiece(c, new P2(1, 0), circle.Radius, circle.Radius, 0, 2 * Math.PI), null);
            }

            // Counter-clockwise from the end whose way round passes its middle.
            static double Angle(P2 c, P2 p) => Math.Atan2(p.Y - c.Y, p.X - c.X);
            double Round(double from, double to) => to < from ? to + (2 * Math.PI) : to;
            var (fa, fb, fm) = (Angle(c, a), Angle(c, b), Angle(c, m));
            var (from, to) = Round(fa, fm) <= Round(fa, fb) ? (fa, Round(fa, fb)) : (fb, Round(fb, fa));
            return (new ConicPiece(c, new P2(1, 0), circle.Radius, circle.Radius, from, to), null);
        }

        if (curve.TryGetEllipse(out var ellipse))
        {
            if (u1 - u0 >= (2 * Math.PI) - 1e-9)
            {
                var x = ellipse.Frame.XDirection;
                return (new ConicPiece(P(ellipse.Origin), new P2(x.X, x.Y), ellipse.MajorRadius, ellipse.MinorRadius, 0, 2 * Math.PI), null);
            }

            return (new LinePiece(a, b), "an elliptical arc, which a sketch can't hold yet (it holds whole ellipses)");
        }

        if (curve.TryGetBezier(out var bezier))
        {
            var part = u0 > 0 || u1 < 1 ? bezier.Segmented(u0, u1) : bezier;
            if (part.IsRational && part.Weights.Any(w => Math.Abs(w - part.Weights[0]) > 1e-12 * Math.Abs(part.Weights[0])))
            {
                return (new LinePiece(a, b), "a rational curve (its control points weighted differently), which a sketch's spline can't be");
            }

            return (new BezierPiece([.. part.ControlPoints.Select(P)]), null);
        }

        if (curve.TryGetBSpline(out var spline))
        {
            var part = u0 > spline.FirstParameter + 1e-12 || u1 < spline.LastParameter - 1e-12 ? spline.Segmented(u0, u1) : spline;
            part = part.IsPeriodic ? part.WithNonPeriodic() : part;
            if (part.IsRational && part.Weights.Any(w => Math.Abs(w - part.Weights[0]) > 1e-12 * Math.Abs(part.Weights[0])))
            {
                return (new LinePiece(a, b), "a rational spline (its control points weighted differently), which a sketch's spline can't be");
            }

            return (new SplinePiece([.. part.ControlPoints.Select(P)], [.. part.KnotSequence], part.Degree, null), null);
        }

        return (new LinePiece(a, b), "a curve of a kind a sketch doesn't hold");
    }

    // ----- Each curve of the file, as the sketch's geometry

    // A piece as the sketch's curves, exactly: or why it can't be.
    private static (IReadOnlyList<Curve> Curves, string? Why) Converted(Piece piece, bool construction)
    {
        switch (piece)
        {
            case LinePiece l:
                return ([Line(l.From, l.To, piece, construction, (0, 1))], null);

            case ConicPiece c when IsCircle(c):
            {
                // As Kerf makes the drawing's own edge: a circle of the major radius in the conic's frame.
                var y = new P2(-c.Axis.Y, c.Axis.X);
                P2 At(double t) => c.Centre + (c.Major * Math.Cos(t) * c.Axis) + (c.Major * Math.Sin(t) * y);
                return c.Whole
                    ? ([new Curve("circle", [c.Centre], c.Major) { From = piece, Construction = construction }], null)
                    : ([new Curve("arc", [c.Centre, At(c.From), At(c.To)]) { From = piece, Construction = construction }], null);
            }

            case ConicPiece c when c.Whole:
                return ([new Curve("ellipse", [c.Centre, c.Centre + (c.Major * c.Axis)], c.Minor) { From = piece, Construction = construction }], null);

            case ConicPiece:
                return ([], "an elliptical arc, which a sketch can't hold yet (it holds whole ellipses)");

            case BezierPiece b when b.Points.Count == 2:
                return ([Line(b.Points[0], b.Points[1], piece, construction, (0, 1))], null);

            case BezierPiece b when b.Points.Count is 3 or 4 && Collinear(b.Points) && !Straight(b.Points):
                return ([], "a straight Bézier curve whose handles reach past its ends, so it runs back over itself, which a sketch's curves can't be");

            case BezierPiece b when b.Points.Count is 3 or 4 && Straight(b.Points):
                // A Bézier whose control points lie in order along one line is that line, every point of it (the review: a
                // cubic with both handles pulled back to its ends, common in SVGs, is straight).
                return ([Line(b.Points[0], b.Points[^1], piece, construction, (0, 1))], null);

            case BezierPiece b when b.Points.Count is 3 or 4 && Doubled(b.Points):
                return ([], "a Bézier curve with a handle pulled back to its end (two control points at one place), which a sketch's spline can't hold");

            case BezierPiece b when b.Points.Count is 3 or 4:
                // A quadratic or a cubic Bézier is a clamped spline of its own points with no knot inside: Kerf's spline of
                // three points (a quadratic) or four (a cubic), exactly.
                return ([new Curve("spline", [.. b.Points]) { From = piece, Construction = construction }], null);

            case BezierPiece b:
                return ([], Invariant($"a Bézier curve of degree {b.Points.Count - 1}, and a sketch's spline is quadratic or cubic"));

            case SplinePiece s:
                return Spline(s, construction);

            default:
                return ([], "a curve of a kind Swarf doesn't know");
        }
    }

    private static bool IsCircle(ConicPiece c) => Math.Abs(c.Major - c.Minor) <= 1e-9 * c.Major;

    // Whether control points lie along the line from the first to the last, in order, so the curve is that line.
    private static bool Straight(IReadOnlyList<P2> points)
    {
        var (a, b) = (points[0], points[^1]);
        var d = b - a;
        var length = d.Length;
        if (length == 0)
        {
            return false;
        }

        var last = 0.0;
        foreach (var p in points)
        {
            var q = p - a;
            var along = ((q.X * d.X) + (q.Y * d.Y)) / length;
            var off = Math.Abs((q.X * d.Y) - (q.Y * d.X)) / length;
            if (off > 1e-12 * Math.Max(1, length) || along < last - 1e-12 * Math.Max(1, length) || along > length + 1e-12 * Math.Max(1, length))
            {
                return false;
            }

            last = Math.Max(last, along);
        }

        return true;
    }

    // Whether a handle is pulled back onto an end (the first two control points at one place, or the last two), which Kerf's
    // spline can't be solved with; handles meeting each other in the middle (P1 = P2) are an ordinary curve (the review).
    private static bool Doubled(IReadOnlyList<P2> points)
    {
        var tolerance = 1e-9 * Math.Max(1, (points[^1] - points[0]).Length);
        return (points[1] - points[0]).Length <= tolerance || (points[^1] - points[^2]).Length <= tolerance;
    }

    // Whether control points lie along one line, in any order.
    private static bool Collinear(IReadOnlyList<P2> points)
    {
        var (a, b) = (points[0], points[^1]);
        var d = b - a;
        var length = d.Length;
        return length > 0 && points.All(p => Math.Abs(((p - a).X * d.Y) - ((p - a).Y * d.X)) / length <= 1e-12 * Math.Max(1, length));
    }

    private static Curve Line(P2 from, P2 to, Piece piece, bool construction, (double, double) span) =>
        new("line", [from, to]) { From = piece, Construction = construction, Span = span, Level = from.Y == to.Y, Upright = from.X == to.X };

    // A DXF's B-spline as the sketch's: one spline of the same points where its knots are clamped and evenly spaced and its
    // degree is the one a sketch's spline of that many points has (Kerf's own spline, exactly); else cut at its knots into
    // its spans, each a Bézier curve, exactly (a line each, for a spline of degree 1). Refused where it is rational (weights
    // that differ) or of a degree past three.
    private static (IReadOnlyList<Curve> Curves, string? Why) Spline(SplinePiece s, bool construction)
    {
        var p = s.Degree;
        if (s.Weights is { } weights && weights.Any(w => Math.Abs(w - weights[0]) > 1e-12 * Math.Abs(weights[0])))
        {
            return ([], Invariant($"a rational spline (its control points weighted differently), which a sketch's spline can't be"));
        }

        if (p > 3)
        {
            return ([], Invariant($"a spline of degree {p}, and a sketch's spline is quadratic or cubic"));
        }

        var n = s.Control.Count;
        if (p >= 2 && Sketching.Drawing.SplineDegree(n) == p && Uniform(s))
        {
            return Doubled(s.Control)
                ? ([], "a spline with two control points at one place, which a sketch's spline can't hold")
                : ([new Curve("spline", [.. s.Control]) { From = s, Construction = construction }], null);
        }

        var (u0, u1) = (s.Knots[p], s.Knots[n]);
        var made = new List<Curve>();
        for (var k = p; k < n; k++)
        {
            var (a, b) = (s.Knots[k], s.Knots[k + 1]);
            if (!(b > a))
            {
                continue;
            }

            // The span's Bézier points: the blossom of its ends, a taken p − m times and b m times.
            var points = new P2[p + 1];
            for (var m = 0; m <= p; m++)
            {
                points[m] = Blossom(s, k, [.. Enumerable.Repeat(a, p - m), .. Enumerable.Repeat(b, m)]);
            }

            var span = ((a - u0) / (u1 - u0), (b - u0) / (u1 - u0));
            if (p == 1)
            {
                if ((points[1] - points[0]).Length >= 1e-9)
                {
                    made.Add(Line(points[0], points[1], s, construction, span));
                }
            }
            else
            {
                made.Add(new Curve("spline", points) { From = s, Construction = construction, Span = span });
            }
        }

        // Each span begins exactly where the one before it ends, as the curve does.
        for (var i = 1; i < made.Count; i++)
        {
            made[i].Points[made[i].StartAt!.Value] = made[i - 1].Points[made[i - 1].EndAt!.Value];
        }

        return made.Count == 0 ? ([], "a spline of no length")
            : made.Any(c => c.Kind == "spline" && Doubled(c.Points)) ? ([], "a spline with two control points at one place, which a sketch's spline can't hold")
            : (made, null);
    }

    // Whether a spline's knots are clamped (its first and last each repeated its degree and once more) and evenly spaced
    // between, as Kerf's own spline's are, whatever their scale.
    private static bool Uniform(SplinePiece s)
    {
        var (p, n, k) = (s.Degree, s.Control.Count, s.Knots);
        var (a, b) = (k[0], k[^1]);
        var tolerance = 1e-12 * Math.Max(1, Math.Abs(b - a));
        if (k.Count != n + p + 1 || !(b > a))
        {
            return false;
        }

        var spans = n - p;
        for (var i = 0; i < k.Count; i++)
        {
            var wanted = i <= p ? a : i >= n ? b : a + ((b - a) * (i - p) / spans);
            if (Math.Abs(k[i] - wanted) > tolerance)
            {
                return false;
            }
        }

        return true;
    }

    // The blossom (polar form) of a non-rational B-spline at the span starting at knot k, at the parameters given (as many as
    // its degree): de Boor's rule with a parameter of its own at each level. With a span's ends, its Bézier points.
    private static P2 Blossom(SplinePiece s, int k, double[] t)
    {
        var p = s.Degree;
        var d = new P2[p + 1];
        for (var j = 0; j <= p; j++)
        {
            d[j] = s.Control[k - p + j];
        }

        for (var r = 1; r <= p; r++)
        {
            for (var j = p; j >= r; j--)
            {
                var i = k - p + j;
                var den = s.Knots[i + p - r + 1] - s.Knots[i];
                var alpha = den == 0 ? 0 : (t[r - 1] - s.Knots[i]) / den;
                d[j] = ((1 - alpha) * d[j - 1]) + (alpha * d[j]);
            }
        }

        return d[p];
    }

    private static ErrorValue Inexact(IReadOnlyList<NotExact> inexact, string name)
    {
        const int named = 5;
        var listed = inexact.Take(named).Select(n => Invariant($"{n.Why}, from {Point(n.Piece.Start)} to {Point(n.Piece.End)}")).ToList();
        var more = inexact.Count > named ? Invariant($"; and {inexact.Count - named:N0} more") : "";
        return new ErrorValue(InexactCode,
            Invariant($"{name} can't be made editable exactly: {(inexact.Count == 1 ? "a curve of it is" : $"{inexact.Count:N0} of its curves are")} ") +
            $"no kind a sketch holds as it is, and Swarf doesn't approximate: {string.Join("; ", listed)}{more}.")
        {
            Try = "Keep it fixed to its file and draw over it in a sketch of your own; or, in the program that made it, turn those curves into circular arcs, " +
                  "whole ellipses, or quadratic or cubic Béziers, and import it again.",
        };
    }

    private static string Point(P2 p) => $"({InWords.Figure(p.X, DrawingSketch.N(Math.Round(p.X, 3) + 0.0), 3)}, {InWords.Figure(p.Y, DrawingSketch.N(Math.Round(p.Y, 3) + 0.0), 3)}) mm";

    // ----- Names, joins and the sketch

    private static void Name(List<Curve> curves)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var curve in curves)
        {
            var n = counts[curve.Kind] = counts.GetValueOrDefault(curve.Kind) + 1;
            curve.Name = curve.Kind + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // Ends that meet in the file (within the importer's own Closes, as its paths are joined) made one point, and held so:
    // an arc's end where there is one (its circle puts it there), else the first's. A meeting is every end within Closes of
    // its first end, never a chain of ends each near the next (the review: five ends 0.9e-6 apart made one point across
    // 3.6e-6); an end near a meeting's other ends but not its first is a place that can't be joined, and given back to be
    // said. Each meeting held by a chain of coincident constraints, one fewer than the ends that meet, so none is held
    // twice. Found by a grid of that size, so a large drawing costs no more than its ends.
    private static (List<(string A, string B)> Coincident, List<P2> Apart) Joined(List<Curve> curves, CancellationToken cancellationToken)
    {
        var ends = new List<(Curve Curve, int At, string Reference)>();
        foreach (var c in curves)
        {
            if (c.StartAt is { } s && c.EndAt is { } e)
            {
                ends.Add((c, s, c.Name + ".start"));
                ends.Add((c, e, c.Name + ".end"));
            }
        }

        var cell = DrawingSketch.Closes;
        (long, long) Key(P2 p) => ((long)Math.Floor(p.X / cell), (long)Math.Floor(p.Y / cell));
        P2 At(int i) => ends[i].Curve.Points[ends[i].At];
        IEnumerable<int> Near(Dictionary<(long, long), List<int>> grid, P2 p)
        {
            var (kx, ky) = Key(p);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    foreach (var j in grid.GetValueOrDefault((kx + dx, ky + dy)) ?? [])
                    {
                        yield return j;
                    }
                }
            }
        }

        // Meetings by their first end; every end placed so far, to find those near a meeting but not its first.
        var firsts = new Dictionary<(long, long), List<int>>();
        var placed = new Dictionary<(long, long), List<int>>();
        var meetingOf = new int[ends.Count];
        var meetings = new List<List<int>>();
        var apart = new List<P2>();
        for (var i = 0; i < ends.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var at = At(i);
            // A line's own two ends are never one point (a line of no length was dropped when read).
            var joined = Near(firsts, at).FirstOrDefault(m => (At(meetings[m][0]) - at).Length <= DrawingSketch.Closes &&
                                                              !meetings[m].Any(j => ReferenceEquals(ends[j].Curve, ends[i].Curve) && ends[i].Curve.Kind == "line"), -1);
            if (joined >= 0)
            {
                meetings[joined].Add(i);
                meetingOf[i] = joined;
            }
            else
            {
                if (Near(placed, at).Any(j => (At(j) - at).Length <= DrawingSketch.Closes && !ReferenceEquals(ends[j].Curve, ends[i].Curve)))
                {
                    apart.Add(at);
                }

                meetings.Add([i]);
                meetingOf[i] = meetings.Count - 1;
                (firsts.TryGetValue(Key(at), out var f) ? f : firsts[Key(at)] = []).Add(meetings.Count - 1);
            }

            (placed.TryGetValue(Key(at), out var list) ? list : placed[Key(at)] = []).Add(i);
        }

        var coincident = new List<(string, string)>();
        foreach (var members in meetings.Where(m => m.Count > 1))
        {
            var first = members.FirstOrDefault(m => ends[m].Curve.Rigid, members[0]);
            var point = ends[first].Curve.Points[ends[first].At];
            foreach (var m in members)
            {
                ends[m].Curve.Points[ends[m].At] = point;
            }

            for (var k = 1; k < members.Count; k++)
            {
                coincident.Add((ends[members[k - 1]].Reference, ends[members[k]].Reference));
            }
        }

        return (coincident, apart);
    }

    // The sketch node in the import's place: its id, name, plane and suppression the import's; its geometry, then its joins,
    // then the lines held level or upright.
    private static Node Sketch(Node import, List<Curve> curves, List<(string A, string B)> coincident, bool closedPaths)
    {
        static Literal Point(P2 p) => new(new VectorValue(p.X + 0.0, p.Y + 0.0, 0));
        static Literal Length(double x) => new(new NumberValue(x, Dimension.Length));
        var nodes = new List<Node>();
        var ids = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        foreach (var c in curves)
        {
            (string, Argument)[] arguments = c.Kind switch
            {
                "line" => [("start", Point(c.Points[0])), ("end", Point(c.Points[1]))],
                "arc" => [("center", Point(c.Points[0])), ("start", Point(c.Points[1])), ("end", Point(c.Points[2]))],
                "circle" => [("center", Point(c.Points[0])), ("radius", Length(c.Size))],
                "ellipse" => [("center", Point(c.Points[0])), ("major", Point(c.Points[1])), ("minor", Length(c.Size))],
                _ => [("points", SketchNodes.Points(c.Points.Select(p => (Value)Point(p).Value)))],
            };
            var node = Node.Create(SketchNodes.OperationOf(c.Kind), 1, arguments).WithName(c.Name);
            if (c.Construction)
            {
                node = node.WithArgument("construction", new Literal(new BooleanValue(true)));
            }

            ids[c.Name] = node.Id;
            nodes.Add(node);
        }

        Argument Reference(string reference)
        {
            var (entity, part) = reference.Split('.') is [var e, var pt] ? (e, pt) : (reference, (string?)null);
            var root = new NodeReference(ids[entity]);
            return part is null ? root : new PathReference(root, SchematiqList.Create<PathStep>(new NameStep(part)));
        }

        foreach (var (a, b) in coincident)
        {
            nodes.Add(Node.Create(SketchNodes.OperationOf("coincident"), 1, ("a", Reference(a)), ("b", Reference(b))));
        }

        foreach (var c in curves.Where(c => c.Level || c.Upright))
        {
            nodes.Add(Node.Create(SketchNodes.OperationOf(c.Level ? "horizontal" : "vertical"), 1, ("a", Reference(c.Name))));
        }

        // Its Faces from (C20): Every closed path, written; Every region, the default, which a sketch without it has.
        var arguments2 = import.Arguments.TryGetValue("plane", out var plane) ? Node.Args(("plane", plane)) : Node.Args();
        if (closedPaths)
        {
            arguments2 = arguments2.SetItem(SketchNodes.FacesFrom, new Literal(new ChoiceValue(SketchNodes.ClosedPaths)));
        }
        return import with
        {
            Operation = Flow.Sketch, Version = 1, Arguments = arguments2,
            Blocks = SchematiqList.Create(Block.Of(SketchNodes.Nodes, [.. nodes])),
        };
    }

    // ----- The check, before anything is given

    // The sketch solved as the evaluator solves it, and compared with the drawing. A fault, Swarf's own, where the solve fails
    // or holds anything twice, a point moves or a curve isn't the file's (the same whichever Faces from); and why this Faces
    // from can't hold it, in words, where its faces or open curves differ from the drawing's, or Every closed path can't be
    // said of them (they branch). Each a refusal, never a sketch given.
    private static (Tally? Tally, ErrorValue? Fault, string? Cant) Check(Node sketch, List<Curve> curves, SketchValue drawing, DrawingSketch.Planned plan, string name, Tally tally,
        bool closedPaths)
    {
        ErrorValue Differs(string what, string? detail = null) => new(DiffersCode,
            $"{name} wasn't made editable: the sketch made of it {what}, so it wouldn't be the same drawing. This is a fault in Swarf, not in the file; please report it.")
        {
            Detail = detail,
            Try = "Keep it fixed to its file, and draw over it in a sketch of your own.",
        };

        var (input, problem, _) = SketchInput.Of(sketch);
        if (input is null)
        {
            return (null, Differs("couldn't be read", InWords.NotKerfs(problem)), null);
        }

        var solved = ConstrainedSketches.Solve(input, new Dictionary<string, Value>(), closedPaths);
        // Every closed path can't be said of these curves (they branch, a loop crosses itself, a face too thin to judge):
        // not a fault, but why that choice can't hold the drawing.
        if (solved.Result is ErrorValue { Code: SketchFaces.Branches or SketchFaces.CrossesItself or SketchFaces.TooThin or SketchFaces.NotClosed or SketchFaces.Failed } cannot)
        {
            return (null, null, cannot.Carrying.Message);
        }

        if (solved.Result is ErrorValue || solved.Solution is not { } solution || solved.Failed)
        {
            return (null, Differs("couldn't be solved", InWords.NotKerfs((solved.Result as ErrorValue)?.Carrying.Message)), null);
        }

        // Held twice, or held against itself: what Make editable adds must leave nothing of the kind.
        if (solution.Diagnostics.FirstOrDefault(i => i.Code.Value is "sketching.redundant" or "sketching.conflicting") is { } twice)
        {
            return (null, Differs("holds something twice", twice.Message), null);
        }

        var entities = solution.Entities.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var (moved, deviation) = (0.0, 0.0);
        foreach (var c in curves)
        {
            if (!entities.TryGetValue(c.Name, out var entity))
            {
                return (null, Differs($"lost {c.Name}"), null);
            }

            moved = Math.Max(moved, Moved(c, entity));
            deviation = Math.Max(deviation, Deviation(c, entity));
        }

        if (moved > DrawingSketch.Closes)
        {
            return (null, Differs(Invariant($"moved a point {InWords.Figure(moved, Invariant($"{moved:0.###e0}"))} mm when first solved")), null);
        }

        if (deviation > Exactly + DrawingSketch.Closes)
        {
            return (null, Differs(Invariant($"has a curve {InWords.Figure(deviation, Invariant($"{deviation:0.###e0}"))} mm from the file's")), null);
        }

        if (solved.Result is not SketchValue made)
        {
            return (null, Differs("has no faces or curves"), null);
        }

        if (Faces(made.Sketch, drawing.Sketch) is { } faces)
        {
            return (null, null, faces + (closedPaths ? "." : ": every area its curves enclose would be a face, a hole's inside too, and an open line across a face would divide it."));
        }

        // Its open curves, as long as the drawing's: none of them joined into a loop with others, so enclosing or dividing a
        // face, and none added. The sketch keeps as open curves those its joins leave enclosing nothing (SketchInput.Loose).
        var open = plan.Open.SelectMany(p => p).Sum(p => DrawingSketch.EdgeOf(p).Length);
        var looseIds = input.Loose;
        var loose = solution.Edges(includeReferences: true).Where(e => looseIds.Contains(e.Id)).Sum(e => e.Edge.Length);
        if (Math.Abs(open - loose) > 1e-6 * Math.Max(1, open))
        {
            return (null, null, $"its open curves would enclose or divide faces ({InWords.Figure(open, DrawingSketch.N(open))} mm of open curves in the drawing, {InWords.Figure(loose, DrawingSketch.N(loose))} mm in the sketch).");
        }

        return (tally with { Moved = moved, Deviation = deviation }, null, null);
    }

    // How far a curve's points moved in the solve: its every point, a circle's radius and an ellipse's minor radius.
    private static double Moved(Curve c, SketchEntity entity)
    {
        static double D(P2 a, Point2D b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
        return entity switch
        {
            SketchLine l => Math.Max(D(c.Points[0], l.Start), D(c.Points[1], l.End)),
            SketchArc a => Math.Max(D(c.Points[0], a.Center), Math.Max(D(c.Points[1], a.Start), D(c.Points[2], a.End))),
            SketchCircle o => Math.Max(D(c.Points[0], o.Center), Math.Abs(o.Radius - c.Size)),
            SketchEllipse e => Math.Max(Math.Max(D(c.Points[0], e.Center), D(c.Points[1], e.MajorAxisEnd)), Math.Abs(e.MinorRadius - c.Size)),
            SketchSpline s => s.ControlPoints.Select((q, i) => D(c.Points[i], q)).Max(),
            _ => double.MaxValue,
        };
    }

    // How far the solved curve is from the file's piece it stands for, at points along both by the same parameter (the
    // angle round an arc or an ellipse, a spline's own), so a curve the same shape but another way round, or another
    // length, is far.
    private static double Deviation(Curve c, SketchEntity entity)
    {
        static double D(P2 a, Point2D b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
        const int n = 16;
        var worst = 0.0;
        for (var i = 0; i <= n; i++)
        {
            var s = (double)i / n;
            var at = c.Span.From + (s * (c.Span.To - c.Span.From));
            var (file, sketch) = (c.From, entity) switch
            {
                (LinePiece l, SketchLine e) => (l.Along(at), Lerp(e.Start, e.End, s)),
                // A straight Bézier runs along its line at its own pace: measured by how far from the line it is.
                (BezierPiece b, SketchLine e) => (b.At(at), Along(e, b.At(at))),
                (SplinePiece p, SketchLine e) => (p.Along(at), Lerp(e.Start, e.End, s)),
                (BezierPiece b, SketchSpline e) => (b.At(at), e.Evaluate(s * e.Spans)),
                (SplinePiece p, SketchSpline e) => (p.Along(at), e.Evaluate(s * e.Spans)),
                (ConicPiece k, SketchArc e) => (Unturned(k, at), ArcAt(e, s)),
                (ConicPiece k, SketchCircle e) => (Unturned(k, at), CircleAt(e, k, at)),
                (ConicPiece k, SketchEllipse e) => (Unturned(k, at), SketchGeometry.Ellipse(e.Center, e.MajorAxisEnd, e.MinorRadius)!(k.From + (at * (k.To - k.From)))),
                _ => (new P2(double.MaxValue, 0), new Point2D(0, 0)),
            };
            worst = Math.Max(worst, D(file, sketch));
        }

        return worst;
    }

    private static Point2D Lerp(Point2D a, Point2D b, double s) => new(a.X + (s * (b.X - a.X)), a.Y + (s * (b.Y - a.Y)));

    // The point of a line nearest a point.
    private static Point2D Along(SketchLine l, P2 p)
    {
        var (dx, dy) = (l.End.X - l.Start.X, l.End.Y - l.Start.Y);
        var t = Math.Clamp((((p.X - l.Start.X) * dx) + ((p.Y - l.Start.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
        return new(l.Start.X + (t * dx), l.Start.Y + (t * dy));
    }

    // A conic's point a fraction of the way round it from its parameter's From, counter-clockwise, whichever way the path
    // runs along it; a circle's of its major radius, as Kerf makes it.
    private static P2 Unturned(ConicPiece k, double s)
    {
        var t = k.From + (s * (k.To - k.From));
        var y = new P2(-k.Axis.Y, k.Axis.X);
        var minor = IsCircle(k) ? k.Major : k.Minor;
        return k.Centre + (k.Major * Math.Cos(t) * k.Axis) + (minor * Math.Sin(t) * y);
    }

    private static Point2D ArcAt(SketchArc a, double s)
    {
        var start = Math.Atan2(a.Start.Y - a.Center.Y, a.Start.X - a.Center.X);
        var t = start + (s * a.SweepAngle.Degrees * Math.PI / 180);
        return new(a.Center.X + (a.Radius * Math.Cos(t)), a.Center.Y + (a.Radius * Math.Sin(t)));
    }

    private static Point2D CircleAt(SketchCircle c, ConicPiece k, double s)
    {
        var t = k.From + (s * (k.To - k.From)) + Math.Atan2(k.Axis.Y, k.Axis.X);
        return new(c.Center.X + (c.Radius * Math.Cos(t)), c.Center.Y + (c.Radius * Math.Sin(t)));
    }

    // Why a sketch's faces aren't a drawing's, in words; null where they are the same, face for face: as many, each of one
    // area and box as one of the other's.
    private static string? Faces(Sketch sketch, Sketch drawing)
    {
        var (mine, theirs) = (sketch.Faces(), drawing.Faces());
        if (mine.Count != theirs.Count)
        {
            return Invariant($"it would have {mine.Count:N0} face{(mine.Count == 1 ? "" : "s")} where the drawing has {theirs.Count:N0}");
        }

        static (double Area, double X0, double Y0, double X1, double Y1) Of(Face f)
        {
            var b = Boxes.Of((Shape)f).Box;
            return (f.Area, b.Minimum.X, b.Minimum.Y, b.Maximum.X, b.Maximum.Y);
        }

        var left = mine.Select(Of).ToList();
        foreach (var face in theirs.Select(Of))
        {
            var tolerance = 1e-6 * Math.Max(1, face.Area);
            var size = 1e-6 * Math.Max(1, Math.Max(face.X1 - face.X0, face.Y1 - face.Y0));
            var match = left.FindIndex(m => Math.Abs(m.Area - face.Area) <= tolerance && Math.Abs(m.X0 - face.X0) <= size && Math.Abs(m.Y0 - face.Y0) <= size &&
                                            Math.Abs(m.X1 - face.X1) <= size && Math.Abs(m.Y1 - face.Y1) <= size);
            if (match < 0)
            {
                return Invariant($"a face of {InWords.Figure(face.Area, DrawingSketch.N(face.Area))} mm² would be another shape");
            }

            left.RemoveAt(match);
        }

        return null;
    }
}
