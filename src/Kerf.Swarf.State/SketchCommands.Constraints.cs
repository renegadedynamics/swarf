using System.Globalization;
using System.Numerics;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Constraints and dimensions for what's selected

    /// <summary>
    /// A constraint or dimension Kerf's solver takes, as sketch mode offers it (C20): its word in the drawing (the id the
    /// toolbar and the palette hear back), its name, the symbol the view marks it with (so the toolbar's button looks as
    /// the constraint does on the sketch), whether it's a dimension, what it can be put on, as selections of kinds
    /// ("point", "line", "curve" for a circle or an arc, "arc"), and that in words, for saying why it can't be.
    /// </summary>
    public sealed record SketchRelation(string Id, string Name, string Symbol, bool IsDimension, string[][] Fits, string Needs)
    {
        /// <summary>Its label on the toolbar and in the palette: its symbol, then its name; just its name where the symbol is
        /// a word of it (On, Fix), which the view shows on the sketch.</summary>
        public string Label => Symbol == "·" ? Name : $"{Symbol} {Name}";
    }

    /// <summary>
    /// Every constraint and dimension the solver supports that a sketch's drawing can say, in the order the toolbar offers
    /// them: each with every selection it applies to, so none is reachable only by typing the drawing. An ellipse's major
    /// axis is a line from its centre wherever Kerf takes a line's direction (horizontal, parallel, angle, symmetric about
    /// it); a spline is tangent only at its ends, by the end points. (Kerf's references to a face aren't here, as a drawing
    /// has no faces.)
    /// </summary>
    public static IReadOnlyList<SketchRelation> Relations { get; } =
    [
        new("coincident", "Coincident", "●", false, [["point", "point"]], "two points"),
        new("horizontal", "Horizontal", "H", false, [["line"], ["point", "point"], ["ellipse"]], "a line or an ellipse (its major axis), or two points to put level"),
        new("vertical", "Vertical", "V", false, [["line"], ["point", "point"], ["ellipse"]], "a line or an ellipse (its major axis), or two points to put one above the other"),
        new("parallel", "Parallel", "∥", false, [["line", "line"], ["line", "ellipse"], ["ellipse", "ellipse"]], "two lines or ellipses (their major axes)"),
        new("perpendicular", "Perpendicular", "⊥", false, [["line", "line"], ["line", "ellipse"], ["ellipse", "ellipse"]], "two lines or ellipses (their major axes)"),
        new("collinear", "Collinear", "—", false, [["line", "line"], ["line", "ellipse"], ["ellipse", "ellipse"]], "two lines or ellipses (their major axes)"),
        new("equal", "Equal", "=", false, [["line", "line"], ["curve", "curve"]], "two lines, or two circles or arcs"),
        new("tangent", "Tangent", "T", false, [["line", "curve"], ["curve", "curve"], ["line", "ellipse"], ["ellipse", "curve"], ["ellipse", "ellipse"], ["point", "point"]],
            "a line and a circle, an arc or an ellipse, two circles, arcs or ellipses, or a spline's end and the end of a line, an arc or another spline"),
        new("concentric", "Concentric", "○", false, [["curve", "curve"], ["ellipse", "curve"], ["ellipse", "ellipse"]], "two circles, arcs or ellipses"),
        new("on", "On", "·", false, [["point", "line"], ["point", "curve"], ["point", "ellipse"], ["point", "spline"]], "a point and a line, a circle, an arc, an ellipse or a spline"),
        new("on-within", "On, within its ends", "·", false, [["point", "line"], ["point", "arc"]], "a point and a line or an arc"),
        new("midpoint", "Midpoint", "M", false, [["point", "line"], ["point", "arc"]], "a point and a line or an arc"),
        new("symmetric", "Symmetric", "S", false, [["point", "point", "line"], ["point", "point", "point"], ["point", "point", "ellipse"]],
            "two points, then the line, the ellipse (its major axis) or the point to mirror them about"),
        new("fix", "Fix", "·", false, [["point"], ["line"], ["curve"], ["ellipse"], ["spline"]], "one point, line, circle, arc, ellipse or spline"),
        new("length", "Length", "↔", true, [["line"]], "a line"),
        new("distance", "Distance", "↔", true, [["point", "point"], ["point", "line"], ["line", "line"]],
            "two points, a point and a line, or two parallel lines (the gap between them)"),
        new("hdistance", "Horizontal distance", "↔", true, [["point", "point"]], "two points"),
        new("vdistance", "Vertical distance", "↕", true, [["point", "point"]], "two points"),
        new("radius", "Radius", "R", true, [["curve"]], "a circle or an arc"),
        new("diameter", "Diameter", "Ø", true, [["curve"]], "a circle or an arc"),
        new("major-radius", "Major radius", "R", true, [["ellipse"]], "an ellipse"),
        new("minor-radius", "Minor radius", "R", true, [["ellipse"]], "an ellipse"),
        new("angle", "Angle", "°", true, [["line", "line"], ["line", "ellipse"], ["ellipse", "ellipse"]], "two lines or ellipses (their major axes)"),
        new("arc-angle", "Arc angle", "°", true, [["arc"]], "an arc"),
    ];

    // Whether a kind of thing selected is what a selection asks for: a circle or an arc is a curve.
    private static bool Is(string kind, string wanted) => kind == wanted || wanted == "curve" && kind is "circle" or "arc";

    /// <summary>The selected things put in the order a relation takes them (a point before what it's on, the axis of a
    /// symmetry last), if they're a selection it fits; null if they aren't.</summary>
    private static IReadOnlyList<string>? Ordered(SketchRelation relation, IReadOnlyList<string> selected, IReadOnlyList<string> kinds)
    {
        foreach (var fit in relation.Fits.Where(f => f.Length == selected.Count))
        {
            if (fit.Length == 3)
            {
                // Two points and what they mirror about: a line wherever it was picked, else the last point picked.
                var axis = kinds.Select((k, i) => (k, i)).Where(x => x.k is "line" or "ellipse").Select(x => x.i).DefaultIfEmpty(2).First();
                var rest = Enumerable.Range(0, 3).Where(i => i != axis).ToList();
                if (rest.All(i => kinds[i] == "point") && Is(kinds[axis], fit[2]))
                {
                    return [selected[rest[0]], selected[rest[1]], selected[axis]];
                }

                continue;
            }

            if (fit.Length == 1 ? Is(kinds[0], fit[0]) : Is(kinds[0], fit[0]) && Is(kinds[1], fit[1]))
            {
                return selected;
            }

            if (fit.Length == 2 && Is(kinds[1], fit[0]) && Is(kinds[0], fit[1]))
            {
                return [selected[1], selected[0]];
            }
        }

        return null;
    }

    /// <summary>
    /// What can be done to what's selected: the constraints and dimensions that apply to it (each with its symbol and name),
    /// then construction, and delete; for a dimension selected, changing its value and delete. An id the view's toolbar
    /// hears back, and its label.
    /// </summary>
    public static IReadOnlyList<(string Id, string Label)> Offers(AppState s)
    {
        if (s.Sketching is not { Selected.Count: > 0 } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return [];
        }

        var kinds = m.Selected.Select(id => KindOf(view, id)).ToList();
        if (kinds.Any(k => k is "constraint" or "other"))
        {
            // A constraint or a dimension, selected in the graph (each is a node; the view shows its symbol selected):
            // what holds the drawing can be deleted, as Delete does, but nothing fits it as it fits a line or a point.
            // One dimension can have its value typed over, in its box where it's drawn.
            var dimension = kinds is ["constraint"] && view.Solution.Sketch.Constraints.Any(c => c.Id == m.Selected[0] && c.IsDimension);
            return kinds.All(k => k == "constraint") ? dimension ? [("edit", "Change value"), ("delete", "Delete")] : [("delete", "Delete")] : [];
        }

        var offers = Relations.Where(r => Ordered(r, m.Selected, kinds) is { } ordered && Unfit(view, r, ordered) is null).Select(r => (r.Id, r.Label)).ToList();

        // A point's name, for a loft to join at (step 12c of docs/kerf-features.md): not a relation, as it holds nothing.
        if (NameWhyNot(s) is null)
        {
            offers.Add((NameOffer, "Name"));
        }

        // A point entity can be construction (a helper, not a point of the sketch where a hole goes); a line's end can't.
        // A model edge is never part of the faces, so is neither (F11b).
        if (kinds.Count == 1 && (kinds[0] != "point" || !m.Selected[0].Contains('.', StringComparison.Ordinal)) &&
            !view.Drawing.Lines.Any(l => l.Kind == ModelEdges.Kind && l.Words[0] == m.Selected[0]))
        {
            offers.Add(("construction", view.Drawing.IsConstruction(m.Selected[0]) ? "Not construction" : "Construction"));
        }

        offers.Add(("delete", "Delete"));
        return offers;
    }

    /// <summary>
    /// The dimension that fits what's selected (D, as Fusion's and Onshape's dimension does): a line's length, an arc's
    /// radius, a circle's diameter, an ellipse's major radius, two points' or two parallel lines' distance, two lines'
    /// angle; else the first dimension that fits, in the order the bar offers them. With it, the words that say which was
    /// chosen and what else would fit, as it is a guess: "Distance (straight line) added; Horizontal distance or Vertical
    /// distance from the menu instead". Null where none fits.
    /// </summary>
    public static (string Relation, string Said)? Dimensioning(AppState s)
    {
        var offered = Offers(s).Select(o => o.Id).Where(id => Relations.Any(r => r.Id == id && r.IsDimension)).ToList();
        if (offered.Count == 0)
        {
            return null;
        }

        var chosen = offered.Contains("arc-angle") && offered.Contains("radius")
            ? "radius" // an arc: sized by its radius, as drawings size one
            : new[] { "length", "diameter", "major-radius", "distance", "angle" }.FirstOrDefault(offered.Contains) ?? offered[0];
        string Name(string id) => Relations.First(r => r.Id == id).Name;
        var others = offered.Where(id => id != chosen).Select(Name).ToList();
        var name = chosen == "distance" && (offered.Contains("hdistance") || offered.Contains("vdistance")) ? "Distance (straight line)" : Name(chosen);
        var instead = others.Count == 0 ? "" : $"; {(others.Count == 1 ? others[0] : string.Join(", ", others.Take(others.Count - 1)) + " or " + others[^1])} from the menu instead";
        return (chosen, $"{name} added{instead}.");
    }

    /// <summary>Why Construction (Q) can't make what's selected construction, or null where it can: nothing selected (it
    /// then switches the bar's Construction for what's drawn next), or one line, curve or point of the sketch.</summary>
    public static string? ConstructionWhyNot(AppState s)
    {
        if (s.Sketching is not { } m)
        {
            return "Construction is for a sketch: draw one in the view first.";
        }

        if (m.Selected.Count == 0 || Offers(s).Any(o => o.Id == "construction"))
        {
            return null;
        }

        if (SketchView.Of(s, m.Node) is not { } view)
        {
            return "Construction can't be changed while the sketch can't be read: its node says why.";
        }

        if (m.Selected.Count > 1)
        {
            return "Construction makes one thing at a time: select just one line, curve or point.";
        }

        var id = m.Selected[0];
        return KindOf(view, id) switch
        {
            "constraint" or "other" => "A constraint or a dimension can't be construction: select a line, a curve or a point.",
            "point" => "A line's end is part of its line: select the line itself to make it construction.",
            _ => "A model edge is never part of the sketch's faces, so it can't be construction: it's there to hold the sketch to.",
        };
    }

    /// <summary>
    /// Why a constraint or dimension can't be put on what's selected now, in words for the bar (null if it can): for the
    /// palette, which lists every one, so choosing one that doesn't fit says what it needs rather than doing nothing.
    /// </summary>
    public static string? WhyNot(AppState s, string relation)
    {
        if (Relations.FirstOrDefault(r => r.Id == relation) is not { } r)
        {
            return null;
        }

        if (s.Sketching is not { } m)
        {
            return $"{r.Name} is for a sketch: draw one in the view first.";
        }

        if (SketchView.Of(s, m.Node) is not { } view)
        {
            return $"{r.Name} can't be added while the sketch can't be read: its node says why.";
        }

        var kinds = m.Selected.Select(id => KindOf(view, id)).ToList();
        if (Ordered(r, m.Selected, kinds) is { } ordered)
        {
            return Unfit(view, r, ordered);
        }

        var had = m.Selected.Count == 0 ? "nothing is selected" : $"{Said(kinds)} {(m.Selected.Count == 1 ? "is" : "are")} selected";
        return $"{r.Name} needs {r.Needs} selected, and {had}. Click them with Select; Shift adds to the selection.";
    }

    /// <summary>
    /// Why a relation that fits what's selected by its kinds can't be put on it as it lies, in words for the bar (null if it
    /// can). Distance between two lines is the gap between parallel lines: Kerf's Distance(L₁, L₂) is L₁'s start from L₂'s
    /// infinite line, so between lines that aren't parallel it depends on which was picked first, and is no gap a maker
    /// would know (between lines that cross, it's a number with no meaning at all). So it's for lines that are parallel now,
    /// within the solver's tolerance; held so or not (<see cref="Dimension"/> holds them so if nothing does).
    /// </summary>
    private static string? Unfit(SketchView view, SketchRelation r, IReadOnlyList<string> ordered) =>
        r.Id == "distance" && ordered is [var a, var b] && Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == a) is SketchLine l1 &&
        Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == b) is SketchLine l2 && !Parallel(l1, l2)
            ? $"Distance between two lines is the gap between parallel lines, and {a} and {b} aren't parallel. Make them parallel first " +
              "(select both and choose Parallel), or select an end of one line and the other line for the distance from that end."
            : r.Id == "tangent" && ordered is [var p, var q] && p.Contains('.', StringComparison.Ordinal) && !TangentEnds(view, p, q)
            ? $"Tangent between two points is a spline's end held along the end of a line, an arc or another spline, and {p} and {q} aren't such " +
              "ends. Select a spline's start or end and the end of what it should leave or arrive along; for a line and a curve, select the two."
            : null;

    // Whether two points are ends a tangency can be written at: a spline's start or end, and a line's, an arc's or another
    // spline's (Kerf holds a spline tangent at its ends only, along its end leg).
    private static bool TangentEnds(SketchView view, string p, string q)
    {
        Kerf.Sketching.SketchEntity? End(string reference) =>
            reference.Split('.') is [var id, "start" or "end"] && Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == id) is { } e && e is SketchLine or SketchArc or SketchSpline ? e : null;
        return End(p) is { } a && End(q) is { } b && a.Id != b.Id && (a is SketchSpline || b is SketchSpline);
    }

    // Whether two lines are parallel within the solver's tolerance: each one's far end is no further from the other's line,
    // measured from its own start, than Kerf counts as the same place.
    private static bool Parallel(SketchLine l1, SketchLine l2)
    {
        var (u, v) = ((X: l1.End.X - l1.Start.X, Y: l1.End.Y - l1.Start.Y), (X: l2.End.X - l2.Start.X, Y: l2.End.Y - l2.Start.Y));
        var shorter = Math.Min(Math.Sqrt(u.X * u.X + u.Y * u.Y), Math.Sqrt(v.X * v.X + v.Y * v.Y));
        return shorter > 0 && Math.Abs(u.X * v.Y - u.Y * v.X) / shorter <= ConstrainedSketch.Tolerance;
    }

    // What's selected, in words: "a line", "a line and a point", "3 points".
    private static string Said(IReadOnlyList<string> kinds)
    {
        static string A(string kind) => kind switch { "arc" or "ellipse" or "elliptical arc" => "an " + kind, "constraint" => "a constraint", "other" => "a number", _ => "a " + kind };
        if (kinds.Count > 3)
        {
            return $"{kinds.Count} things";
        }

        var words = kinds.Select(A).ToList();
        return words.Count == 1 ? words[0] : $"{string.Join(", ", words.Take(words.Count - 1))} and {words[^1]}";
    }

    // An entity's point (bottom.end) is a point; Kerf knows it only by its entity. What's selected can also be a constraint
    // or a dimension, selected in the graph, which isn't an entity at all (asking Kerf for one as an entity throws), or
    // another of the sketch's nodes, such as a Number.
    // A point of an entity the sketch no longer has (a selection from before an undo) is "other", so nothing asks Kerf
    // for where it is, which throws.
    private static string KindOf(SketchView view, string id) =>
        id.Contains('.', StringComparison.Ordinal) ? (Points(view).Any(p => p.Reference == id) ? "point" : "other")
        : Core.Sketching.SketchGeometry.Drawn(view.Solution).FirstOrDefault(e => e.Id == id) switch
        {
            // A point's name isn't Kerf's constraint, but is selected and deleted as one.
            null => view.Solution.Sketch.Constraints.Any(c => c.Id == id) || view.Drawing.PointsNamed.Any(n => n.Name == id) ? "constraint" : "other",
            var e => SketchGeometry.Kind(e),
        };

    /// <summary>The entities and points whose places put the toolbar beside what's selected: each entity or point itself,
    /// and for a constraint or a dimension, what it holds.</summary>
    public static IEnumerable<string> Beside(SketchView view, IEnumerable<string> selected) =>
        selected.SelectMany(id => view.Solution.Sketch.Constraints.FirstOrDefault(c => c.Id == id) is { } c ? c.References
            : view.Drawing.PointsNamed.FirstOrDefault(n => n.Name == id) is { Point: { } named } ? [named] : [id]);

    /// <summary>Does what an offer says to the selected entities, one undo step; the selection is kept to go on with.</summary>
    public static AppState Apply(AppState s, Registry registry, string offer)
    {
        if (s.Sketching is not { } m || SketchView.Of(s, m.Node) is not { } view)
        {
            return s;
        }

        if (offer == "edit")
        {
            // From the toolbar beside a dimension, or the palette with anything selected: said if it isn't one dimension,
            // so choosing it doesn't quietly do nothing.
            if (m.Selected is [var only] && DimensionNode(s, m, only) is not null)
            {
                return EditDimension(s, registry, only);
            }

            var had = m.Selected.Count == 0 ? "nothing is selected" : $"{Said([.. m.Selected.Select(id => KindOf(view, id))])} {(m.Selected.Count == 1 ? "is" : "are")} selected";
            return s with
            {
                Sketching = m with { Said = new SketchSaid($"Change value needs one dimension selected, and {had}. Click a dimension's value to select it.", Problem: true) },
            };
        }

        if (offer == "delete")
        {
            // As a delete in the graph is (DeletionOf): what used what goes is handed on or left missing, never left
            // referring to nothing. Where something uses it, the app asks first (MainView), as for any delete.
            return Delete(s, registry);
        }

        if (m.Selected.Count == 0 && offer != NameOffer)
        {
            // Nothing to put it on (the palette lists every constraint): said, so choosing it doesn't quietly do nothing.
            return WhyNot(s, offer) is { } nothing ? s with { Sketching = m with { Said = new SketchSaid(nothing, Problem: true) } } : s;
        }

        var selected = m.Selected;

        if (offer == "construction")
        {
            var construction = !view.Drawing.IsConstruction(selected[0]);
            return Edit(s, m.Node, (sketch, ids) => ids.TryGetValue(selected[0], out var entity)
                ? SketchNodes.With(sketch, entity, n => n.WithArgument("construction", new Literal(new BooleanValue(construction))))
                : sketch);
        }

        if (offer == NameOffer)
        {
            return NameSelected(s, m);
        }

        if (Relations.FirstOrDefault(r => r.Id == offer) is not { } relation)
        {
            return s;
        }

        if (WhyNot(s, offer) is { } why)
        {
            return s with { Sketching = m with { Said = new SketchSaid(why, Problem: true) } };
        }

        var ordered = Ordered(relation, selected, [.. selected.Select(id => KindOf(view, id))])!;
        if (relation.IsDimension)
        {
            return Dimension(s, registry, m.Node, view, relation, ordered);
        }

        var line = relation.Id switch
        {
            "symmetric" => $"symmetric {ordered[0]} {ordered[1]} about {ordered[2]}",
            "on-within" => $"on {ordered[0]} {ordered[1]} within",
            _ => $"{offer} {string.Join(' ', ordered)}",
        };
        var judged = Judge(s, m.Node, [], line, chosen: true);
        if (judged.Refused is { } refused)
        {
            return s with { Sketching = m with { Said = new SketchSaid($"{relation.Name} wasn't added: {refused}", Problem: true) } };
        }

        var added = Change(s, m.Node, judged.Removed, judged.Lines);
        var said = judged.Said is { } words ? new SketchSaid($"{relation.Name} added{words}", Problem: false) { Taken = judged.Taken } : null;
        return added.Sketching is { } after ? added with { Sketching = after with { Said = said } } : added;
    }

    /// <summary>What the banner says of a constraint taken away (<see cref="SketchSaid.Taken"/>), until it's dismissed:
    /// what it held, why it went, and what putting it back does.</summary>
    public static string TakenText(SketchTaken taken) =>
        $"{taken.Held} was taken away when you added {taken.Added}, as {taken.Added} holds what it held. Put it back to keep both: " +
        "the sketch then warns that part of what they hold is held twice. Or undo, to have neither.";

    /// <summary>
    /// A constraint taken away (<see cref="SketchSaid.Taken"/>) put back as it was, one undo step, and what to say of it: put
    /// back, and whether the sketch now warns of what's held twice; or, where it can't be (its sketch gone, what it held
    /// changed since) or needn't be (it's there again: undone), why, the sketch left as it is. Whether that's a problem (it
    /// couldn't be), or the sketch now warns.
    /// </summary>
    public static (AppState State, string Said, bool Problem, bool Warns) PutBack(AppState s, SketchTaken taken)
    {
        if (s.Graph.Find(taken.Sketch) is not { } place)
        {
            return (s, $"{taken.Held} can't be put back: its sketch has gone.", true, false);
        }

        if (SketchText.Of(s.Graph, place.Node).Text.Split('\n').Contains(taken.Line, StringComparer.Ordinal))
        {
            return (s, $"{taken.Held} is in the sketch already, so nothing was put back.", false, false);
        }

        var before = SketchView.Of(s, taken.Sketch);
        var back = Change(s, taken.Sketch, [], [taken.Line]);
        if (ReferenceEquals(back, s))
        {
            return (s, $"{taken.Held} can't be put back: what it held has changed since, so it can't be written into the sketch. Undo to go back to it.", true, false);
        }

        var warns = before is not null && Trial(s, taken.Sketch, [], [taken.Line]) is { } after && Redundant(after) > Redundant(before);
        return (back, warns
            ? $"{taken.Held} was put back. With {taken.Added}, part of what it holds is held twice, so the sketch warns that it's redundant: take one of them away to clear it."
            : $"{taken.Held} was put back.", false, warns);
    }

    /// <summary>
    /// What a constraint holds, in words, by its name and what it's on ("On: p on l", "Horizontal: a", "Midpoint: p of l"):
    /// how a constraint taken away is named, never by Kerf's id, which is its kind and a count, so once it's gone the next
    /// of its kind takes that id and the words would name a constraint that's still there.
    /// </summary>
    private static string Held(SketchConstraint c)
    {
        var r = c.References;
        var what = (c.Kind, r.Length) switch
        {
            (SketchConstraintKind.On, 2) => $"{r[0]} on {r[1]}",
            (SketchConstraintKind.Midpoint, 2) => $"{r[0]} at the middle of {r[1]}",
            (SketchConstraintKind.Symmetric, 3) => $"{r[0]} and {r[1]} about {r[2]}",
            // A pattern's or an offset's copy held to what it copies (request 36): made by its node, never taken away alone.
            (SketchConstraintKind.Translated or SketchConstraintKind.Rotated or SketchConstraintKind.Offset, _) => $"{r[0]}, a copy of {r[1]}",
            _ => string.Join(" and ", r),
        };
        return $"{Named(c)}: {what}";
    }

    // A constraint's line in the sketch's drawing, by Kerf's id: to put it back as it was. Null if it isn't there.
    private static string? LineOf(AppState s, NodeId node, string id)
    {
        if (s.Graph.Find(node) is not { } place || !SketchText.Ids(s.Graph, place.Node).TryGetValue(id, out var constraint))
        {
            return null;
        }

        var written = SketchText.Of(s.Graph, place.Node);
        var at = written.Lines.ToList().IndexOf(constraint);
        return at < 0 ? null : written.Text.Split('\n')[at];
    }

    /// <summary>
    /// What adding a constraint to a sketch does, worked out by solving the sketch with it first: refused, in words, if it
    /// would make a solved sketch fail (the constraints that can't all hold, as Kerf names them) or if it is wholly redundant
    /// (it takes away no freedom: it already holds, as what's there holds it); else the lines to add and the constraints to
    /// take away, with what to say of it.
    /// <para>One the maker <paramref name="chosen"/> (from the toolbar or the palette) that takes away a freedom is added
    /// even where part of it already holds (Kerf's "partly redundant": Collinear on lines joined end to end, whose join
    /// already puts one end on the line; Fix on a point already on a fixed line). Kerf would warn of that for as long as the
    /// sketch has it, a standing warning for doing the natural thing, so the part that isn't redundant is added instead
    /// where it can be said (Parallel, for Collinear on lines that share a point), else a constraint the new one makes
    /// wholly redundant is taken away (an On that a Fix now holds; never a join or a dimension), named by what it held and
    /// kept to be put back; and only failing both is it added as it is, Kerf's warning standing and said.</para>
    /// <para>What Swarf infers (a click's joins and directions, a point dropped on another) is only ever added as it is,
    /// and only where it leaves no warning behind: never substituted, never taking anything away, so a click or a drop adds
    /// exactly what its preview showed. One that isn't clean is refused, saying why (<see cref="Unclean"/>).</para>
    /// <para>Where Kerf says it can't count the freedoms for certain (<c>sketching.ambiguous</c>, before or after: curves
    /// that only just touch), nothing clever is done: what the maker chose is neither substituted, nor takes anything
    /// away, nor is refused as already holding, but added as chosen, Kerf's warnings standing, said; and nothing inferred
    /// is offered. A clash, which fails the solve outright, is still refused.</para>
    /// <para>Kerf tells the two kinds of redundancy apart only in its message's words ("is partly redundant (1 of its 2
    /// equations)"), so they're told apart here by what Kerf counts, the degrees of freedom: a wholly redundant constraint
    /// leaves them as they were. <paramref name="with"/> is added first (a shape's own lines, the inferences before this
    /// one). A sketch whose solve can't be tried (it refers to what isn't worked out yet) is let be: its node says what's
    /// wrong once it's worked out.</para>
    /// </summary>
    private static Judged Judge(AppState s, NodeId node, IReadOnlyList<string> with, string line, bool chosen)
    {
        var fine = new Judged(null, [line], [], null, []);
        if (Trial(s, node, [], with) is not { } before)
        {
            return fine;
        }

        if (Trial(s, node, [], [.. with, line]) is not { } after)
        {
            return ReferenceEquals(Change(s, node, [], [.. with, line]), s) ? fine with { Refused = "it couldn't be written into the sketch." } : fine;
        }

        var (refusal, partly) = Compare(before, after, s.Graph.Settings.Length);
        if (refusal is not null)
        {
            return fine with { Refused = refusal };
        }

        // Kerf can't count the freedoms here for certain (sketching.ambiguous, before or after): nothing clever. What the
        // maker chose is added as chosen, Kerf's warnings standing, said; nothing is inferred.
        if (Uncertain(before, after))
        {
            return !chosen ? fine with { Refused = CantCount }
                : Redundant(after) > Redundant(before) || Ambiguous(after) is not null
                    ? fine with { Said = $"; Kerf can't count the sketch's freedoms here for certain, so it's added as you chose it and Kerf's warnings stand. Kerf: {Core.Values.InWords.Kerfs(Ambiguous(after) ?? Ambiguous(before), s.Graph.Settings.Length)}" }
                    : fine;
        }

        if (!chosen)
        {
            // Inferred: as it is, and only with no warning left that wasn't there before.
            return partly ? fine with { Refused = PartlyHolds }
                : Warnings(after).Any(w => w.Value > Warnings(before).GetValueOrDefault(w.Key)) ? fine with { Refused = LeavesWarning }
                : fine;
        }

        if (!partly)
        {
            return fine;
        }

        var (issues, issue) = NewRedundancies(before, after);

        // Part of it already holds, and the rest takes away a freedom. Holds as well as it would, with no redundancy left:
        // what's wanted of a constraint added in its place, or of the sketch with one taken away.
        bool Clean(SketchView? v) => v is not null && !v.State.StartsWith(NotSolved, StringComparison.Ordinal) && Ambiguous(v) is null &&
                                     Redundant(v) <= Redundant(before) && v.Solution.DegreesOfFreedom == after.Solution.DegreesOfFreedom;
        if (Weaker(line, before) is var (weaker, why) && Clean(Trial(s, node, [], [.. with, weaker])))
        {
            return new Judged(null, [weaker], [], why, []);
        }

        var had = before.Solution.Sketch.Constraints.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var id in issues.SelectMany(i => i.Ids).Distinct(StringComparer.Ordinal))
        {
            // Never a join (taking it away would part what's drawn joined) or a dimension (the maker's size): those stay,
            // and the warning with them.
            if (had.TryGetValue(id, out var c) && !c.IsDimension && c.Kind != SketchConstraintKind.Coincident &&
                LineOf(s, node, id) is { } written && Clean(Trial(s, node, [id], [.. with, line])))
            {
                // Named by what it held, never by its id (Held), and kept to be put back (SketchSaid.Taken).
                var added = Called(line);
                return new Judged(null, [line], [id], $"; {Held(c)} was taken away, as {added} holds what it held. The message above the graph can put it back.",
                                  [new SketchTaken(node, Held(c), written, added)]);
            }
        }

        return fine with
        {
            Said = "; part of it already holds, and nothing could be taken away in its place without changing the sketch (a join or a dimension " +
                   $"is never taken away), so Kerf's warning that it's partly redundant stands. Kerf: {Core.Values.InWords.Kerfs(issue.Message, s.Graph.Settings.Length)}",
        };
    }

    // Why an inferred constraint isn't added, besides a clash and its holding already (Compare): part of it holds already
    // (Kerf would warn it's partly redundant), it would leave another warning, or Kerf can't count the freedoms for certain.
    private const string PartlyHolds = "part of it already holds";
    private const string LeavesWarning = "it would leave a warning";
    private const string CantCount = "Kerf can't count the freedoms here for certain";

    // Kerf's words where it says it can't count a solve's freedoms for certain (curves that only just touch), or null.
    private static string? Ambiguous(SketchView v) => v.Solution.Diagnostics.FirstOrDefault(i => i.Code == SketchingDiagnostics.Ambiguous)?.Message;

    // Whether Kerf says so of either solve, the sketch before a change or after it.
    private static bool Uncertain(SketchView before, SketchView after) => Ambiguous(before) is not null || Ambiguous(after) is not null;

    /// <summary>
    /// Why an inferred constraint wasn't added (<see cref="Judge"/>'s refusal), in a few words for the preview, with what the
    /// maker can do instead: choose it themselves (<paramref name="name"/>, "Coincident"), which adds it as chosen. Null where
    /// nothing is lost by its not being added: it already holds.
    /// </summary>
    private static string? Unclean(string refused, string name) =>
        refused.StartsWith(AlreadyHolds, StringComparison.Ordinal) ? null
        : refused.StartsWith(CantSolve, StringComparison.Ordinal) ? "Moved, not joined: it would clash with what holds it"
        : refused == PartlyHolds ? $"Moved, not joined: part of it holds already. Choose {name} to add it"
        : refused == CantCount ? $"Moved, not joined: Kerf can't be sure of it here. Choose {name} to add it"
        : $"Moved, not joined: it would leave a warning. Choose {name} to add it";

    // How many of each kind of warning a solve has.
    private static Dictionary<string, int> Warnings(SketchView v) =>
        v.Solution.Diagnostics.GroupBy(i => i.Code.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    /// <summary>
    /// A sketch before and after a change, compared (<see cref="Judge"/>, and a dimension's value typed over): why the change
    /// is refused, if it is (a solved sketch that wouldn't solve, or a redundancy that takes away no freedom); else whether
    /// it's partly redundant (a redundancy more, and a freedom fewer).
    /// </summary>
    private static (string? Refused, bool Partly) Compare(SketchView before, SketchView after, Core.Values.NumberUnit unit)
    {
        var solved = !before.State.StartsWith(NotSolved, StringComparison.Ordinal);
        if (solved && after.State.StartsWith(NotSolved, StringComparison.Ordinal))
        {
            return ($"{CantSolve}{after.State[NotSolved.Length..].Trim()}", false);
        }

        // Where Kerf says it can't count the freedoms for certain (curves touching at a point), what it counts can't say
        // a change only repeats what holds: nothing is refused for that, nor judged partly redundant.
        if (!solved || Uncertain(before, after) || Redundant(after) <= Redundant(before))
        {
            return (null, false);
        }

        if (after.Solution.DegreesOfFreedom >= before.Solution.DegreesOfFreedom)
        {
            return ($"{AlreadyHolds}, as what's there holds it, so it would only repeat it. Kerf: {Core.Values.InWords.Kerfs(NewRedundancies(before, after).Last.Message, unit)}", false);
        }

        return (null, true);
    }

    // The redundancies Kerf finds after a change that it didn't before, and the last of them (the one to quote).
    private static (IReadOnlyList<Kerf.Diagnostic> All, Kerf.Diagnostic Last) NewRedundancies(SketchView before, SketchView after)
    {
        var issues = after.Solution.Diagnostics.Where(i => i.Code == SketchingDiagnostics.Redundant && !before.Solution.Diagnostics.Contains(i)).ToList();
        return (issues, issues.LastOrDefault() ?? after.Solution.Diagnostics.Last(i => i.Code == SketchingDiagnostics.Redundant));
    }

    /// <summary>What adding a constraint does (<see cref="Judge"/>): why it's refused, or the lines to add, the constraints
    /// to take away (by Kerf's id, true of the sketch it was judged on), what to say of it, said after "Collinear added",
    /// and what was taken away, by what it held, to be put back.</summary>
    private sealed record Judged(string? Refused, IReadOnlyList<string> Lines, IReadOnlyList<string> Removed, string? Said, IReadOnlyList<SketchTaken> Taken);

    // How a refusal starts when what's added would only repeat what holds the sketch already.
    private const string AlreadyHolds = "it already holds";

    // How a refusal starts when the sketch with the change wouldn't solve; Kerf's words follow.
    private const string CantSolve = "the sketch couldn't be solved with it. ";

    private static int Redundant(SketchView v) => v.Solution.Diagnostics.Count(i => i.Code == SketchingDiagnostics.Redundant);

    // The part of a constraint that isn't redundant where part of it is, as a constraint of its own, and why: Collinear on
    // lines that already share a point is Parallel, as a line through that point parallel to the other is in line with
    // it. Said as it is in the sketch: the lines joined, or an end of one held on the other.
    private static (string Line, string Why)? Weaker(string line, SketchView before)
    {
        if (line.Split(' ') is not ["collinear", var a, var b])
        {
            return null;
        }

        bool Of(string point, string entity) => point.StartsWith(entity + ".", StringComparison.Ordinal);
        var constraints = before.Solution.Sketch.Constraints;
        var joined = constraints.Any(c => c.Kind == SketchConstraintKind.Coincident && c.References is [var p, var q] &&
                                          (Of(p, a) && Of(q, b) || Of(p, b) && Of(q, a)));
        var on = constraints.FirstOrDefault(c => c.Kind == SketchConstraintKind.On && c.References is [var p, var l] &&
                                                 (Of(p, a) && l == b || Of(p, b) && l == a));
        var why = joined ? "the lines are joined, so Parallel puts them in line, and Collinear would repeat the join."
            : on is not null ? $"{on.References[0]} is already on {on.References[1]}, so Parallel puts the lines in line, and Collinear would repeat that On."
            : "part of Collinear already holds, so Parallel puts the lines in line without repeating it.";
        return ($"parallel {a} {b}", $" as Parallel: {why}");
    }

    // A constraint's name, as the toolbar gives it.
    private static string Named(SketchConstraint c)
    {
        var word = SketchInputWord(c.Kind);
        return Relations.FirstOrDefault(r => r.Id == word)?.Name ?? c.Kind.ToString();
    }

    private static string SketchInputWord(SketchConstraintKind kind) => kind switch
    {
        SketchConstraintKind.HorizontalDistance => "hdistance",
        SketchConstraintKind.VerticalDistance => "vdistance",
        SketchConstraintKind.SweepAngle => "arc-angle",
        // A copy's hold is its pattern's or offset's (request 36), not a word of a drawing.
        SketchConstraintKind.Translated or SketchConstraintKind.Rotated or SketchConstraintKind.Offset => "copy",
        _ => kind.ToString().ToLowerInvariant(),
    };

    // The sketch's view with constraints taken away and lines added, solved as the evaluator will (the results of
    // everything else as they are, as only the sketch changed); the view as it is when there's nothing to change; null if
    // it can't be solved here.
    private static SketchView? Trial(AppState s, NodeId node, IReadOnlyList<string> removing, IReadOnlyList<string> adding)
    {
        if (removing.Count == 0 && adding.Count == 0)
        {
            return SketchView.Of(s, node);
        }

        var edited = Change(s, node, removing, adding);
        return ReferenceEquals(edited, s) ? null : SketchView.Of(edited with { Results = s.Results, ResultsOf = edited.Graph }, node);
    }

    // Constraints taken away (by Kerf's id) and lines added at the end of the sketch: one undo step.
    private static AppState Change(AppState s, NodeId node, IReadOnlyList<string> removing, IReadOnlyList<string> adding) =>
        Edit(s, node, (sketch, ids) =>
        {
            var kept = Without(sketch, ids, removing);
            return adding.Count == 0 ? kept : SketchNodes.Add(kept, adding, SketchText.Reader(s.Graph, node), s.Graph.Settings.Length).Sketch ?? sketch;
        });

    private static Node Without(Node sketch, IReadOnlyDictionary<string, NodeId> ids, IEnumerable<string> removing) =>
        removing.Aggregate(sketch, (k, id) => ids.TryGetValue(id, out var gone) ? SketchNodes.Without(k, gone) : k);

    // A dimension of what's selected, at what it measures now (so nothing moves), as a new dimension at the end of the
    // sketch: the maker changes its value there, or makes it refer to a node. One that the sketch already holds is added
    // driven (it measures, shown in brackets), said, rather than as a second, redundant hold on the same size.
    // The way a line runs, or an ellipse's major axis, as Kerf's Angle reads them; null for anything else.
    private static Vector2? Direction(Kerf.Sketching.SketchEntity e) => e switch
    {
        SketchLine l => new Vector2((float)(l.End.X - l.Start.X), (float)(l.End.Y - l.Start.Y)),
        SketchEllipse el => new Vector2((float)(el.MajorAxisEnd.X - el.Center.X), (float)(el.MajorAxisEnd.Y - el.Center.Y)),
        _ => null,
    };

    private static AppState Dimension(AppState s, Registry registry, NodeId node, SketchView view, SketchRelation relation, IReadOnlyList<string> r)
    {
        Point2D At(string id) => view.Solution.Position(id); // a point entity, or an entity's point (bottom.end)
        var (a, b) = (r[0], r.Count > 1 ? r[1] : null);
        double value;
        switch (relation.Id)
        {
            case "length" when view.Solution.Entity(a) is SketchLine l:
                value = Distance(l.Start, l.End);
                break;
            case "radius" or "diameter":
                var radius = view.Solution.Entity(a) switch { SketchCircle c => c.Radius, SketchArc arc => arc.Radius, _ => 0 };
                value = relation.Id == "radius" ? radius : 2 * radius;
                break;
            case "distance" when b is not null && KindOf(view, a) == "line" && KindOf(view, b) == "line" && view.Solution.Entity(a) is SketchLine l1 && view.Solution.Entity(b) is SketchLine l2:
                // Between two lines, as Kerf measures it: the first's start from the second's infinite line, which for the
                // parallel lines it's offered on (Unfit) is the gap between them, whichever was picked first.
                value = Math.Abs(((l2.End.X - l2.Start.X) * (l1.Start.Y - l2.Start.Y)) - ((l2.End.Y - l2.Start.Y) * (l1.Start.X - l2.Start.X))) / Math.Max(Distance(l2.Start, l2.End), 1e-12);
                break;
            case "distance" when b is not null:
                // Between two points, or from a point to a line's infinite line.
                value = KindOf(view, b) == "line" && view.Solution.Entity(b) is SketchLine ln
                    ? Math.Abs(((ln.End.X - ln.Start.X) * (ln.Start.Y - At(a).Y)) - ((ln.Start.X - At(a).X) * (ln.End.Y - ln.Start.Y))) / Math.Max(Distance(ln.Start, ln.End), 1e-12)
                    : Distance(At(a), At(b));
                break;
            case "hdistance" when b is not null:
                value = Math.Abs(At(b).X - At(a).X);
                break;
            case "vdistance" when b is not null:
                value = Math.Abs(At(b).Y - At(a).Y);
                break;
            case "angle" when b is not null && Direction(view.Solution.Entity(a)) is { } u && Direction(view.Solution.Entity(b)) is { } v:
                // Between two lines, or an ellipse's major axis (from its centre to its end) and a line or another's.
                value = Math.Atan2(u.X * v.Y - u.Y * v.X, Vector2.Dot(u, v)) * 180 / Math.PI;
                break;
            case "major-radius" when view.Solution.Entity(a) is SketchEllipse major:
                value = major.MajorRadius;
                break;
            case "minor-radius" when view.Solution.Entity(a) is SketchEllipse minor:
                value = minor.MinorRadius;
                break;
            case "arc-angle" when view.Solution.Entity(a) is SketchArc arc:
                value = arc.SweepAngle.Degrees;
                break;
            default:
                return s;
        }

        // A size of nothing can't be held as one: two points level have no vertical distance to keep, so say what instead.
        if (Math.Abs(value) < 1e-6 && relation.Id is not "angle")
        {
            return s with
            {
                Sketching = s.Sketching! with
                {
                    Said = new SketchSaid($"{relation.Name} wasn't added: it measures nothing now, as what's selected is in one place " +
                                          "that way. Coincident, Horizontal or Vertical holds that.", Problem: true),
                },
            };
        }

        // The gap between two lines is a gap only while they're parallel (Unfit lets only parallel lines through): if
        // nothing holds them so, Parallel is added with it, in the same step, and said, so dragging one doesn't quietly
        // turn the gap into the distance of one line's start from the other.
        IReadOnlyList<string> with = [];
        string? alongside = null;
        if (relation.Id == "distance" && b is not null && KindOf(view, a) == "line" && KindOf(view, b) == "line")
        {
            var parallel = $"parallel {a} {b}";
            switch (Judge(s, node, [], parallel, chosen: true).Refused)
            {
                case null:
                    with = [parallel];
                    alongside = $"with Parallel, as nothing held {a} and {b} parallel and the gap between them is only a gap while they are";
                    break;
                case { } refused when !refused.StartsWith(AlreadyHolds, StringComparison.Ordinal):
                    return s with { Sketching = s.Sketching! with { Said = new SketchSaid($"{relation.Name} wasn't added: Parallel, to hold the lines parallel, {refused}", Problem: true) } };
            }
        }

        // Typed into the new dimension at what it measures now, unnamed: the maker names it, to use it elsewhere, in the
        // graph (docs/sketch-nodes.md: a sketch's sizes are its named dimensions).
        var angle = relation.Id is "angle" or "arc-angle";
        var measured = $"{Math.Round(value, 3).ToString(CultureInfo.InvariantCulture)}{(angle ? "°" : " mm")}";
        var what = string.Join(' ', r);
        var driving = $"{relation.Id} {what} = {measured}";
        // A dimension is one equation, so it's redundant wholly or not at all.
        if (Judge(s, node, with, driving, chosen: true) is { Refused: null } judged)
        {
            var added = Add(s, node, [.. with, driving]);
            var words = alongside is null ? judged.Said is { } w ? $"{relation.Name} added{w}" : null : $"{relation.Name} added {alongside}{judged.Said ?? "."}";
            return added.Sketching is { } after ? added with { Sketching = after with { Said = words is null ? null : new SketchSaid(words, Problem: false) } } : added;
        }

        var driven = Add(s, node, [.. with, $"{relation.Id} {what}"]);
        return driven.Sketching is { } m
            ? driven with
            {
                Sketching = m with
                {
                    Said = new SketchSaid($"{relation.Name} added driven, in brackets{(alongside is null ? "" : $", {alongside}")}: it measures what the sketch already holds, " +
                                          "so a value would only hold it twice. Type a value into it once you've taken away what holds it now.", Problem: false),
                },
            }
            : driven;
    }

    // ----- Edits to the sketch's nodes (docs/sketch-nodes.md, part 2): made to the nodes directly, each one undo step.

    // The drawing as its text, knowing the names of the sketch's other nodes too, so an id a tool gives is free among
    // everything in the sketch (its Numbers as well as its geometry and constraints).
    private static SketchDrawing DrawingOf(AppState s, NodeId node) =>
        (SketchDrawing.Read(SketchText.Of(s.Graph, s.Graph[node]).Text).Drawing ?? SketchDrawing.Read("").Drawing!)
        .Taking(Core.Sketching.SketchNodes.NodesOf(s.Graph[node]).Select(n => n.Name));

    // An edit to a sketch's nodes, given Kerf's ids for them, made through the one way a sketch is written (Redrawn, so its
    // drawing and its model edges are stored of one moment): one undo step. One that can't be stored now is said in the bar.
    private static AppState Edit(AppState s, NodeId node, Func<Node, IReadOnlyDictionary<string, NodeId>, Node> change)
    {
        if (s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        var (edited, problem) = Redrawn(s, node, change);
        if (edited is null)
        {
            return s.Sketching is { } m ? s with { Sketching = m with { Said = new SketchSaid(problem!, Problem: true) } } : s with { Refusal = problem };
        }

        return ReferenceEquals(edited, place.Node) ? s : Commands.Edit(s, s.Graph.Replace(edited), s.Selected);
    }

    // New geometry, constraints or dimensions, in the text form, added at the end of the sketch.
    private static AppState Add(AppState s, NodeId node, IReadOnlyList<string> lines) =>
        Edit(s, node, (sketch, _) => SketchNodes.Add(sketch, lines, SketchText.Reader(s.Graph, node), s.Graph.Settings.Length).Sketch ?? sketch);
}
