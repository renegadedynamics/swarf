using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's drawing (C20, roadmap step 10, docs/constrained-sketches.md), as text: one entity, constraint
/// or dimension a line, in the sketch's XY, in millimetres and degrees: the text form of a sketch's nodes
/// (docs/sketch-nodes.md), which the assistants and the command line read and write and sketch mode draws its marks
/// from. The solve doesn't go through it: it's built from the nodes (<see cref="SketchInput"/>), which this text is
/// written from.
/// <code>
/// line bottom (0, 0) (40, 0)
/// line right (40, 0) (40, 20)
/// coincident bottom.end right.start
/// horizontal bottom
/// length bottom = width        # a number the sketch can see, called width
/// height: length left = 20 mm  # a named dimension, one of the sketch's sizes
/// radius hole = 4 mm           # or a value written here
/// length right                 # no value: driven, it measures
/// </code>
/// Entities are <c>point ID (x, y)</c>, <c>line ID (x, y) (x, y)</c>, <c>circle ID (x, y) RADIUS</c> and
/// <c>arc ID (centre) (start) (end)</c>, counter-clockwise, <c>ellipse ID (centre) (major) MINOR</c> (its major axis from
/// its centre to <c>major</c>, its minor axis a quarter turn counter-clockwise from it, MINOR its minor radius) and
/// <c>spline ID (x, y) (x, y) (x, y) …</c> (a curve steered by three or more control points, from the first to the last:
/// a cubic B-spline, a quadratic with three). A line, circle, arc, ellipse or spline ending <c>construction</c> helps but
/// isn't part of the sketch's faces. A point is part of the sketch as a point (where a hole goes) unless it ends
/// <c>construction</c> too. An entity's points are <c>ID.start</c>, <c>ID.end</c> and <c>ID.center</c>, an ellipse's
/// <c>ID.center</c> and <c>ID.major</c>, a spline's <c>ID.start</c>, <c>ID.p1</c>, …, <c>ID.end</c>, as Kerf names them. Constraints: <c>coincident A B</c>, <c>on POINT CURVE [within]</c>, <c>horizontal LINE</c> or
/// <c>horizontal A B</c> (and vertical), <c>parallel</c>, <c>perpendicular</c>, <c>collinear</c>, <c>tangent</c>,
/// <c>equal</c>, <c>concentric</c> (two each), <c>midpoint POINT CURVE</c>, <c>symmetric A B about LINE</c>,
/// <c>fix TARGET [at (x, y)]</c>; and <c>NAME: name POINT</c>, which holds nothing: the point's name, for a loft to join by. Dimensions: <c>distance A B</c>, <c>hdistance A B</c>, <c>vdistance A B</c>,
/// <c>length LINE</c>, <c>radius CURVE</c>, <c>diameter CURVE</c>, <c>angle LINE LINE</c>, <c>arc-angle ARC</c>,
/// <c>major-radius ELLIPSE</c>, <c>minor-radius ELLIPSE</c>. The sketch's own frame is named by its constraints and
/// dimensions as its geometry is: <c>origin</c>, the point (0, 0), and (draft 37) <c>x-axis</c> and <c>y-axis</c>, lines
/// through it that never move (<c>angle x-axis line1 = 30°</c>). A
/// dimension may say where its value's label goes, placed by hand in sketch mode: <c>label (dx, dy)</c> before any
/// value, how far the label is from the middle of what it measures (a circle's centre), in millimetres; without it the
/// label goes beside what it measures. A model edge (an edge of the model seen on the sketch's plane: D11 of
/// docs/format-4.md, F11b) is <c>model-edge ID</c>: its edge is its node's selector, which the text form doesn't carry (it
/// is the graph's), so the text keeps a model edge there is but can't make one. It is the edge projected onto the sketch's plane, a line, circle or arc
/// held where the model puts it, with the points a line, a circle or an arc has.
/// </summary>
public sealed partial class Drawing
{
    private readonly Dictionary<Line, string> _ids;

    private readonly string[] _text;

    private Drawing(IReadOnlyList<Line> lines, string text)
    {
        _text = text.Split('\n');
        Lines = lines;
        _ids = Ids(lines);
    }

    /// <summary>One line of the drawing: its number (from 1), its kind, its words, its value after "=", and whether
    /// it's construction.</summary>
    public sealed record Line(int Number, string Kind, IReadOnlyList<string> Words, string? Value, bool Construction)
    {
        /// <summary>A dimension's label placed by hand: how far it is from the middle of what it measures. Null: beside
        /// it, where the view puts it.</summary>
        public Point2D? Label { get; init; }

        /// <summary>The name a constraint or dimension was given before it ("width: length bottom = 40 mm"), if any.</summary>
        public string? Name { get; init; }
    }

    public IReadOnlyList<Line> Lines { get; }

    /// <summary>What a line can draw or refer to, each named by its id: a point, line, circle, arc, ellipse or spline, and a
    /// model edge (an edge of the model, <see cref="ModelEdges"/>).</summary>
    public static readonly IReadOnlySet<string> Entities = new HashSet<string> { "point", "line", "circle", "arc", "ellipse", "spline", ModelEdges.Kind };

    /// <summary>What makes geometry from the sketch's own (C20, 22 November 2026): a pattern in a line, a pattern round a
    /// circle, an offset. Each is named by its id, as an entity is, and its geometry is worked out each time the sketch is
    /// solved (<see cref="SketchDerived"/>): a copy is <c>row[2]/hole</c>, an offset's curve <c>wall/bottom</c>.</summary>
    public static readonly IReadOnlySet<string> Derived = new HashSet<string> { SketchNodes.PatternLine, SketchNodes.PatternCircle, SketchNodes.OffsetKind };

    /// <summary>Whether a line is named by its id, first among its words: an entity's, or what makes geometry.</summary>
    public static bool Named(string kind) => Entities.Contains(kind) || Derived.Contains(kind);

    /// <summary>What the maker draws: a point, line, circle, arc, ellipse or spline, where it was drawn. A model edge is
    /// where the model puts it, so it has no drawn position.</summary>
    public static readonly IReadOnlySet<string> Drawn = new HashSet<string> { "point", "line", "circle", "arc", "ellipse", "spline" };

    /// <summary>The curves the maker draws, which make the sketch's faces and paths unless they're construction.</summary>
    public static readonly IReadOnlySet<string> Curves = new HashSet<string> { "line", "circle", "arc", "ellipse", "spline" };

