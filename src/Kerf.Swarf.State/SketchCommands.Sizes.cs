using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using SketchDrawing = Kerf.Swarf.Core.Sketching.Drawing;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Sizes typed while drawing (C20, editing a sketch in the view)

    /// <summary>
    /// The size a key typed now would set, in the words the app speaks of it, or null if the tool isn't drawing a shape
    /// that takes one: a shape's first point's X, then (after Tab) its Y, before it's placed (pick by keys, piece D); a
    /// line's Length once it has started, then its Angle; a rectangle's Width, then its Height, once it has its first
    /// corner; a circle's Diameter (as the Circle starter and the palette size one) once it has its centre; an arc's
    /// Radius once it has its centre.
    /// </summary>
    public static string? SizeField(SketchMode m) => Fields(m) is { } fields ? fields[Math.Min(m.Size?.Kept.Count ?? 0, fields.Count - 1)] : null;

    // The sizes typed one after another for where the shape is now, Tab going from each to the next; null for none.
    private static IReadOnlyList<string>? Fields(SketchMode m) => (m.Tool, m.Clicks.Count) switch
    {
        // A polygon's number of sides, typed before its centre is placed, then where its centre goes; then its size, the
        // diameter of its circle.
        (SketchTool.Polygon, 0) => ["Sides", "X", "Y"],
        (SketchTool.Polygon, 1) => ["Diameter"],
        // Where a shape's first point goes, typed before it's placed: held by two dimensions from the origin (the owner's
        // ruling, 4 December 2026). A tangent arc starts from a curve's end, so it has none.
        (_, 0) when TakesXY(m.Tool) => ["X", "Y"],
        (SketchTool.Line, 1) => ["Length", "Angle"],
        (SketchTool.Rectangle or SketchTool.CentreRectangle, 1) => ["Width", "Height"],
        (SketchTool.Circle, 1) => ["Diameter"],
        (SketchTool.Arc, 1) => ["Radius"],
        (SketchTool.ThreePointArc, 2) => ["Radius"],
        // An ellipse's radii, as its dimensions name them: the major once it has its centre, then the minor.
        (SketchTool.Ellipse, 1) => ["Major radius"],
        (SketchTool.Ellipse, 2) => ["Minor radius"],
        (SketchTool.Fillet, _) when m.Chosen.Count == 2 => ["Radius"],
        // A pattern's count, and an offset's distance, typed before the click that places it (C20).
        (SketchTool.PatternLine or SketchTool.PatternCircle, _) => ["Count"],
        (SketchTool.Offset, _) => ["Distance"],
        _ => null,
    };

    /// <summary>Whether a tool's first point can be typed as an X and a Y: every tool that draws from a point it's given.</summary>
    public static bool TakesXY(SketchTool tool) => tool is SketchTool.Line or SketchTool.Rectangle or SketchTool.CentreRectangle or SketchTool.Circle
        or SketchTool.Arc or SketchTool.ThreePointArc or SketchTool.Ellipse or SketchTool.Point or SketchTool.Polygon or SketchTool.Slot
        or SketchTool.RoundedRectangle or SketchTool.Spline;

    /// <summary>What a typed size's box says before it: the field, what's kept before it (a rectangle's width, a point's X,
    /// a line's length; one left empty is the pointer's), and which way a polygon's diameter goes.</summary>
    public static string? SizeLabel(SketchMode m)
    {
        if (Fields(m) is not { } fields || SizeField(m) is not { } field)
        {
            return null;
        }

        if (field == "Diameter" && m.Tool == SketchTool.Polygon)
        {
            return m.Circumscribed ? "Diameter across the flats" : "Diameter across the corners";
        }

        var kept = (m.Size?.Kept ?? []).Select((k, i) => k.Trim().Length > 0 ? $"{fields[i]} {k}" : $"{fields[i]} {(fields[i] == "Sides" ? m.Sides : "at the pointer")}");
        return string.Join(" · ", kept.Append(field));
    }

    /// <summary>Text typed while a shape is drawn: a size started (it starts only on a number, so a tool's letter still
    /// chooses the tool until one is typed), or carried on (then letters are part of it: 25 mm, 1 in).</summary>
    public static AppState SizeType(AppState s, string typed)
    {
        if (s.Sketching is not { } m || SizeField(m) is null)
        {
            return s;
        }

        typed = typed.Replace('−', '-'); // the typographic minus, as a key may give it, read as the one the reader takes
        var size = m.Size is { } going ? going with { Text = going.Text + typed, Problem = null } : new SketchSize(typed, []);
        return s with { Sketching = m with { Size = size, Said = null } };
    }

    /// <summary>A typed size's text as it now stands, from the text box it's typed into (the app's, out of sight); emptied,
    /// back to no size, as Backspace takes it, or to a rectangle's width kept with its height empty.</summary>
    public static AppState SizeText(AppState s, string text) => s.Sketching is { Size: { } size } m && size.Text != text
        ? s with { Sketching = m with { Size = text.Length == 0 && size.Kept.Count == 0 ? null : size with { Text = text, Problem = null } } }
        : s;

    /// <summary>A typed size let go of, the shape still being drawn (the focus gone elsewhere).</summary>
    public static AppState SizeDrop(AppState s) => s.Sketching is { Size: not null } m ? s with { Sketching = m with { Size = null } } : s;

    /// <summary>Whether a key's text starts a size while a shape is drawn: a figure, or a decimal point; or a minus, for a
    /// point's X (left of the origin), where + and − step nothing.</summary>
    public static bool StartsSize(SketchMode m, string typed) =>
        SizeField(m) is { } field && typed.Length == 1 && (char.IsAsciiDigit(typed[0]) || typed[0] is '.' or ',' || field == "X" && typed[0] is '-' or '−');

    /// <summary>Backspace in a typed size: its last character gone; when it's empty, back to a rectangle's width kept, or
    /// no size at all.</summary>
    public static AppState SizeBack(AppState s) => s.Sketching is { Size: { } size } m
        ? s with
        {
            Sketching = m with
            {
                Size = size.Text.Length > 1 || size.Text.Length == 1 && size.Kept.Count > 0 ? size with { Text = size.Text[..^1], Problem = null }
                    : size.Kept.Count > 0 ? new SketchSize(size.Kept[^1], [.. size.Kept.SkipLast(1)])
                    : null,
            },
        }
        : s;

    /// <summary>Tab in a size followed by another: what's typed kept, and the next typed (a rectangle's width, then its
    /// height; a point's X, then its Y; a line's length, then its angle; a polygon's sides, then where its centre goes). A
    /// point's X, or a polygon's sides, may be left empty: the pointer gives the X, the bar the sides.</summary>
    public static AppState SizeTab(AppState s) => s.Sketching is { Size: { } size } m && Fields(m) is { } fields && size.Kept.Count < fields.Count - 1 &&
                                                  (size.Text.Trim().Length > 0 || fields[size.Kept.Count] is "X" or "Sides")
        ? s with { Sketching = m with { Size = new SketchSize("", [.. size.Kept, size.Text.Trim()]) } }
        : s;

    /// <summary>
    /// Enter in a typed size: the shape placed at that size, towards the pointer (a line along it, squared if it's
    /// nearly level or upright, as a click would be; a rectangle's corner on the pointer's side; a circle's rim and an
    /// arc's start that way), and the dimension that holds each size typed added with it, its value as typed (read as the
    /// inspector reads a value, Typing), so what was typed stays true. An arc's radius waits for its last click. What
    /// can't be read, or isn't more than nothing, is said beside the pointer and nothing is drawn.
    /// </summary>
    public static AppState SizeApply(AppState s, Point2D pointer, double tolerance, bool snapping)
    {
        if (s.Sketching is not { Size: not null } m)
        {
            return s;
        }

        // The pointer is a point on the sketch's plane: with the plane not known yet, it can't be read (Click).
        if (Frame(s, m.Node) is null)
        {
            return s with { Sketching = m with { Said = new SketchSaid(Working, false) } };
        }

        if (m is { Tool: SketchTool.Polygon, Clicks.Count: 0 })
        {
            // A number of sides, a whole number, before the centre is placed: nothing is drawn yet, unless where the centre
            // goes was typed after it (Tab).
            var typedSides = m.Size.Kept.Count > 0 ? m.Size.Kept[0] : m.Size.Text;
            if (typedSides.Trim().Length > 0 || m.Size.Kept.Count == 0)
            {
                if (!int.TryParse(typedSides.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sides) ||
                    sides is < FewestSides or > MostSides)
                {
                    return s with { Sketching = m with { Size = m.Size with { Problem = $"Sides must be a whole number from {FewestSides} to {MostSides}: \"{typedSides}\" isn't." } } };
                }

                if (m.Size.Kept.Count == 0)
                {
                    return Sides(s, sides);
                }

                m = m with { Sides = sides };
            }
        }

        if (m.Clicks.Count == 0 && TakesXY(m.Tool))
        {
            // Where the shape's first point goes, typed: placed there exactly, inferring nothing (it's held by what was
            // typed, and a join as well would hold it twice), and held by its dimensions once the shape is added.
            var (click, why) = TypedPoint(s, m, pointer);
            if (click is null)
            {
                return s with { Sketching = m with { Size = m.Size with { Problem = why } } };
            }

            // On a point already drawn, to within Joined (a millionth of a millimetre, the solver's own closeness and a
            // thousandth of the drawing's last place): joined to it, a coincident in place of the two dimensions, which
            // would hold it twice (as both typed 0 join the origin), and said; two points in one place, unjoined, would look
            // joined and come apart at the first drag. Further off but within a click's reach, the dimensions hold it where
            // typed, and the bar says it wasn't joined, so a near miss is never taken for a join. A slot's and a rounded
            // rectangle's first point is no point of theirs to join (Shape holds them by their sides).
            var view = SketchView.Of(s, m.Node);
            Words? said = null;
            var nearest = view is null ? null
                : Points(view).Select(p => (p.Reference, Off: Distance(p.At, click.At))).OrderBy(p => p.Off).ThenBy(p => p.Reference, StringComparer.Ordinal)
                    .Cast<(string Reference, double Off)?>().FirstOrDefault();
            static string Named(string reference) => Core.Sketching.SketchNodes.IsOrigin(reference) ? "the origin" : PointWords(reference);
            if (m.Tool is not (SketchTool.Slot or SketchTool.RoundedRectangle) && nearest is { } on && on.Off <= Joined)
            {
                // The origin, once something holds to it, is among the solve's points: joined as a click there joins it.
                var origin = Core.Sketching.SketchNodes.IsOrigin(on.Reference);
                click = origin ? new SketchClick(click.At, null) { Relation = "origin" } : new SketchClick(click.At, on.Reference);
                said = $"Joined to {Named(on.Reference)}, where the X and Y typed put it: held there by the join, not by two dimensions.";
            }
            else if (nearest is { } near && near.Off <= tolerance)
            {
                said = $"Near {Named(near.Reference)}, not joined: {s.Graph.Settings.ShowLength(near.Off)} from it, held where typed by two dimensions.";
            }

            var placing = m with { Size = null, Said = said is null ? null : new SketchSaid(said, Problem: false) };
            return Place(s with { Sketching = placing }, placing, view, click, tolerance, snapping, typed: true);
        }

        if (m is { Tool: SketchTool.Fillet })
        {
            return FilletTyped(s, m);
        }

        // A pattern's count (a whole number from 1 to 1000), or an offset's distance (a length more than 0), typed before
        // the click that places it: kept for it, nothing drawn yet (C20).
        if (m.Tool is SketchTool.PatternLine or SketchTool.PatternCircle)
        {
            return int.TryParse(m.Size.Text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var count) &&
                   count is >= 1 and <= SketchDerived.Most
                ? Count(s, count) is var counted && counted.Sketching is { } c ? counted with { Sketching = c with { Size = null } } : counted
                : s with { Sketching = m with { Size = m.Size with { Problem = $"Count must be a whole number from 1 to {SketchDerived.Most}, what's copied included: \"{m.Size.Text}\" isn't." } } };
        }

        if (m.Tool == SketchTool.Offset)
        {
            var text = m.Size.Text.Trim();
            var number = text.EndsWith("mm", StringComparison.OrdinalIgnoreCase) ? text[..^2].Trim() : text;
            return double.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 && double.IsFinite(d)
                ? OffsetDistance(s, d) is var placed && placed.Sketching is { } o ? placed with { Sketching = o with { Size = null } } : placed
                : s with { Sketching = m with { Size = m.Size with { Problem = $"The offset's distance is a length more than 0, in millimetres: \"{m.Size.Text}\" isn't." } } };
        }

        var (at, held, problem) = Sized(s, m, pointer, snapping);
        if (problem is not null || at is not { } point)
        {
            return s with { Sketching = m with { Size = m.Size with { Problem = problem } } };
        }

        var going = m with { Size = null, Held = [.. m.Held, .. held], Said = null };
        return Place(s with { Sketching = going }, going, SketchView.Of(s, m.Node), new SketchClick(point, null), tolerance, snapping, typed: true);
    }

    /// <summary>Where the typed size puts the next point, for the preview to draw the shape at that size; null while
    /// nothing that can be read is typed.</summary>
    public static Point2D? SizedPoint(AppState s, SketchMode m, Point2D pointer, bool snapping) =>
        m.Size is null ? null
        : m.Clicks.Count == 0 && TakesXY(m.Tool) ? TypedPoint(s, m, pointer).Click?.At
        : Sized(s, m, pointer, snapping).At;

    // Where a typed size puts the next point, and the dimensions it's held by; or why it can't be taken.
    private static (Point2D? At, IReadOnlyList<(string Kind, Argument Value)> Held, string? Problem) Sized(AppState s, SketchMode m, Point2D pointer, bool snapping)
    {
        if (m.Size is not { } size || SizeField(m) is not { } field || m.Clicks.Count == 0)
        {
            return (null, [], null);
        }

        var texts = size.Text.Trim().Length == 0 && size.Kept.Count > 0 ? size.Kept : [.. size.Kept, size.Text];
        var fields = Fields(m)!;
        var read = new List<(Argument Argument, double Millimetres)>();
        for (var i = 0; i < texts.Count; i++)
        {
            var name = fields[Math.Min(i, fields.Count - 1)];
            if (name == "Angle")
            {
                // A line's angle, from the sketch's X axis counter-clockwise, any number of degrees (−30° is 330°).
                var (angle, degrees, wrong) = Read(s, m.Node, texts[i], Core.Values.Dimension.Angle);
                if (wrong is not null)
                {
                    return (null, [], $"{name}: \"{texts[i]}\" can't be read: {wrong}");
                }

                read.Add((angle!, degrees));
                continue;
            }

            var (argument, value, problem) = Length(s, m.Node, texts[i]);
            if (problem is not null)
            {
                return (null, [], $"{name}: \"{texts[i]}\" can't be read: {problem}");
            }

            if (value <= 0)
            {
                return (null, [], $"{name} must be more than nothing: {texts[i]} isn't.");
            }

            read.Add((argument!, value));
        }

        if (m.Tool == SketchTool.ThreePointArc)
        {
            // Through both ends at that radius, the shorter way round, bulging to the pointer's side: its middle the
            // sagitta, R − √(R² − (c/2)²), from the middle of the chord.
            var (a, b) = (m.Clicks[0].At, m.Clicks[1].At);
            var half = Distance(a, b) / 2;
            var radius = read[0].Millimetres;
            if (radius < half)
            {
                return (null, [], $"Radius must be at least half the distance between the ends, {s.Graph.Settings.ShowLength(half)}: {texts[0]} isn't.");
            }

            var middle = new Point2D((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var (nx, ny) = (-(b.Y - a.Y) / (2 * half), (b.X - a.X) / (2 * half));
            var side = (pointer.X - middle.X) * nx + (pointer.Y - middle.Y) * ny < 0 ? -1 : 1;
            var sagitta = radius - Math.Sqrt(Math.Max(radius * radius - half * half, 0));
            var through = new Point2D(middle.X + side * nx * sagitta, middle.Y + side * ny * sagitta);
            if (ThreePoint(a, b, through) is null)
            {
                // So flat that its middle is in line with its ends as the click checks it (a radius over about 125 times
                // the chord): said, rather than the size quietly dropped and the click waited for.
                return (null, [], $"Radius: {texts[0]} is too large for ends {s.Graph.Settings.ShowLength(2 * half)} apart, as the arc would be all but straight. " +
                                  $"Type one under about {s.Graph.Settings.ShowLength(250 * half)}, or draw a line instead.");
            }

            return (through, [("radius@0", read[0].Argument)], null);
        }

        if (m is { Tool: SketchTool.Ellipse, Clicks.Count: 2 })
        {
            // How far its other axis reaches, square to the first, on the pointer's side; never further than the first, which
            // is its major axis (one that reaches further would be the major, its name untrue).
            var (centre, major) = (m.Clicks[0].At, m.Clicks[1].At);
            var a = Distance(centre, major);
            var b = read[0].Millimetres;
            if (b > a)
            {
                return (null, [], $"Minor radius must be no more than the major radius, {s.Graph.Settings.ShowLength(a)}: {texts[0]} is more. " +
                                  "Draw the longer axis first, or type a smaller one.");
            }

            var (ux, uy) = ((major.X - centre.X) / a, (major.Y - centre.Y) / a);
            var side = (pointer.X - centre.X) * -uy + (pointer.Y - centre.Y) * ux < 0 ? -1 : 1;
            return (new Point2D(centre.X - uy * b * side, centre.Y + ux * b * side), [("minor-radius@0", read[0].Argument)], null);
        }

        var from = m.Clicks[0].At;
        var (dx, dy) = (pointer.X - from.X, pointer.Y - from.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        var d = length > 1e-12 ? new Point2D(dx / length, dy / length) : new Point2D(1, 0);
        if (m.Tool == SketchTool.Line && read.Count > 1)
        {
            // Its angle typed: that way, whichever side the pointer is; held by an angle from the sketch's X axis (Shape).
            var radians = read[1].Millimetres * Math.PI / 180;
            d = new Point2D(Math.Cos(radians), Math.Sin(radians));
            return (new Point2D(from.X + d.X * read[0].Millimetres, from.Y + d.Y * read[0].Millimetres),
                    [("length@0", read[0].Argument), (FromXAxis, read[1].Argument)], null);
        }

        if (snapping && m.Tool == SketchTool.Line && Square(from, pointer) is { } square)
        {
            d = square == "horizontal" ? new Point2D(Math.Sign(dx) is 0 ? 1 : Math.Sign(dx), 0) : new Point2D(0, Math.Sign(dy) is 0 ? 1 : Math.Sign(dy));
        }

        Point2D Along(double by) => new(from.X + d.X * by, from.Y + d.Y * by);
        switch (m.Tool)
        {
            case SketchTool.Line:
                return (Along(read[0].Millimetres), [("length@0", read[0].Argument)], null);
            case SketchTool.Circle:
                return (Along(read[0].Millimetres / 2), [("diameter@0", read[0].Argument)], null);
            case SketchTool.Arc:
                return (Along(read[0].Millimetres), [("radius@0", read[0].Argument)], null);
            case SketchTool.Ellipse:
                // The end of its major axis, that far from its centre, towards the pointer; held by its major radius.
                return (Along(read[0].Millimetres), [("major-radius@0", read[0].Argument)], null);
            case SketchTool.Polygon:
                // Its circle's diameter: a corner (or, round the circle, a side's middle) that far from the centre, towards
                // the pointer. Round it, the circle the sides touch is the second drawn.
                return (Along(read[0].Millimetres / 2), [(m.Circumscribed ? "diameter@1" : "diameter@0", read[0].Argument)], null);
            default:
            {
                // A rectangle: its corner on the pointer's side, its height the pointer's until one is typed. About its
                // centre, the corner is half the width and half the height away.
                var (sx, sy) = (dx < 0 ? -1 : 1, dy < 0 ? -1 : 1);
                var centred = m.Tool == SketchTool.CentreRectangle;
                var height = read.Count > 1 ? read[1].Millimetres : Math.Abs(dy) * (centred ? 2 : 1);
                if (height < 1e-6)
                {
                    return (null, [], "Move the pointer to where the height goes, or press Tab and type it.");
                }

                var part = centred ? 0.5 : 1;
                IReadOnlyList<(string, Argument)> held = read.Count > 1 ? [("length@0", read[0].Argument), ("length@1", read[1].Argument)] : [("length@0", read[0].Argument)];
                return (new Point2D(from.X + sx * read[0].Millimetres * part, from.Y + sy * height * part), held, null);
            }
        }
    }

    // A length typed, read as the inspector reads a dimension's value (Typing), seen from the end of the sketch where the
    // dimension will go: its argument as typed, and what it comes to in millimetres; or why it can't be read.
    private static (Argument? Argument, double Millimetres, string? Problem) Length(AppState s, NodeId sketch, string text) =>
        Read(s, sketch, text, Core.Values.Dimension.Length);

    // A number of a kind typed (a length in millimetres, an angle in degrees), read so.
    private static (Argument? Argument, double Value, string? Problem) Read(AppState s, NodeId sketch, string text, Core.Values.Dimension kind)
    {
        var nodes = s.Graph.Find(sketch) is { } place ? SketchNodes.NodesOf(place.Node) : null;
        var parsed = Typing.Read(s.Graph, nodes is { Count: > 0 } ? nodes[^1].Id : sketch, kind, text);
        if (parsed.Argument is not { } argument)
        {
            return (null, 0, parsed.Problem);
        }

        return Expressions.Value(s, argument) switch
        {
            NumberValue n when n.Dimension == kind && double.IsFinite(n.Number) => (argument, n.Number, null),
            null => (null, 0, "what it names isn't worked out yet."),
            ErrorValue e => (null, 0, e.In(s.Graph.Settings.Length).Message),
            _ => (null, 0, kind == Core.Values.Dimension.Angle ? "it isn't an angle." : "it isn't a length."),
        };
    }

    /// <summary>
    /// A size typed that's far bigger than makes sense for the document, said beside the pointer in the warning colour (a
    /// slip of the keys: 1e9 is a line a thousand kilometres long), though the maker can still go on: bigger than the
    /// printer's bed (<paramref name="bed"/>, its largest side, when it's shown), else a hundred times as big as what's drawn
    /// (or a metre, for a sketch with next to nothing in it). Null for a size that makes sense, or one that can't be read
    /// (that's said as a problem).
    /// </summary>
    public static string? SizeWarning(AppState s, SketchMode m, double? bed = null)
    {
        if (m.Size is not { } size || Fields(m) is not { } fields)
        {
            return null;
        }

        // Only the lengths typed: a number of sides, a count or an angle is no size.
        var largest = 0.0;
        foreach (var (text, field) in size.Kept.Append(size.Text).Select((t, i) => (t, fields[Math.Min(i, fields.Count - 1)])))
        {
            if (text.Trim().Length == 0 || field is "Sides" or "Count" or "Angle")
            {
                continue;
            }

            var (_, value, problem) = Length(s, m.Node, text);
            if (problem is not null)
            {
                return null;
            }

            largest = Math.Max(largest, Math.Abs(value)); // a point's X or Y, left of the origin or below it, by how far
        }

        if (largest == 0)
        {
            return null;
        }

        var settings = s.Graph.Settings;
        if (bed is { } b && b > 0)
        {
            return largest > b ? $"That's {settings.ShowLength(largest)}: bigger than the printer's bed, whose largest side is {settings.ShowLength(b)}. Press Enter if you meant it." : null;
        }

        var extent = Extent(SketchView.Of(s, m.Node));
        var bound = Math.Max(100 * extent, 1000);
        return largest > bound
            ? $"That's {settings.ShowLength(largest)}: far bigger than {(extent > 0 ? $"what's drawn ({settings.ShowLength(extent)} across)" : "a first shape usually is")}. Press Enter if you meant it."
            : null;
    }

    // How far across what's drawn reaches, the larger of its width and its height, in millimetres: none for nothing drawn.
    private static double Extent(SketchView? view)
    {
        // The box round each entity, a circle's and an ellipse's round its curve.
        var points = view is null ? [] : Core.Sketching.SketchGeometry.Drawn(view.Solution).Select(SketchGeometry.Box).SelectMany(b => new[] { b.Min, b.Max }).ToList();

        return points.Count < 2 ? 0 : Math.Max(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));
    }

    /// <summary>The unit a bare number typed as a size is in, to show beside it; none once it has its own, or is a name.</summary>
    public static string? SizeUnit(AppState s, string text) =>
        text.Trim().Length > 0 && text.Trim().All(c => char.IsAsciiDigit(c) || c is '.' or ',' or '-') ? s.Graph.Settings.Length.Written.Trim() : null;

    /// <summary>The unit beside what's typed in a shape's size box now: a length's, or a degree for a line's angle.</summary>
    public static string? SizeUnit(AppState s, SketchMode m) =>
        m.Size is not { } size ? null
        : SizeField(m) is "Angle" ? size.Text.Trim().Length > 0 && size.Text.Trim().All(c => char.IsAsciiDigit(c) || c is '.' or ',' or '-') ? "°" : null
        : SizeField(m) is "Sides" or "Count" ? null
        : SizeUnit(s, size.Text);

    // A shape's lines, with a dimension for each size typed for it (kind@n: of the shape's nth entity), each dimension's
    // value set to what was typed: one undo step, so what was typed is held by the drawing.
    private static AppState AddHeld(AppState s, NodeId node, IReadOnlyList<string> lines, IReadOnlyList<(string Kind, Argument Value)> held)
    {
        // A shape that can't be written into the sketch is never dropped in silence: what wasn't drawn, and why, is said.
        var done = AddHeldOrNot(s, node, lines, held);
        if (lines.Count == 0 || !ReferenceEquals(done.Graph, s.Graph) || done.Sketching?.Said is { Problem: true } || s.Graph.Find(node) is not { } place)
        {
            return done;
        }

        var why = SketchNodes.Add(place.Node, lines, SketchText.Reader(s.Graph, node), s.Graph.Settings.Length).Problem is { } problem
            ? System.Text.RegularExpressions.Regex.Replace(problem, @"^Line \d+: ", "").TrimEnd('.')
            : "the sketch wouldn't take it as it is";
        // The cause says what to do (rename the point called origin); undoing earlier work would be no help, so it isn't offered.
        var said = $"Nothing was drawn: {why}. The sketch is as it was.";
        return done.Sketching is { } m ? done with { Sketching = m with { Said = new SketchSaid(said, Problem: true) } } : done with { Refusal = said };
    }

    // Each held is a kind of the shape's nth entity (length@0), or a dimension's whole line (hdistance origin line1.start,
    // where a typed X and Y hold a point).
    private static AppState AddHeldOrNot(AppState s, NodeId node, IReadOnlyList<string> lines, IReadOnlyList<(string Kind, Argument Value)> held)
    {
        var entities = lines.Select(l => l.Split(' ')).Where(w => w.Length > 1 && SketchDrawing.Entities.Contains(w[0])).Select(w => w[1]).ToList();
        var dimensions = held.Select(h => h.Kind.Contains(' ', StringComparison.Ordinal) ? h.Kind
            : h.Kind.Split('@') is [var kind, var n] && int.Parse(n, System.Globalization.CultureInfo.InvariantCulture) < entities.Count
            ? $"{kind} {entities[int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)]}"
            : null).ToList();
        if (held.Count == 0 || dimensions.Any(d => d is null))
        {
            return Change(s, node, [], lines);
        }

        return Edit(s, node, (sketch, _) =>
        {
            if (SketchNodes.Add(sketch, [.. lines, .. dimensions!], SketchText.Reader(s.Graph, node), s.Graph.Settings.Length).Sketch is not { } added)
            {
                return sketch;
            }

            var nodes = SketchNodes.NodesOf(added);
            var first = nodes.Count - dimensions.Count;
            for (var i = 0; i < dimensions.Count; i++)
            {
                var value = held[i].Value;
                added = SketchNodes.With(added, nodes[first + i].Id, n => n.WithArgument("value", value));
            }

            return added;
        });
    }
}
