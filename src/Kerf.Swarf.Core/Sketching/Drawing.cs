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
/// or dimension a line, in the sketch's XY, in millimetres and degrees. The node keeps it as text, so it saves, compares
/// and can be written by an assistant as it is; sketch mode will edit it for the maker.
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
/// <c>arc ID (centre) (start) (end)</c>, counter-clockwise. A line, circle or arc ending <c>construction</c> helps but
/// isn't part of the sketch's faces. A point is part of the sketch as a point (where a hole goes) unless it ends
/// <c>construction</c> too. An entity's points are <c>ID.start</c>, <c>ID.end</c> and <c>ID.center</c>, as
/// Kerf names them. Constraints: <c>coincident A B</c>, <c>on POINT CURVE [within]</c>, <c>horizontal LINE</c> or
/// <c>horizontal A B</c> (and vertical), <c>parallel</c>, <c>perpendicular</c>, <c>collinear</c>, <c>tangent</c>,
/// <c>equal</c>, <c>concentric</c> (two each), <c>midpoint POINT CURVE</c>, <c>symmetric A B about LINE</c>,
/// <c>fix TARGET [at (x, y)]</c>. Dimensions: <c>distance A B</c>, <c>hdistance A B</c>, <c>vdistance A B</c>,
/// <c>length LINE</c>, <c>radius CURVE</c>, <c>diameter CURVE</c>, <c>angle LINE LINE</c>, <c>arc-angle ARC</c>. A
/// dimension may say where its value's label goes, placed by hand in sketch mode: <c>label (dx, dy)</c> before any
/// value, how far the label is from the middle of what it measures (a circle's centre), in millimetres; without it the
/// label goes beside what it measures.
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

    public static readonly IReadOnlySet<string> Entities = new HashSet<string> { "point", "line", "circle", "arc" };

    public static readonly IReadOnlySet<string> Relations = new HashSet<string>
    {
        "coincident", "on", "horizontal", "vertical", "parallel", "perpendicular", "collinear", "tangent", "equal", "concentric",
        "midpoint", "symmetric", "fix",
    };

    public static readonly IReadOnlySet<string> Dimensions = new HashSet<string>
    {
        "distance", "hdistance", "vdistance", "length", "radius", "diameter", "angle", "arc-angle",
    };

    /// <summary>A new node's drawing: a 40 × 20 rectangle, fully constrained, its corner at the origin.</summary>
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
                    return (null, $"Line {number}: nothing after \"=\": give a number's name, or a value such as 40 mm.");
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

            var problem = !Entities.Contains(kind) && !Relations.Contains(kind) && !Dimensions.Contains(kind)
                ? $"\"{kind}\" isn't part of a sketch. Entities: {string.Join(", ", Entities)}; constraints: {string.Join(", ", Relations)}; " +
                  $"dimensions: {string.Join(", ", Dimensions)}."
                : value is not null && !Dimensions.Contains(kind) ? $"only a dimension takes a value, and {kind} isn't one."
                : construction && kind is not ("point" or "line" or "circle" or "arc") ? "only a point, line, circle or arc can be construction."
                : Entities.Contains(kind) && words.Count == 0 ? $"a {kind} needs an id: {kind} ID …"
                : null;
            if (problem is not null)
            {
                return (null, $"Line {number}: {problem}");
            }

            if (named is not null && Entities.Contains(kind))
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
        var used = lines.Where(l => Entities.Contains(l.Kind)).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var ids = new Dictionary<Line, string>();
        foreach (var line in lines.Where(l => !Entities.Contains(l.Kind)))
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

    /// <summary>The first id from a stem (line1, line2) that no entity or constraint has.</summary>
    public string NewId(string stem)
    {
        var taken = Lines.Where(l => Entities.Contains(l.Kind)).Select(l => l.Words[0]).Concat(_ids.Values).ToHashSet(StringComparer.Ordinal);
        var n = 1;
        while (taken.Contains($"{stem}{n}"))
        {
            n++;
        }

        return $"{stem}{n}";
    }

    /// <summary>
    /// The text without an entity and everything that refers to it (its constraints and dimensions), or without one
    /// constraint or dimension, by its id. Comments and blank lines stay.
    /// </summary>
    public string Without(string id)
    {
        bool Mentions(Line l) => l.Words.Any(w => w == id || w.StartsWith(id + ".", StringComparison.Ordinal));
        var gone = Lines.Where(l => Entities.Contains(l.Kind) ? l.Words[0] == id || (!Entities.Contains(l.Kind) && Mentions(l)) : Mentions(l) || _ids[l] == id)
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
        foreach (var line in Lines.Where(l => Entities.Contains(l.Kind)))
        {
            var id = line.Words[0];
            string? drawn = solution.Entities.FirstOrDefault(e => e.Id == id) switch
            {
                SketchPoint e => $"point {id} {P(e.Position)}",
                SketchLine e => $"line {id} {P(e.Start)} {P(e.End)}",
                SketchCircle e => $"circle {id} {P(e.Center)} {N(e.Radius)}",
                SketchArc e => $"arc {id} {P(e.Center)} {P(e.Start)} {P(e.End)}",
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
    public string IdOf(Line line) => _ids[line];

    /// <summary>The names of the dimension nodes the drawing uses.</summary>
    public IReadOnlyList<string> DimensionNames =>
        [.. Lines.Where(l => l.Value is { } v && Literal(v) is null).Select(l => l.Value!).Distinct(StringComparer.Ordinal)];

    /// <summary>The lines, circles and arcs that aren't construction: what the sketch's faces are made of.</summary>
    public IReadOnlySet<string> Profile =>
        Lines.Where(l => l.Kind is "line" or "circle" or "arc" && !l.Construction).Select(l => l.Words[0]).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The lines and arcs that aren't construction and enclose nothing (docs/sketch-nodes.md, decision 2): left over once
    /// every curve with an end joined to nothing else is taken away, again and again, so what's left closes on itself.
    /// Ends are joined by a coincident constraint, by an on constraint (a line ending on a circle divides it), or by being
    /// drawn in the same place. Worked out from the drawing alone, so the C# export makes the same sketch. They stay in
    /// the sketch as edges, beside its faces: a path to sweep along.
    /// </summary>
    public IReadOnlySet<string> Loose =>
        LooseOf(
            Lines.Where(l => l.Kind is "line" or "arc" && !l.Construction).Select(l =>
            {
                var points = l.Words.Where(w => w.StartsWith('(')).Select(Point).ToList();
                return l.Kind == "line" ? (l.Words[0], points[0], points[1]) : (l.Words[0], points[1], points[2]);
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

    /// <summary>The points that aren't construction, in the order drawn: kept in the sketch as points, where holes go.</summary>
    public IReadOnlyList<string> Points =>
        [.. Lines.Where(l => l.Kind == "point" && !l.Construction).Select(l => l.Words[0])];

    /// <summary>What a drawing has, in words: "4 lines, 1 arc; 9 constraints, 2 dimensions".</summary>
    public string Summary
    {
        get
        {
            static string Of(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";
            var entities = Lines.Where(l => Entities.Contains(l.Kind)).GroupBy(l => l.Kind).Select(g => Of(g.Count(), g.Key));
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

    private static int Arity(string kind) => kind switch
    {
        "point" => 2,
        "line" or "circle" => 3,
        "arc" => 4,
        "distance" or "hdistance" or "vdistance" or "angle" => 2,
        "length" or "radius" or "diameter" or "arc-angle" => 1,
        _ => -1, // a constraint, checked as it's added
    };

    /// <summary>
    /// The drawing as Kerf's sketch, in XY, each dimension given its value: a dimension node's, by name, or one written in
    /// the drawing. Or why not, naming the line: a value of the wrong kind, a node that isn't there, an id Kerf doesn't
    /// know; with Kerf's own words as the detail where it was Kerf that refused.
    /// </summary>
    public (ConstrainedSketch? Sketch, string? Problem, string? Detail) Build(IReadOnlyDictionary<string, Value> nodes)
    {
        var sketch = new ConstrainedSketch(Plane.XY);
        foreach (var line in Lines)
        {
            var (next, problem) = Shape(line);
            if (problem is not null)
            {
                return (null, $"Line {line.Number}: {problem}", null);
            }

            try
            {
                var (added, refused) = Add(sketch, line, next!, nodes);
                if (refused is not null)
                {
                    return (null, $"Line {line.Number}: {refused}", null);
                }

                sketch = added!;
            }
            catch (ArgumentException e)
            {
                // Kerf's word for misuse (an id it doesn't know, the wrong kind of entity, a negative length): the line
                // named in Swarf's words, Kerf's kept as the detail (D17).
                return (null, $"Line {line.Number} ({line.Kind} {string.Join(' ', line.Words)}): Kerf can't add this to the sketch.", e.Message);
            }
        }

        return (sketch, null, null);
    }

    // A line's points and numbers, read and counted; or what's wrong with them.
    /// <summary>What's wrong with a line's points and numbers, if anything, in the words <see cref="Build"/> uses.</summary>
    internal static string? Problem(Line line) => Shape(line).Problem;

    private static (Parsed? Parsed, string? Problem) Shape(Line line)
    {
        var w = line.Words;
        var arity = Arity(line.Kind);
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
        if (line.Kind == "circle")
        {
            if (Literal(w[2]) is not { Dimension: Dimension.Length or Dimension.None, Number: > 0 } r)
            {
                return (null, $"\"{w[2]}\" isn't a radius: write it in millimetres, more than 0.");
            }

            radius = r.Number;
        }

        var needed = line.Kind switch { "point" => 1, "line" => 2, "circle" => 1, "arc" => 3, _ => points.Count };
        return points.Count != needed ? (null, $"{line.Kind} needs {needed} point{(needed == 1 ? "" : "s")}, as in: {Example(line.Kind)}.") : (new Parsed(points, radius), null);
    }

    private sealed record Parsed(IReadOnlyList<Point2D> Points, double? Radius);

    private static string Example(string kind) => kind switch
    {
        "point" => "point p (10, 5)",
        "line" => "line bottom (0, 0) (40, 0)",
        "circle" => "circle hole (20, 10) 4",
        "arc" => "arc end (40, 10) (40, 0) (40, 20)",
        "distance" or "hdistance" or "vdistance" => $"{kind} a.end b.start = 10 mm",
        "angle" => "angle bottom side = 30°",
        "arc-angle" => "arc-angle end = 180°",
        _ => $"{kind} bottom = 40 mm",
    };

    private (ConstrainedSketch? Sketch, string? Problem) Add(ConstrainedSketch s, Line line, Parsed read, IReadOnlyDictionary<string, Value> nodes)
    {
        var w = line.Words;
        var p = read.Points;
        switch (line.Kind)
        {
            case "point": return (s.Point(w[0], p[0]), null);
            case "line": return (s.Line(w[0], p[0], p[1]), null);
            case "circle": return (s.Circle(w[0], p[0], read.Radius!.Value), null);
            case "arc": return (s.Arc(w[0], p[0], p[1], p[2]), null);
        }

        var id = _ids[line];
        string? Pair() => w.Count == 2 ? null : $"{line.Kind} takes two references, not {w.Count}.";
        switch (line.Kind)
        {
            case "coincident": return Pair() is { } e1 ? (null, e1) : (s.Coincident(id, w[0], w[1]), null);
            case "parallel": return Pair() is { } e2 ? (null, e2) : (s.Parallel(id, w[0], w[1]), null);
            case "perpendicular": return Pair() is { } e3 ? (null, e3) : (s.Perpendicular(id, w[0], w[1]), null);
            case "collinear": return Pair() is { } e4 ? (null, e4) : (s.Collinear(id, w[0], w[1]), null);
            case "tangent": return Pair() is { } e5 ? (null, e5) : (s.Tangent(id, w[0], w[1]), null);
            case "equal": return Pair() is { } e6 ? (null, e6) : (s.Equal(id, w[0], w[1]), null);
            case "concentric": return Pair() is { } e7 ? (null, e7) : (s.Concentric(id, w[0], w[1]), null);
            case "midpoint": return Pair() is { } e8 ? (null, e8) : (s.Midpoint(id, w[0], w[1]), null);
            case "on" when w.Count == 2 || (w.Count == 3 && w[2] == "within"): return (s.On(id, w[0], w[1], withinEnds: w.Count == 3), null);
            case "on": return (null, "on takes a point and a curve, and \"within\" to keep the point between the curve's ends.");
            case "horizontal" when w.Count is 1 or 2: return (w.Count == 1 ? s.Horizontal(id, w[0]) : s.Horizontal(id, w[0], w[1]), null);
            case "vertical" when w.Count is 1 or 2: return (w.Count == 1 ? s.Vertical(id, w[0]) : s.Vertical(id, w[0], w[1]), null);
            case "horizontal" or "vertical": return (null, $"{line.Kind} takes a line, or two points.");
            case "symmetric" when w.Count == 4 && w[2] == "about": return (s.Symmetric(id, w[0], w[1], w[3]), null);
            case "symmetric": return (null, "symmetric takes two points, \"about\", and a line or a point: symmetric a.start b.start about axis.");
            case "fix" when w.Count == 1: return (s.Fix(id, w[0]), null);
            case "fix" when w.Count == 3 && w[1] == "at" && p.Count == 1: return (s.Fix(id, w[0], p[0]), null);
            case "fix": return (null, "fix takes a point or an entity, and \"at (x, y)\" to fix a point somewhere else.");
        }

        // A dimension: driving with a value, driven (measuring) without one.
        double? value = null;
        if (line.Value is { } text)
        {
            var written = Literal(text);
            var given = written ?? (nodes.TryGetValue(text, out var node) ? node as NumberValue : null);
            if (given is null)
            {
                return (null, nodes.ContainsKey(text) ? $"the dimension node {text} isn't a number." : $"there's no dimension node called {text} under the sketch.");
            }

            var wanted = TakesAngle(line.Kind) ? Dimension.Angle : Dimension.Length;
            if (given.Dimension != wanted && !(written is not null && given.Dimension == Dimension.None && wanted == Dimension.Length))
            {
                return (null, $"{line.Kind} needs {(wanted == Dimension.Angle ? "an angle" : "a length")}, and {text} is {given.Summary}.");
            }

            value = given.Number;
        }

        var (a, b) = (w[0], w.Count > 1 ? w[1] : "");
        return (line.Kind switch
        {
            "distance" => value is { } v1 ? s.Distance(id, a, b, v1) : s.Distance(id, a, b),
            "hdistance" => value is { } v2 ? s.HorizontalDistance(id, a, b, v2) : s.HorizontalDistance(id, a, b),
            "vdistance" => value is { } v3 ? s.VerticalDistance(id, a, b, v3) : s.VerticalDistance(id, a, b),
            "length" => value is { } v4 ? s.Length(id, a, v4) : s.Length(id, a),
            "radius" => value is { } v5 ? s.Radius(id, a, v5) : s.Radius(id, a),
            "diameter" => value is { } v6 ? s.Diameter(id, a, v6) : s.Diameter(id, a),
            "angle" => value is { } v7 ? s.Angle(id, a, b, v7) : s.Angle(id, a, b),
            _ => value is { } v8 ? s.Sweep(id, a, v8) : s.Sweep(id, a),
        }, null);
    }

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
    public string CSharp(Func<string, string> node, string indent) => $"MakeRegions({Edges(CSharpSolved(node, indent))}).Value";

    /// <summary>
    /// The sketch from a solution held in the local <paramref name="solved"/>, as C#: its faces as <see cref="CSharp"/>
    /// makes them, and its points as vertices beside them, as the node's evaluation does (ConstrainedSketches).
    /// </summary>
    public string CSharpWithPoints(string solved)
    {
        var points = Points.Count == 0 ? "Enumerable.Empty<Shape>()"
            : $"new[] {{ {string.Join(", ", Points.Select(p => $"\"{p}\""))} }}.Select(p => (Shape)Vertex.Make({solved}.GlobalPoint(p)))";
        var loose = Loose;
        var open = loose.Count == 0 ? "" : $".Concat({solved}.Edges().Where(e => e.Id is {string.Join(" or ", loose.Order(StringComparer.Ordinal).Select(l => $"\"{l}\""))}).Select(e => (Shape)e.Edge))";
        return Profile.Count == 0 || Profile.All(loose.Contains)
            ? $"new Sketch(Enumerable.Empty<Shape>(){open}.Concat({points}))"
            : $"new Sketch(MakeRegions({Edges(solved)}).Value.Faces().Select(f => (Shape)f){open}.Concat({points}))";
    }

    /// <summary>The drawing as C# calls on Kerf's ConstrainedSketch, solved: a <c>SketchSolution</c>.</summary>
    public string CSharpSolved(Func<string, string> node, string indent)
    {
        static string N(double x)
        {
            var s = x.ToString("R", CultureInfo.InvariantCulture);
            return s.Contains('.') || s.Contains('E') ? s : s + ".0";
        }

        static string P(string text) => Point(text) is { } p ? $"new Point2D({N(p.X)}, {N(p.Y)})" : throw new InvalidOperationException(text);
        static string Q(string word) => $"\"{word}\"";

        var code = new StringBuilder("new ConstrainedSketch(Plane.XY)");
        foreach (var line in Lines)
        {
            var w = line.Words;
            string call;
            if (Entities.Contains(line.Kind))
            {
                call = line.Kind switch
                {
                    "point" => $".Point({Q(w[0])}, {P(w[1])})",
                    "line" => $".Line({Q(w[0])}, {P(w[1])}, {P(w[2])})",
                    "circle" => $".Circle({Q(w[0])}, {P(w[1])}, {N(Literal(w[2])!.Number)})",
                    _ => $".Arc({Q(w[0])}, {P(w[1])}, {P(w[2])}, {P(w[3])})",
                };
            }
            else
            {
                var references = string.Join(", ", w.Where(x => x is not ("about" or "at" or "within")).Select(x => x.StartsWith('(') ? P(x) : Q(x)));
                var value = line.Value is { } v ? ", " + (Literal(v) is { } literal ? N(literal.Number) : node(v)) : "";
                var method = line.Kind switch
                {
                    "hdistance" => "HorizontalDistance",
                    "vdistance" => "VerticalDistance",
                    _ => char.ToUpperInvariant(line.Kind[0]) + line.Kind[1..],
                };
                var within = line.Kind == "on" && w.Count == 3 ? ", withinEnds: true" : "";
                call = $".{method}({Q(_ids[line])}, {references}{value}{within})";
            }

            code.Append('\n').Append(indent).Append("    ").Append(call);
        }

        return code.Append('\n').Append(indent).Append("    .Solve().Value").ToString();
    }

    // The solution's edges that make the faces, as C#: all but construction (a point has no edge, so isn't named).
    private string Edges(string solution)
    {
        var construction = Lines.Where(l => l.Construction && l.Kind != "point").Select(l => $"\"{l.Words[0]}\"").ToList();
        var which = construction.Count > 0 ? $".Where(e => e.Id is not ({string.Join(" or ", construction)}))" : "";
        return $"{solution}.Edges(){which}.Select(e => (IShape)e.Edge)";
    }
}