    /// <summary>The curves with two ends, which a path is made of: a line, an arc and a spline. A circle and an ellipse
    /// close on themselves.</summary>
    public static readonly IReadOnlySet<string> Open = new HashSet<string> { "line", "arc", "spline" };

    public static readonly IReadOnlySet<string> Relations = new HashSet<string>
    {
        "coincident", "on", "horizontal", "vertical", "parallel", "perpendicular", "collinear", "tangent", "equal", "concentric",
        "midpoint", "symmetric", "fix", SketchNodes.NameKind,
    };

    public static readonly IReadOnlySet<string> Dimensions = new HashSet<string>
    {
        "distance", "hdistance", "vdistance", "length", "radius", "diameter", "angle", "arc-angle", "major-radius", "minor-radius",
    };

    /// <summary>A 40 × 20 rectangle, fully constrained, its corner at the origin: what a new sketch held until a new sketch
    /// started empty (D11 of docs/format-4.md), kept for the tests and the guide's pictures that draw on one.</summary>
    public const string Rectangle = """
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 20)
        line top (40, 20) (0, 20)
        line left (0, 20) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        horizontal bottom
        horizontal top
        vertical left
        vertical right
        fix bottom.start
        length bottom = 40 mm
        length left = 20 mm
        """;

    [GeneratedRegex(@"\([^)]*\)|[^\s]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^([A-Za-z_][\w ]*?)\s*:(?!\S*\))\s*")]
    private static partial Regex NamePrefix();

    /// <summary>Reads a drawing; or says why it can't, naming the line.</summary>
    public static (Drawing? Drawing, string? Problem) Read(string text)
    {
        var lines = new List<Line>();
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var content = raw.Split('#')[0].Trim();
            if (content.Length == 0)
            {
                continue;
            }

            // A constraint or dimension may be named first, "width: length bottom = 40 mm": a dimension so named is one of
            // the sketch's sizes, used by name (owner, 18 November 2026: no dimensions block).
            string? named = null;
            if (NamePrefix().Match(content) is { Success: true } prefix)
            {
                named = prefix.Groups[1].Value;
                content = content[prefix.Length..].Trim();
            }

            string? value = null;
            var equals = content.IndexOf('=', StringComparison.Ordinal);
            if (equals >= 0)
            {
                value = content[(equals + 1)..].Trim();
                content = content[..equals].Trim();
                if (value.Length == 0)
                {
                    return (null, $"Line {number}: nothing after \"=\": give a number's name, or a value such as {Values.InWords.AsTyped("40 mm")}.");
                }
            }

            var words = Word().Matches(content).Select(m => m.Value).ToList();
            // A number's unit is part of it: a circle's radius 0.2 in is one word, as 40 mm is one value.
            for (var k = words.Count - 1; k > 0; k--)
            {
                if ((NumberUnit.Typed(words[k]) is not null || words[k].Equals("degrees", StringComparison.OrdinalIgnoreCase)) && Typed(words[k - 1]) is (_, null))
                {
                    words[k - 1] += " " + words[k];
                    words.RemoveAt(k);
                }
            }
            var kind = words.Count > 0 ? words[0].ToLowerInvariant() : "";
            words = words.Skip(1).ToList();
            var construction = words.Count > 0 && words[^1].Equals("construction", StringComparison.OrdinalIgnoreCase);
            if (construction)
            {
                words.RemoveAt(words.Count - 1);
            }

            // A dimension's label, placed by hand: "label (dx, dy)", anywhere among its words. Drawings from before it
            // have none, and read as they always did. "label" followed by anything but a bracket is left alone: it may
            // be an entity's id.
            Point2D? label = null;
            var labelAt = words.FindIndex(w => w.Equals("label", StringComparison.OrdinalIgnoreCase));
            if (labelAt >= 0 && labelAt + 1 < words.Count && words[labelAt + 1].StartsWith('('))
            {
                if (!Dimensions.Contains(kind))
                {
                    return (null, $"Line {number}: only a dimension has a label, and {kind} isn't one.");
                }

                if (Point(words[labelAt + 1]) is not { } offset)
                {
                    return (null, $"Line {number}: label takes how far the label is from what it measures: label (dx, dy), in millimetres.");
                }

                label = offset;
                words.RemoveRange(labelAt, 2);
            }

            var problem = !Entities.Contains(kind) && !Relations.Contains(kind) && !Dimensions.Contains(kind) && !Derived.Contains(kind)
                ? $"\"{kind}\" isn't part of a sketch. Entities: {string.Join(", ", Drawn)}, and {ModelEdges.Kind} (an edge of the model); constraints: {string.Join(", ", Relations)}; " +
                  $"dimensions: {string.Join(", ", Dimensions)}; and what copies geometry: {string.Join(", ", Derived)}."
                : value is not null && !Dimensions.Contains(kind) ? $"only a dimension takes a value, and {kind} isn't one."
                : construction && !Drawn.Contains(kind) ? "only a point, line, circle, arc, ellipse or spline can be construction."
                : Named(kind) && words.Count == 0 ? $"a {kind} needs an id: {kind} ID …"
                : null;
            if (problem is not null)
            {
                return (null, $"Line {number}: {problem}");
            }

            if (named is not null && Named(kind))
            {
                return (null, $"Line {number}: a {kind} is named by its id ({kind} {named} …), not before it.");
            }

            lines.Add(new Line(number, kind, words, value, construction) { Label = label, Name = named });
        }

        return (new Drawing(lines, text), null);
    }

    // Each constraint's id, as Kerf's messages will name it: a dimension by its node's name (width), else its kind and a
    // count (horizontal1, horizontal2); the same every time the drawing is read, so a message keeps naming the same one.
    private static Dictionary<Line, string> Ids(IReadOnlyList<Line> lines)
    {
        var used = lines.Where(l => Named(l.Kind)).Select(l => l.Words[0]).Concat([SketchNodes.Origin, SketchNodes.XAxis, SketchNodes.YAxis])
                        .ToHashSet(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var ids = new Dictionary<Line, string>();
        foreach (var line in lines.Where(l => !Named(l.Kind)))
        {
            // Named, by its own name; else by the name of what gives its value (width), as Kerf's messages will say it.
            var named = line.Name ?? (line.Value is { } v && Literal(v) is null ? v : null);
            if (named is not null && used.Add(named))
            {
                ids[line] = named;
                continue;
            }

            var stem = named ?? line.Kind;
            string id;
            do
            {
                counts[stem] = counts.GetValueOrDefault(stem) + 1;
                id = $"{stem}{counts[stem]}";
            }
            while (!used.Add(id));

            ids[line] = id;
        }

        return ids;
    }

    // ----- Editing (sketch mode, docs/constrained-sketches.md part 3): the text is the source, so every edit is to it.

    /// <summary>The drawing's text with lines added at the end.</summary>
    public static string Append(string text, IEnumerable<string> lines) =>
        string.Join('\n', new[] { text.TrimEnd('\n', ' ', '\r') }.Where(t => t.Length > 0).Concat(lines)) + "\n";

    // Names the sketch has that its text doesn't write as an id: its Number nodes, which share the sketch's names (C7).
    private IReadOnlyCollection<string> _alsoTaken = [];

    /// <summary>The drawing, with names besides its own ids that a new id mustn't take: the names of the sketch's other
    /// nodes (its Numbers), which live among its geometry's names, so a new line can't be called what a Number is.</summary>
    public Drawing Taking(IEnumerable<string?> names) =>
        new(Lines, string.Join('\n', _text)) { _alsoTaken = [.. names.OfType<string>()] };

    /// <summary>
    /// The first id from a stem (line1, line2) that nothing in the sketch has: no entity, constraint or dimension in the
    /// text, and no name given by <see cref="Taking"/>. Compared ignoring case, as the graph's names are (C7), so a new
    /// <c>circle1</c> is never given beside a <c>Circle1</c>. For one id; a tool that makes several takes them from one
    /// <see cref="Namer"/>.
    /// </summary>
    public string NewId(string stem) => Namer().Next(stem);

    /// <summary>
    /// Ids for a tool that makes several at once (a rectangle's four lines, a polygon's, what Mirror copies, a fillet's
    /// arc and its helpers): each the first from its stem free among everything the sketch has (as <see cref="NewId"/>),
    /// every id this namer has given already, and <paramref name="also"/> (an axis the tool adds first). One way of making
    /// them for every tool, so none counts on from the first free number into an id the sketch already has (line2 free,
    /// line3 taken).
    /// </summary>
    public Naming Namer(IEnumerable<string>? also = null) =>
        new(Lines.Where(l => Named(l.Kind)).Select(l => l.Words[0]).Concat(_ids.Values).Concat(_alsoTaken).Concat(also ?? []));

    /// <summary>The ids one tool gives, each free among what the sketch has and what this has given (<see cref="Namer"/>).</summary>
    public sealed class Naming(IEnumerable<string> taken)
    {
        private readonly HashSet<string> _taken = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);

        /// <summary>The first from a stem and a number that is free: line1, line2.</summary>
        public string Next(string stem)
        {
            var n = 1;
            while (!_taken.Add($"{stem}{n}"))
            {
                n++;
            }

            return $"{stem}{n}";
        }

        /// <summary>A name as it is if it is free, else counted on: bottom_as_was, bottom_as_was2.</summary>
        public string Named(string name)
        {
            for (var n = 1; ; n++)
            {
                var id = n == 1 ? name : $"{name}{n}";
                if (_taken.Add(id))
                {
                    return id;
                }
            }
        }
    }

    /// <summary>
    /// The text without an entity and everything that refers to it (its constraints and dimensions), or without one
    /// constraint or dimension, by its id. Comments and blank lines stay.
    /// </summary>
    public string Without(string id)
    {
        bool Mentions(Line l) => l.Words.Any(w => w == id || w.StartsWith(id + ".", StringComparison.Ordinal));
        var gone = Lines.Where(l => Named(l.Kind) ? l.Words[0] == id || Derived.Contains(l.Kind) && Mentions(l) || (!Entities.Contains(l.Kind) && Mentions(l)) : Mentions(l) || _ids[l] == id)
                        .Select(l => l.Number).ToHashSet();
        return string.Join('\n', _text.Where((_, i) => !gone.Contains(i + 1)));
    }

    /// <summary>The text with a point, line, circle or arc made construction, or not.</summary>
    public string WithConstruction(string id, bool construction)
    {
        var text = (string[])_text.Clone();
        foreach (var line in Lines.Where(l => Entities.Contains(l.Kind) && l.Words[0] == id && l.Construction != construction))
        {
            var raw = text[line.Number - 1];
            var comment = raw.IndexOf('#', StringComparison.Ordinal);
            var (body, rest) = comment >= 0 ? (raw[..comment], raw[comment..]) : (raw, "");
            body = construction
                ? body.TrimEnd() + " construction"
                : System.Text.RegularExpressions.Regex.Replace(body.TrimEnd(), @"\s+construction$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            text[line.Number - 1] = rest.Length > 0 ? $"{body} {rest}" : body;
        }

        return string.Join('\n', text);
    }

    /// <summary>
    /// The text with every entity drawn where a solution put it (dragging, part 4): its points and radius rewritten,
    /// to the thousandth of a millimetre; construction, comments and every constraint and dimension kept as they were.
    /// The next solve starts from here, so the sketch stays where it was dragged.
    /// </summary>
    public string WithPositions(SketchSolution solution)
    {
        static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // + 0.0: never "-0"
        static string P(Point2D p) => $"({N(p.X)}, {N(p.Y)})";
        var text = (string[])_text.Clone();
        foreach (var line in Lines.Where(l => Drawn.Contains(l.Kind)))
        {
            var id = line.Words[0];
            string? drawn = solution.Entities.FirstOrDefault(e => e.Id == id) switch
            {
                SketchPoint e => $"point {id} {P(e.Position)}",
                SketchLine e => $"line {id} {P(e.Start)} {P(e.End)}",
                SketchCircle e => $"circle {id} {P(e.Center)} {N(e.Radius)}",
                SketchArc e => $"arc {id} {P(e.Center)} {P(e.Start)} {P(e.End)}",
                SketchEllipse e => $"ellipse {id} {P(e.Center)} {P(e.MajorAxisEnd)} {N(e.MinorRadius)}",
                SketchSpline e => $"spline {id} {string.Join(' ', e.ControlPoints.Select(P))}",
                _ => null,
            };
            if (drawn is null)
            {
                continue;
            }

            var raw = text[line.Number - 1];
            var comment = raw.IndexOf('#', StringComparison.Ordinal);
            var indent = raw[..(raw.Length - raw.TrimStart().Length)];
            text[line.Number - 1] = indent + drawn + (line.Construction ? " construction" : "") + (comment >= 0 ? " " + raw[comment..] : "");
        }

        return string.Join('\n', text);
    }

    /// <summary>
    /// The text with a dimension's label placed by hand (by the dimension's id), <paramref name="offset"/> from the middle
    /// of what it measures, to the thousandth of a millimetre; or put back beside it (null). The dimension's words, value
    /// and comment are kept.
    /// </summary>
    public string WithLabel(string id, Point2D? offset)
    {
        static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // + 0.0: never "-0"
        var text = (string[])_text.Clone();
        foreach (var line in Lines.Where(l => Dimensions.Contains(l.Kind) && _ids[l] == id))
        {
            var raw = text[line.Number - 1];
            var comment = raw.IndexOf('#', StringComparison.Ordinal);
            var (body, rest) = comment >= 0 ? (raw[..comment].TrimEnd(), " " + raw[comment..]) : (raw.TrimEnd(), "");
            var equals = body.IndexOf('=', StringComparison.Ordinal);
            var (words, value) = equals >= 0 ? (body[..equals].TrimEnd(), " " + body[equals..]) : (body, "");
            words = LabelWords().Replace(words, "").TrimEnd();
            text[line.Number - 1] = words + (offset is { } o ? $" label ({N(o.X)}, {N(o.Y)})" : "") + value + rest;
        }

        return string.Join('\n', text);
    }

    [GeneratedRegex(@"\s+label\s*\([^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex LabelWords();

        /// <summary>Whether a point, line, circle or arc is construction.</summary>
    public bool IsConstruction(string id) => Lines.Any(l => l.Construction && l.Words[0] == id);

    /// <summary>The id a constraint or dimension line is given in Kerf's sketch (and so in its messages).</summary>
    public string IdOf(Line line) => _ids.TryGetValue(line, out var id) ? id : line.Words[0]; // an entity, a pattern or an offset by its own name

    /// <summary>Whether a constraint or dimension holds something to the sketch's origin (D11).</summary>
    public bool UsesOrigin => Lines.Any(l => !Entities.Contains(l.Kind) && l.Words.Any(SketchNodes.IsOrigin));

    /// <summary>Whether a constraint or dimension holds something to one of the sketch's own axes (draft 37).</summary>
    public bool UsesAxis(string axis) => Lines.Any(l => !Entities.Contains(l.Kind) && l.Words.Contains(axis));

    /// <summary>The names of the dimension nodes the drawing uses.</summary>
    public IReadOnlyList<string> DimensionNames =>
        [.. Lines.Where(l => l.Value is { } v && Literal(v) is null).Select(l => l.Value!).Distinct(StringComparer.Ordinal)];

    /// <summary>The lines, circles, arcs, ellipses and splines that aren't construction: what the sketch's faces are made of.</summary>
    public IReadOnlySet<string> Profile =>
        Lines.Where(l => Curves.Contains(l.Kind) && !l.Construction).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The lines, arcs and splines that aren't construction and enclose nothing (docs/sketch-nodes.md, decision 2): left over once
    /// every curve with an end joined to nothing else is taken away, again and again, so what's left closes on itself.
    /// Ends are joined by a coincident constraint, by an on constraint (a line ending on a circle divides it), or by being
    /// drawn in the same place. Worked out from the drawing alone, so the C# export makes the same sketch. They stay in
    /// the sketch as edges, beside its faces: a path to sweep along.
    /// </summary>
    public IReadOnlySet<string> Loose =>
        LooseOf(
            Lines.Where(l => Open.Contains(l.Kind) && !l.Construction).Select(l =>
            {
                var points = l.Words.Where(w => w.StartsWith('(')).Select(Point).ToList();
                return l.Kind == "arc" ? (l.Words[0], points[1], points[2]) : (l.Words[0], points[0], points[^1]);
            }),
            Lines.Where(l => l.Kind == "coincident" && l.Words.Count == 2).Select(l => (l.Words[0], l.Words[1])),
            Lines.Where(l => l.Kind == "on" && l.Words.Count >= 2).Select(l => l.Words[0]));

    /// <summary>
    /// The rule <see cref="Loose"/> follows, from the curves (lines and arcs that aren't construction, each with its drawn
    /// start and end), the pairs of ends joined by a coincident constraint, and the ends held on a curve by an on
    /// constraint: the text form's and the nodes' (<see cref="SketchInput.Loose"/>) alike, so the two can't differ.
    /// </summary>
    internal static IReadOnlySet<string> LooseOf(IEnumerable<(string Id, Point2D? Start, Point2D? End)> curves,
        IEnumerable<(string A, string B)> coincident, IEnumerable<string> on)
    {
        var profile = curves.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var at = new Dictionary<string, Point2D>(StringComparer.Ordinal);
        foreach (var (id, (_, start, end)) in profile)
        {
            if (start is { } s0 && end is { } e0)
            {
                at[id + ".start"] = s0;
                at[id + ".end"] = e0;
            }
        }

        // Which ends are joined to which, and which are held on a curve.
        var parent = at.Keys.ToDictionary(k => k, k => k, StringComparer.Ordinal);
        string Root(string k) => parent[k] == k ? k : parent[k] = Root(parent[k]);
        void Join(string a, string b)
        {
            if (parent.ContainsKey(a) && parent.ContainsKey(b))
            {
                parent[Root(a)] = Root(b);
            }
        }

        foreach (var (a, b) in coincident)
        {
            Join(a, b);
        }

        var keys = at.Keys.ToList();
        for (var i = 0; i < keys.Count; i++)
        {
            for (var j = i + 1; j < keys.Count; j++)
            {
                if (Math.Abs(at[keys[i]].X - at[keys[j]].X) < 1e-6 && Math.Abs(at[keys[i]].Y - at[keys[j]].Y) < 1e-6)
                {
                    Join(keys[i], keys[j]);
                }
            }
        }

        var held = on.Where(parent.ContainsKey).Select(Root).ToHashSet(StringComparer.Ordinal);
        var left = profile.Keys.ToHashSet(StringComparer.Ordinal);
        var loose = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var counts = left.SelectMany(c => new[] { Root(c + ".start"), Root(c + ".end") }).GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
            var dangling = left.Where(c => new[] { c + ".start", c + ".end" }.Any(e => counts[Root(e)] < 2 && !held.Contains(Root(e)))).ToList();
            if (dangling.Count == 0)
            {
                return loose;
            }

            foreach (var c in dangling)
            {
                left.Remove(c);
                loose.Add(c);
            }
        }
    }

    /// <summary>The sketch's named points: each name, and the point it is held to.</summary>
    public IReadOnlyList<(string Name, string Point)> PointsNamed =>
        [.. Lines.Where(l => l.Kind == SketchNodes.NameKind && l is { Name: not null, Words.Count: 1 }).Select(l => (l.Name!, l.Words[0]))];

    /// <summary>The points that aren't construction, in the order drawn: kept in the sketch as points, where holes go.</summary>
    public IReadOnlyList<string> Points =>
        [.. Lines.Where(l => l.Kind == "point" && !l.Construction).Select(l => l.Words[0])];

    /// <summary>What a drawing has, in words: "4 lines, 1 arc; 9 constraints, 2 dimensions".</summary>
    public string Summary
    {
        get
        {
            static string Of(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";
            var entities = Lines.Where(l => Named(l.Kind)).GroupBy(l => l.Kind).Select(g => Of(g.Count(), g.Key));
            var constraints = Lines.Count(l => Relations.Contains(l.Kind));
            var dimensions = Lines.Count(l => Dimensions.Contains(l.Kind));
            return $"{string.Join(", ", entities.DefaultIfEmpty("nothing drawn"))}; {Of(constraints, "constraint")}, {Of(dimensions, "dimension")}";
        }
    }

    // A value written in the drawing: 40 mm, 1.5 in, 2 cm, 30°, 30 deg, or a bare 40 (a length in millimetres, or a
    // plain number where the line says so); null if it's a node's name or a sum. In millimetres or degrees.
    internal static NumberValue? Literal(string text) =>
        Typed(text) is var (x, unit) ? new NumberValue(unit?.ToValue(x) ?? x, unit?.Dimension ?? Dimension.None) : null;

    /// <summary>A number written in the drawing, as typed: the number and its unit (any of <see cref="NumberUnit"/>'s, or
    /// degrees written "degrees"), the unit null where none is written; null if it isn't one number.</summary>
    public static (double Number, NumberUnit? Unit)? Typed(string text)
    {
        var m = TypedNumber().Match(text.Trim());
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x))
        {
            return null;
        }

        var unit = m.Groups[2].Value.ToLowerInvariant() switch { "" => null, "degrees" => NumberUnit.Degree, var u => NumberUnit.Typed(u) };
        return (x, unit);
    }

    /// <summary>
    /// A number written in the drawing without a unit where a length goes (a point's x or y, a circle's radius, a length's
    /// dimension), or null if every length has its unit: for the assistants' tools in a document whose unit isn't the
    /// millimetre, which refuse a bare length rather than guess (owner's ruling on #158).
    /// </summary>
    public static string? BareLength(Drawing drawing)
    {
        foreach (var line in drawing.Lines)
        {
            foreach (var word in line.Words.Where(x => x.StartsWith('(')))
            {
                if (word.Trim('(', ')').Split(',').Select(c => Typed(c)).FirstOrDefault(c => c is { Unit: null }) is { } bare)
                {
                    return $"Line {line.Number}: {word} has a number without its unit ({NumberValue.Format(bare.Number)})";
                }
            }

            if (line.Kind == "circle" && line.Words.Count > 2 && Typed(line.Words[2]) is { Unit: null } r)
            {
                return $"Line {line.Number}: the radius {NumberValue.Format(r.Number)} has no unit";
            }

            if (line.Kind == "ellipse" && line.Words.Count > 3 && Typed(line.Words[3]) is { Unit: null } minor)
            {
                return $"Line {line.Number}: the minor radius {NumberValue.Format(minor.Number)} has no unit";
            }

            if (line.Value is { } v && !TakesAngle(line.Kind) && Typed(v) is { Unit: null } d)
            {
                return $"Line {line.Number}: the value {NumberValue.Format(d.Number)} has no unit";
            }
        }

        return null;
    }

    [GeneratedRegex(@"^([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)\s*(mm|cm|m|in|ft|°|degrees|deg)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TypedNumber();

    private static bool TakesAngle(string kind) => kind is "angle" or "arc-angle";

    /// <summary>The fewest control points a spline takes: three (a quadratic); four and more make a cubic.</summary>
    public const int FewestSplinePoints = 3;

    /// <summary>A spline's degree by how many control points it has: a cubic, as the rivals' are, but a quadratic with
    /// three, the fewest a curve that isn't a line can have (Kerf needs one more than its degree). Not stored: the count
    /// says it.</summary>
    public static int SplineDegree(int points) => Math.Min(3, points - 1);

    private static int Arity(string kind) => kind switch
    {
        ModelEdges.Kind => 1,
        "point" => 2,
        "line" or "circle" => 3,
        "arc" or "ellipse" => 4,
        "spline" => -2, // its id and three or more points, checked below
        "distance" or "hdistance" or "vdistance" or "angle" => 2,
        "length" or "radius" or "diameter" or "arc-angle" or "major-radius" or "minor-radius" => 1,
        _ => -1, // a constraint, checked as it's added
    };

    /// <summary>What's wrong with a line's points and numbers, if anything: a count of words or a point that can't be read.</summary>
    internal static string? Problem(Line line) => Shape(line).Problem;

    private static (Parsed? Parsed, string? Problem) Shape(Line line)
    {
        // What makes geometry is read with its node (SketchNodes), its values and choices by their words.
        if (Derived.Contains(line.Kind))
        {
            return (new Parsed([], null), null);
        }

        var w = line.Words;
        var arity = Arity(line.Kind);
        if (arity == -2 && w.Count < FewestSplinePoints + 1)
        {
            return (null, $"a spline takes its id and {FewestSplinePoints} or more control points, as in: {Example(line.Kind)}.");
        }

        if (arity >= 0 && w.Count != arity)
        {
            return (null, $"{line.Kind} takes {arity - (Entities.Contains(line.Kind) ? 1 : 0)} {(Entities.Contains(line.Kind) ? "values after its id" : "references")}, " +
                          $"as in: {Example(line.Kind)}.");
        }

        var points = new List<Point2D>();
        foreach (var word in w.Where(x => x.StartsWith('(')))
        {
            if (Point(word) is not { } p)
            {
                return (null, $"\"{word}\" isn't a point: write (x, y), in millimetres.");
            }

            points.Add(p);
        }

        double? radius = null;
        if (line.Kind is "circle" or "ellipse")
        {
            var word = w[line.Kind == "circle" ? 2 : 3];
            if (Literal(word) is not { Dimension: Dimension.Length or Dimension.None, Number: > 0 } r)
            {
                return (null, $"\"{word}\" isn't {(line.Kind == "circle" ? "a radius" : "a minor radius")}: write it in millimetres, more than 0.");
            }

            radius = r.Number;
        }

        if (line.Kind == "spline" && w.Skip(1).FirstOrDefault(x => !x.StartsWith('(')) is { } stray)
        {
            return (null, $"\"{stray}\" isn't a point: a spline takes its control points, each written (x, y), in millimetres.");
        }

        var needed = line.Kind switch { "point" => 1, "line" => 2, "circle" => 1, "arc" => 3, "ellipse" => 2, ModelEdges.Kind => 0, _ => points.Count };
        return points.Count != needed ? (null, $"{line.Kind} needs {needed} point{(needed == 1 ? "" : "s")}, as in: {Example(line.Kind)}.") : (new Parsed(points, radius), null);
    }

    private sealed record Parsed(IReadOnlyList<Point2D> Points, double? Radius);

    private static string Example(string kind) => kind switch
    {
        "point" => "point p (10, 5)",
        "line" => "line bottom (0, 0) (40, 0)",
        "circle" => "circle hole (20, 10) 4",
        "arc" => "arc end (40, 10) (40, 0) (40, 20)",
        "ellipse" => "ellipse oval (20, 10) (35, 10) 8",
        "spline" => "spline wave (0, 0) (10, 10) (20, -10) (30, 0)",
        "major-radius" or "minor-radius" => $"{kind} oval = {Values.InWords.AsTyped("15 mm")}",
        ModelEdges.Kind => "model-edge edge1",
        "distance" or "hdistance" or "vdistance" => $"{kind} a.end b.start = {Values.InWords.AsTyped("10 mm")}",
        "angle" => "angle bottom side = 30°",
        "arc-angle" => "arc-angle end = 180°",
        _ => $"{kind} bottom = {Values.InWords.AsTyped("40 mm")}",
    };

    internal static Point2D? Point(string text)
    {
        var t = text.Trim();
        if (!t.StartsWith('(') || !t.EndsWith(')'))
        {
            return null;
        }

        // Each a length: in millimetres where no unit is written, as where the maker drew always is.
        var parts = t[1..^1].Split(',', StringSplitOptions.TrimEntries);
        static double? Length(string part) => Typed(part) switch
        {
            ({ } n, null) => n,
            ({ } n, { Dimension: Dimension.Length } unit) => unit.ToValue(n),
            _ => null,
        };
        return parts.Length == 2 && Length(parts[0]) is { } x && Length(parts[1]) is { } y ? new Point2D(x, y) : null;
    }

    /// <summary>
    /// The drawing as C# (C9): the same calls on Kerf's ConstrainedSketch, each dimension given its node's identifier,
    /// solved, and faces made of the curves that aren't construction. Only for a drawing that builds and has no points:
    /// one that has is written as <see cref="CSharpSolved"/> held in a local, then <see cref="CSharpWithPoints"/>.
    /// </summary>
    /// <param name="everyClosedPath">The sketch's Faces from is Every closed path: the regions inside an odd number of its
    /// closed loops (SketchFaces, written into the program), as the node keeps them.</param>
    public string CSharp(Func<string, string> node, string indent, Func<string, string>? reference = null, string? was = null, bool everyClosedPath = false) =>
        everyClosedPath
            ? $"((Func<SketchSolution, Sketch>)(s => SketchFaces.Nested(Warned.Kept(FindRegions({Edges("s")})).Value, {NamedEdges("s")})))({CSharpSolved(node, indent, reference, was)})"
            : $"Warned.Kept(FindRegions({Edges(CSharpSolved(node, indent, reference, was))})).Value";

    /// <summary>
    /// The sketch from a solution held in the local <paramref name="solved"/>, as C#: its faces as <see cref="CSharp"/>
    /// makes them, and its points as vertices beside them, as the node's evaluation does (ConstrainedSketches).
    /// </summary>
    public string CSharpWithPoints(string solved, bool everyClosedPath = false)
    {
        var derived = Lines.Any(l => Derived.Contains(l.Kind));
        var named = string.Join(", ", Points.Select(p => $"\"{p}\""));
        var points = Points.Count == 0 ? "Enumerable.Empty<Shape>()"
            : derived ? $"SketchDerived.With({solved}, new[] {{ {named} }}).Where(p => {solved}.Entities.Any(e => e.Id == p && e is SketchPoint)).Select(p => (Shape)Kerf.Construction.ShapeFactory.VertexAt({solved}.GlobalPoint(p)))"
            : $"new[] {{ {named} }}.Select(p => (Shape)Kerf.Construction.ShapeFactory.VertexAt({solved}.GlobalPoint(p)))";
        var loose = Loose;
        var open = loose.Count == 0 ? ""
            : derived ? $".Concat(SketchDerived.Curves({solved}, new[] {{ {string.Join(", ", loose.Order(StringComparer.Ordinal).Select(l => $"\"{l}\""))} }}).Select(e => (Shape)e))"
            : $".Concat({solved}.Edges().Where(e => e.Id is {string.Join(" or ", loose.Order(StringComparer.Ordinal).Select(l => $"\"{l}\""))}).Select(e => (Shape)e.Edge))";
        return Profile.Count == 0 || Profile.All(loose.Contains)
            ? $"new Sketch(Enumerable.Empty<Shape>(){open}.Concat({points}))"
            : everyClosedPath
                ? $"new Sketch(SketchFaces.Nested(Warned.Kept(FindRegions({Edges(solved)})).Value, {NamedEdges(solved)}).Faces().Select(f => (Shape)f){open}.Concat({points}))"
                : $"new Sketch(Warned.Kept(FindRegions({Edges(solved)})).Value.Faces().Select(f => (Shape)f){open}.Concat({points}))";
    }

    /// <summary>A sketch made of a solution held in the local <paramref name="solved"/>, as C#, with its named points' names on
    /// it as the node's evaluation puts them (<see cref="PointNames"/>); as it is where it has none.</summary>
    public string CSharpNamed(string sketch, string solved)
    {
        return PointsNamed is { Count: > 0 } names
            ? $"PointNames.Named({sketch}, {string.Join(", ", names.Select(n => $"(\"{n.Name}\", {At(n.Point)})"))})"
            : sketch;

        // A pattern's or an offset's copy may not be made now, which the node refuses in its own words.
        string At(string point) => point.Contains('/', StringComparison.Ordinal) || point.Contains('[', StringComparison.Ordinal) || Lines.Any(l => Derived.Contains(l.Kind) && l.Words[0] == point.Split('.')[0])
            ? $"PointNames.At({solved}, \"{point}\")" : $"{solved}.GlobalPoint(\"{point}\")";
    }

    /// <summary>The drawing as C# calls on Kerf's ConstrainedSketch, solved: a <c>SketchSolution</c>. A model edge is
    /// written as Kerf's <c>Project</c> of the edge <paramref name="reference"/> gives for its id, in the sketch's own
    /// coordinates, its line's ends named by where it was, which the local <paramref name="was"/> holds; and a sketch with
    /// one is solved as the app solves it, following its model edges, by <c>SketchFollow.Solve</c> (C9, C20).</summary>
    public string CSharpSolved(Func<string, string> node, string indent, Func<string, string>? reference = null, string? was = null)
    {
        static string N(double x)
        {
            var s = x.ToString("R", CultureInfo.InvariantCulture);
            return s.Contains('.') || s.Contains('E') ? s : s + ".0";
        }

        static string P(string text) => Point(text) is { } p ? $"new Point2D({N(p.X)}, {N(p.Y)})" : throw new InvalidOperationException(text);
        static string Q(string word) => $"\"{word}\"";

        var code = new StringBuilder("new ConstrainedSketch(Frame3D.XY)");
        if (UsesOrigin)
        {
            // The sketch's origin, as the solve is given it (SketchInput.Build): a point the solve never moves.
            code.Append('\n').Append(indent).Append("    ").Append($".Point(\"{SketchNodes.Origin}\", new Point2D(0.0, 0.0)).Reference(\"{SketchNodes.Origin}\")");
        }

        // Its own axes, likewise: lines through the origin that the solve never moves.
        foreach (var (axis, end) in new[] { (SketchNodes.XAxis, "new Point2D(1.0, 0.0)"), (SketchNodes.YAxis, "new Point2D(0.0, 1.0)") })
        {
            if (UsesAxis(axis))
            {
                code.Append('\n').Append(indent).Append("    ").Append($".Line(\"{axis}\", new Point2D(0.0, 0.0), {end}).Reference(\"{axis}\")");
            }
        }

        // A pattern or an offset (C20): its rule for SketchDerived, as the app gives it; and what is held to what it makes,
        // added once that is there.
        var rules = new List<string>();
        var held = new StringBuilder("s => s");
        var holds = new List<string>();
        var derived = Lines.Where(l => Derived.Contains(l.Kind)).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);
        bool Holds(Line l) => !Named(l.Kind) && l.Words.Any(x => x.Split('.')[0] is var e && (e.Contains('/', StringComparison.Ordinal) || derived.Contains(e)));
        foreach (var line in Lines)
        {
            var w = line.Words;
            string call;
            if (Derived.Contains(line.Kind))
            {
                rules.Add(DerivedRule(line, node));
                continue;
            }

            if (line.Kind == SketchNodes.NameKind)
            {
                continue; // it holds nothing: put on the sketch once it is made (CSharpNamed)
            }

            if (line.Kind == ModelEdges.Kind)
            {
                // An edge of the model, in the sketch's own coordinates, projected by Kerf as the evaluator projects it, a
                // line's ends by the geometry's rule: the sketch so far given to the helper that adds it.
                var edge = (reference ?? throw new InvalidOperationException("A sketch with a model edge is written with its edges."))(w[0]);
                code = new StringBuilder($"SketchModelEdge({code}, {Q(w[0])}, {edge}, {was ?? throw new InvalidOperationException("A sketch with a model edge is written with where its edges were.")})");
                continue;
            }

            if (Entities.Contains(line.Kind))
            {
                call = line.Kind switch
                {
                    "point" => $".Point({Q(w[0])}, {P(w[1])})",
                    "line" => $".Line({Q(w[0])}, {P(w[1])}, {P(w[2])})",
                    "circle" => $".Circle({Q(w[0])}, {P(w[1])}, {N(Literal(w[2])!.Number)})",
                    "ellipse" => $".Ellipse({Q(w[0])}, {P(w[1])}, {P(w[2])}, {N(Literal(w[3])!.Number)})",
                    // Its degree by its count of control points, as the solve's (SketchInput) is.
                    "spline" => $".Spline({Q(w[0])}, new[] {{ {string.Join(", ", w.Skip(1).Select(P))} }}, {SplineDegree(w.Count - 1)})",
                    _ => $".Arc({Q(w[0])}, {P(w[1])}, {P(w[2])}, {P(w[3])})",
                };
            }
            else
            {
                // The text's own words (symmetric's "about", fix's "at", on's "within") by their place, not their spelling: a
                // curve may be named "at" (the review: on p at was exported as On with no curve, which doesn't compile).
                var said = w.Where((x, i) => !Keyword(line.Kind, i, x)).ToList();
                var references = string.Join(", ", said.Select(x => x.StartsWith('(') ? P(x) : Q(x)));
                var value = line.Value is { } v ? ", " + (Literal(v) is { } literal ? N(literal.Number) : node(v)) : "";
                // An angle's value is an Angle from Kerf 0.11.0 (its unit ANG), written in degrees as the text has it.
                if (value.Length > 0 && line.Kind is "angle" or "arc-angle")
                {
                    value = $", Angle.FromDegrees({value[2..]})";
                }

                var method = line.Kind switch
                {
                    "hdistance" => "HorizontalDistance",
                    "vdistance" => "VerticalDistance",
                    "arc-angle" => "SweepAngle",
                    "major-radius" => "MajorRadius",
                    "minor-radius" => "MinorRadius",
                    _ => char.ToUpperInvariant(line.Kind[0]) + line.Kind[1..],
                };
                var within = line.Kind == "on" && w.Count == 3 ? ", withinEnds: true" : "";
                call = $".{method}({Q(_ids[line])}, {references}{value}{within})";
                if (Holds(line))
                {
                    held.Append(call);
                    holds.Add($"new SketchDerived.Hold({Q(_ids[line])}, new[] {{ {string.Join(", ", said.Where(x => !x.StartsWith('(')).Select(Q))} }})");
                    continue;
                }
            }

            code.Append('\n').Append(indent).Append("    ").Append(call);
        }

        var following = was is not null && Lines.Any(l => l.Kind == ModelEdges.Kind);
        if (rules.Count > 0)
        {
            // Solved in one go with its copies in it, each held to what it copies, as the app solves it (C20, request 36): the
            // solve's warnings are the sketch's, kept by SketchDerived.Value; following's troubles thrown, as following's are.
            var solve = following ? $"s => Warned.Trying(() => SketchFollow.Solve(s, {was}))" : "null";
            return $"SketchDerived.Value(SketchDerived.Solve({code},\n{indent}    new SketchDerived.Rule[] {{ {string.Join(", ", rules)} }},\n{indent}    {held}, {solve},\n{indent}    new SketchDerived.Hold[] {{ {string.Join(", ", holds)} }}{(following ? ", SketchFollow.Nearness" : "")}))";
        }

        // The solve's warnings kept, as the node keeps them (its solution's issues, which are the result's).
        return !following
            ? code.Insert(0, "Warned.Kept(").Append('\n').Append(indent).Append("    .Solve()).Value").ToString()
            : $"SketchFollow.Solve({code}, {was})";
    }

    // Whether a constraint's word at a place is the text's own (symmetric A B about LINE, fix TARGET at (x, y), on POINT
    // CURVE within), not a reference.
    private static bool Keyword(string kind, int index, string word) => (kind, index, word) is
        ("symmetric", 2, "about") or ("fix", 1, "at") or ("on", 2, "within");

    // A pattern's or an offset's line as its rule for SketchDerived, each size's value written in or named.
    private static string DerivedRule(Line line, Func<string, string> node)
    {
        static string N(double x)
        {
            var s = x.ToString("R", CultureInfo.InvariantCulture);
            return s.Contains('.') || s.Contains('E') ? s : s + ".0";
        }

        var w = line.Words;
        var keywords = new HashSet<string>(StringComparer.Ordinal) { "count", "spacing", "angle", "distance" };
        var of = w.Skip(2).TakeWhile(x => !keywords.Contains(x)).ToList();
        var sizes = new Dictionary<string, string>(StringComparer.Ordinal);
        string? along = null, step = null;
        var flags = new HashSet<string>(StringComparer.Ordinal);
        for (var k = 2 + of.Count; k < w.Count; k++)
        {
            if (keywords.Contains(w[k]) && k + 1 < w.Count)
            {
                var text = w[++k];
                var bare = text.StartsWith('(') && text.EndsWith(')') ? text[1..^1].Trim() : text;
                sizes[w[k - 1]] = Literal(bare) is { } literal ? N(literal.Number) : node(bare);
            }
            else if (w[k] is "along" or "about" && k + 1 < w.Count)
            {
                along = w[++k];
            }
            else if (w[k] == SketchNodes.StepArgument && k + 1 < w.Count)
            {
                step = w[++k];
            }
            else
            {
                flags.Add(w[k]);
            }
        }

        static string Q(string s) => $"\"{s}\"";
        var names = $"new[] {{ {string.Join(", ", of.Select(Q))} }}";
        string Size(string name, string fallback) => sizes.TryGetValue(name, out var v) ? v : fallback;
        return line.Kind switch
        {
            // A spacing left out is driven (null), started from its stored step where it has one, as the app starts it.
            SketchNodes.PatternLine => $"new SketchDerived.Line({Q(w[0])}, {names}, {Size("count", "3.0")}, {Size("spacing", "null")}, {Size("angle", "0.0")}, " +
                                       $"{(along is null ? "null" : Q(along))}, {(flags.Contains("whole") ? "true" : "false")}" +
                                       $"{(step is not null && !sizes.ContainsKey("spacing") && Literal(step) is { } at ? $", {N(at.Number)}" : "")})",
            SketchNodes.PatternCircle => $"new SketchDerived.Circle({Q(w[0])}, {names}, {Size("count", "6.0")}, {Q(along ?? SketchNodes.Origin)}, {Size("angle", "360.0")})",
            _ => $"new SketchDerived.Offset({Q(w[0])}, {names}, {Size("distance", "2.0")}, " +
                 $"{Q(flags.FirstOrDefault(f => f is "outside" or "inside" or "left" or "right") ?? "outside")}, {(flags.Contains("round") ? "true" : "false")})",
        };
    }

    // The solution's edges that make the faces, as C#: all but construction (a point has no edge, so isn't named).
    // The same curves with their names, as Every closed path names them where it can't be said (a pattern's copies as "a
    // copy").
    private string NamedEdges(string solution) => Lines.Any(l => Derived.Contains(l.Kind))
        ? $"{Edges(solution)}.Select(c => (\"a copy\", (IShape)c))"
        : Edges(solution).Replace(".Select(e => (IShape)e.Edge)", ".Select(e => (e.Id, (IShape)e.Edge))", StringComparison.Ordinal);

    // Without what's given.
    private string Edges(string solution, IReadOnlySet<string>? without = null)
    {
        if (Lines.Any(l => Derived.Contains(l.Kind)))
        {
            // Its patterns' copies and offsets' curves with what they stand for (C20), as the app makes its faces.
            var profile = Profile.Where(p => without?.Contains(p) != true).Order(StringComparer.Ordinal).Select(p => $"\"{p}\"");
            return $"SketchDerived.Curves({solution}, new[] {{ {string.Join(", ", profile)} }})";
        }

        var construction = Lines.Where(l => l.Construction && l.Kind != "point").Select(l => l.Words[0]).Concat(without ?? Enumerable.Empty<string>())
                                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(w => $"\"{w}\"").ToList();
        var which = construction.Count > 0 ? $".Where(e => e.Id is not ({string.Join(" or ", construction)}))" : "";
        return $"{solution}.Edges(){which}.Select(e => (IShape)e.Edge)";
    }
}
