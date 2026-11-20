using System.Globalization;
using System.Text;
using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's drawing as nodes (docs/sketch-nodes.md, owner, 18 November 2026), in its one block: a node for each point,
/// line, circle and arc, its arguments where it was drawn; a node for each constraint and dimension, its arguments
/// references to the geometry (<c>bottom</c>, <c>bottom.end</c>) and, for a dimension, its value: typed, or a number it
/// can see (a Number in the sketch, a named dimension, one above it). The sketch is solved as
/// one, through the drawing's text form (<see cref="Drawing"/>), which these nodes write and are read back from, so
/// the two never disagree; each node then gets its own result from the one solution.
/// </summary>
public static partial class SketchNodes
{
    /// <summary>A sketch's one block (owner, 18 November 2026: no separate blocks for dimensions, geometry and
    /// constraints): its geometry, its constraints and dimensions, and any Number nodes, in one list.</summary>
    public const string Nodes = "nodes";

    /// <summary>The operation prefixes: what's drawn, what holds it, and what measures it.</summary>
    public const string GeometryPrefix = "geometry.", RelationPrefix = "constraint.", DimensionPrefix = "dimension.";

    // ----- The operations

    // How each kind's arguments read in the text form, in order: a reference (R), an optional one (R?), a point (P), an
    // optional point after "at" (@P), a length (L), a word that's there or not (within), and a word always written
    // between two references (about).
    private static readonly Dictionary<string, (string Name, string Slot)[]> Shapes = new(StringComparer.Ordinal)
    {
        ["point"] = [("at", "P")],
        ["line"] = [("start", "P"), ("end", "P")],
        ["circle"] = [("center", "P"), ("radius", "L")],
        ["arc"] = [("center", "P"), ("start", "P"), ("end", "P")],
        ["coincident"] = [("a", "R"), ("b", "R")],
        ["on"] = [("point", "R"), ("curve", "R"), ("within", "within")],
        ["horizontal"] = [("a", "R"), ("b", "R?")],
        ["vertical"] = [("a", "R"), ("b", "R?")],
        ["parallel"] = [("a", "R"), ("b", "R")],
        ["perpendicular"] = [("a", "R"), ("b", "R")],
        ["collinear"] = [("a", "R"), ("b", "R")],
        ["tangent"] = [("a", "R"), ("b", "R")],
        ["equal"] = [("a", "R"), ("b", "R")],
        ["concentric"] = [("a", "R"), ("b", "R")],
        ["midpoint"] = [("point", "R"), ("curve", "R")],
        ["symmetric"] = [("a", "R"), ("b", "R"), ("about", "about")],
        ["fix"] = [("target", "R"), ("at", "@P")],
        ["distance"] = [("a", "R"), ("b", "R")],
        ["hdistance"] = [("a", "R"), ("b", "R")],
        ["vdistance"] = [("a", "R"), ("b", "R")],
        ["length"] = [("line", "R")],
        ["radius"] = [("curve", "R")],
        ["diameter"] = [("curve", "R")],
        ["angle"] = [("a", "R"), ("b", "R")],
        ["arc-angle"] = [("arc", "R")],
    };

    private static readonly Dictionary<string, (string Display, string Doc)> Kinds = new(StringComparer.Ordinal)
    {
        ["point"] = ("Point", "A point in the sketch: where a hole goes, unless it's construction."),
        ["line"] = ("Line", "A straight line from its start to its end."),
        ["circle"] = ("Circle", "A circle: its centre and radius."),
        ["arc"] = ("Arc", "An arc about its centre, counter-clockwise from its start to its end."),
        ["coincident"] = ("Coincident", "Two points in the same place: joins lines and arcs end to end."),
        ["on"] = ("On", "A point on a line, circle or arc; within its ends if asked."),
        ["horizontal"] = ("Horizontal", "A line horizontal, or two points level."),
        ["vertical"] = ("Vertical", "A line vertical, or two points one above the other."),
        ["parallel"] = ("Parallel", "Two lines parallel."),
        ["perpendicular"] = ("Perpendicular", "Two lines at right angles."),
        ["collinear"] = ("Collinear", "Two lines along the same line."),
        ["tangent"] = ("Tangent", "A line and an arc or circle, or two arcs or circles, touching smoothly."),
        ["equal"] = ("Equal", "Two lines the same length, or two arcs or circles the same radius."),
        ["concentric"] = ("Concentric", "Two arcs or circles about the same centre."),
        ["midpoint"] = ("Midpoint", "A point at the middle of a line or an arc."),
        ["symmetric"] = ("Symmetric", "Two points mirror images about a line or a point."),
        ["fix"] = ("Fix", "A point or an entity held where it is, or a point held at a place."),
        ["distance"] = ("Distance", "How far apart two points, or a point and a line, are."),
        ["hdistance"] = ("Horizontal distance", "How far apart two points are across."),
        ["vdistance"] = ("Vertical distance", "How far apart two points are up and down."),
        ["length"] = ("Length", "How long a line is."),
        ["radius"] = ("Radius", "An arc's or a circle's radius."),
        ["diameter"] = ("Diameter", "A circle's or an arc's diameter."),
        ["angle"] = ("Angle", "The angle between two lines."),
        ["arc-angle"] = ("Arc angle", "How far round an arc goes."),
    };

    /// <summary>The kind a node's operation draws or constrains ("line", "coincident", "length"), or null.</summary>
    public static string? KindOf(string operation) =>
        operation.StartsWith(GeometryPrefix, StringComparison.Ordinal) ? operation[GeometryPrefix.Length..]
        : operation.StartsWith(RelationPrefix, StringComparison.Ordinal) ? operation[RelationPrefix.Length..]
        : operation.StartsWith(DimensionPrefix, StringComparison.Ordinal) ? operation[DimensionPrefix.Length..]
        : null;

    /// <summary>The operation of a kind: geometry.line, constraint.horizontal, dimension.length.</summary>
    public static string OperationOf(string kind) =>
        (Drawing.Entities.Contains(kind) ? GeometryPrefix : Drawing.Dimensions.Contains(kind) ? DimensionPrefix : RelationPrefix) + kind;

    /// <summary>Whether an operation only belongs in a sketch: what's drawn, constrained or measured.</summary>
    public static bool InSketchOnly(string operation) => KindOf(operation) is { } kind && Shapes.ContainsKey(kind);

    /// <summary>Whether a node of an operation may go in a sketch: its own nodes, and numbers worked out beside them.</summary>
    public static bool Allowed(string operation) => InSketchOnly(operation) || operation is "value.number";

    /// <summary>Whether a node is geometry: a point, line, circle or arc.</summary>
    public static bool IsGeometry(Node node) => node.Operation.StartsWith(GeometryPrefix, StringComparison.Ordinal) && InSketchOnly(node.Operation);

    /// <summary>Whether a node is a constraint or a dimension.</summary>
    public static bool IsConstraint(Node node) => InSketchOnly(node.Operation) && !IsGeometry(node);

    /// <summary>Whether a node is a dimension: a constraint with a value.</summary>
    public static bool IsDimension(Node node) => node.Operation.StartsWith(DimensionPrefix, StringComparison.Ordinal) && InSketchOnly(node.Operation);

    /// <summary>A sketch's nodes, in order.</summary>
    public static ISchematiqList<Node> NodesOf(Node sketch) => sketch.Block(Nodes)?.Nodes ?? SchematiqList.Empty<Node>();

    /// <summary>Every kind's operation. The evaluator works them out with their sketch, so their own Evaluate is never
    /// called.</summary>
    public static IEnumerable<Operation> Operations() => Shapes.Keys.Select(Make);

    private static Operation Make(string kind)
    {
        var (display, doc) = Kinds[kind];
        var geometry = Drawing.Entities.Contains(kind);
        var dimension = Drawing.Dimensions.Contains(kind);
        var parameters = new List<Parameter>();
        foreach (var (name, slot) in Shapes[kind])
        {
            parameters.Add(slot switch
            {
                "P" or "@P" => new Parameter(name, Title(name), ValueKind.Vector)
                {
                    Default = slot == "@P" ? null : new VectorValue(0, 0, 0),
                    Documentation = slot == "@P" ? "Where to hold the point, if not where it is: (x, y), in millimetres." : "Where it was drawn: (x, y), in millimetres. The solve may move it.",
                },
                "L" => new Parameter(name, Title(name), ValueKind.Number)
                {
                    Dimension = Dimension.Length, Default = new NumberValue(10, Dimension.Length), Minimum = 0, MinimumExclusive = true,
                    Documentation = "The radius it was drawn with, in millimetres. The solve may change it.",
                },
                "within" => new Parameter(name, "Within its ends", ValueKind.Boolean)
                {
                    Default = new BooleanValue(false), Documentation = "Keep the point between the curve's ends, not anywhere along it.",
                },
                _ => new Parameter(name, Title(name), ValueKind.Any)
                {
                    Documentation = slot == "R?" ? "A second point, to make two points level; or nothing, for a line." : "A point, line, circle or arc of the sketch, or a point of one (bottom.end).",
                },
            });
        }

        if (geometry)
        {
            parameters.Add(new Parameter("construction", "Construction", ValueKind.Boolean)
            {
                Default = new BooleanValue(false), Documentation = "A helper for the other geometry, not part of the sketch's faces or points.",
            });
        }

        if (dimension)
        {
            var angle = kind is "angle" or "arc-angle";
            parameters.Add(new Parameter("value", "Value", ValueKind.Number)
            {
                Dimension = angle ? Dimension.Angle : Dimension.Length,
                Documentation = "What it should be: typed, or a number it can see (a Number, a named dimension, inputs.width). Without one it's driven: it measures.",
            });
            parameters.Add(new Parameter("label", "Label", ValueKind.Vector)
            {
                Documentation = "Where its value is shown in the view, from the middle of what it measures, placed by hand in sketch mode.",
            });
        }

        return new Operation
        {
            Id = OperationOf(kind), DisplayName = display, Icon = "pen-line", NameStem = kind,
            Category = geometry ? "Sketch geometry" : dimension ? "Sketch dimensions" : "Sketch constraints",
            Documentation = doc + " Only in a sketch.",
            Parameters = parameters,
            Output = geometry ? ValueKind.Group : dimension ? ValueKind.Number : ValueKind.Boolean,
            Evaluate = _ => new ErrorValue("swarf.internal", "A sketch's nodes are worked out with their sketch."),
            Export = _ => throw new InvalidOperationException("A sketch's nodes are written with their sketch."),
        };
    }

    private static string Title(string name) => name switch
    {
        "a" => "First", "b" => "Second", "at" => "At", "center" => "Centre",
        _ => char.ToUpperInvariant(name[0]) + name[1..],
    };

    // ----- Nodes to text

    /// <summary>The text form of a sketch's nodes, and which node each line is (line 1 first); or why it can't be
    /// written, and which node.</summary>
    public sealed record Written(string Text, IReadOnlyList<NodeId> Lines, string? Problem = null, NodeId? At = null);

    /// <summary>
    /// The sketch's geometry and constraint nodes as its drawing's text, in the block's order (its Number nodes aren't
    /// part of the drawing), written from the same reading of the nodes the solve is built from (<see cref="SketchInput"/>),
    /// so the text always describes the sketch that's solved. A dimension's value that refers to a node is written as
    /// <paramref name="value"/> writes it: the graph, as a reference reads (<c>width</c>, <c>inputs.width</c>). Without
    /// that, a node of the sketch is written by its name, and one outside can't be written.
    /// </summary>
    /// <param name="units">Write every length with its unit, points' coordinates and radii too (in millimetres, as they're
    /// held): for the assistants' tools in a document whose unit isn't the millimetre, where a bare length is refused.</param>
    public static Written Text(Node sketch, Func<Node, Argument, string?>? value = null, bool units = false)
    {
        var (input, problem, at) = SketchInput.Of(sketch, value);
        return input is null
            ? new Written("", [], problem, at)
            : new Written(string.Join('\n', input.Items.Select(i => Render(i, units))), [.. input.Items.Select(i => i.Node)]);
    }

    private static bool InSketchOnly(Node node) => InSketchOnly(node.Operation);

    // An unnamed entity, which the text needs a name for: what a new one would be called, made unique by its id.
    internal static string Unnamed(Node node) => $"{KindOf(node.Operation)}_{node.Id.Value}";

    // What a constraint says, to tell whether a constraint read from the text says what one already did: its line, with a
    // value that refers to a node written as exactly what it refers to (by id, through any path or expression), so a
    // value from outside the sketch is compared as surely as one inside it.
    private static string? Said(Node node, IReadOnlyDictionary<NodeId, string> names, IEnumerable<Node> sketch) =>
        Read(node, names, sketch, (_, argument) => Exactly(argument)) is ({ } item, null) ? Render(item, units: false) : null;

    private static string Exactly(Argument argument) => argument switch
    {
        NodeReference r => $"@{r.Node.Value}",
        PathReference p => Exactly(p.Root) + string.Concat(p.Steps.Select(s => s.ToString())),
        Call c => $"{c.Operation}/{c.Version}({string.Join(", ", c.Arguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}: {Exactly(a.Value)}"))})",
        Literal { Value: NumberValue } n => Typed(n),
        Literal l => l.Value.Summary,
        _ => argument.ToString(),
    };

    /// <summary>
    /// One geometry, constraint or dimension node read for the solver and the text form alike: its drawn points, radius,
    /// references (by the names in <paramref name="names"/>), and its value, typed or named as <paramref name="value"/>
    /// names it; or why it can't be. Kerf's id for a constraint is given once every node is read
    /// (<see cref="SketchInput.Of(Node, Func{Node, Argument, string?})"/>); an entity's is its name.
    /// </summary>
    internal static (SketchInput.Item? Item, string? Problem) Read(Node node, IReadOnlyDictionary<NodeId, string> names, IEnumerable<Node> sketch,
        Func<Node, Argument, string?>? value = null)
    {
        var kind = KindOf(node.Operation)!;
        var entity = Drawing.Entities.Contains(kind);
        var points = new List<VectorValue>();
        var references = new List<string>();
        Literal? radius = null;
        VectorValue? held = null;
        var within = false;
        foreach (var (name, slot) in Shapes[kind])
        {
            var given = node.Arguments.GetValueOrDefault(name);
            switch (slot)
            {
                case "P":
                    if (given is not Literal { Value: VectorValue v })
                    {
                        return (null, $"{Title(name)} must be a point, written (x, y).");
                    }

                    points.Add(v);
                    break;
                case "@P":
                    if (given is Literal { Value: VectorValue at })
                    {
                        held = at;
                    }

                    break;
                case "L":
                    if (given is not Literal { Value: NumberValue { Number: > 0 } } r)
                    {
                        return (null, $"{Title(name)} must be a length, more than 0.");
                    }

                    radius = r;
                    break;
                case "within":
                    within = given is Literal { Value: BooleanValue { Boolean: true } };
                    break;
                default:
                    if (given is null && slot == "R?")
                    {
                        break;
                    }

                    if (Reference(given, names) is not { } written)
                    {
                        return (null, given is null
                            ? $"{Kinds[kind].Display} needs {Title(name).ToLowerInvariant()}: a point, line, circle or arc of the sketch."
                            : $"{Title(name)} must be a point, line, circle or arc of the sketch, or a point of one (bottom.end).");
                    }

                    references.Add(written);
                    break;
            }
        }

        Literal? typed = null;
        string? key = null;
        if (Drawing.Dimensions.Contains(kind))
        {
            switch (node.Arguments.GetValueOrDefault("value"))
            {
                case null:
                    break;
                case Literal { Value: NumberValue } n:
                    typed = n; // in the unit it was typed in (D8), so 1 in stays 1 in
                    break;
                case { } reference when value?.Invoke(node, reference) is { } written:
                    key = written;
                    break;
                case NodeReference r when value is null && sketch.FirstOrDefault(d => d.Id == r.Node) is { Name: { } local }:
                    key = local;
                    break;
                default:
                    return (null, "A dimension's value is typed, or a number it can see: a Number node or a named dimension.");
            }
        }

        return (new SketchInput.Item(node.Id, kind, entity ? names[node.Id] : "")
        {
            Name = entity ? null : node.Name,
            Points = points,
            Radius = radius,
            References = references,
            Within = within,
            At = held,
            Construction = entity && node.Arguments.GetValueOrDefault("construction") is Literal { Value: BooleanValue { Boolean: true } },
            Label = Drawing.Dimensions.Contains(kind) && node.Arguments.GetValueOrDefault("label") is Literal { Value: VectorValue label } ? label : null,
            Value = typed,
            Key = key,
        }, null);
    }

    // An item as a line of the text form: its name, kind and words, then construction, its label and its value.
    private static string Render(SketchInput.Item item, bool units)
    {
        var words = new List<string>();
        if (!item.IsEntity && item.Name is { } named)
        {
            words.Add(named + ":");
        }

        words.Add(item.Kind);
        words.AddRange(WordsOf(item, units));
        if (item.Construction)
        {
            words.Add("construction");
        }

        if (item.Label is { } label)
        {
            words.Add("label");
            words.Add(units ? PointWithUnits(label) : Point(label));
        }

        if (item.Value is { } typed)
        {
            words.Add("=");
            words.Add(Typed(typed));
        }
        else if (item.Key is { } key)
        {
            words.Add("=");
            words.Add(key);
        }

        return string.Join(' ', words);
    }

    /// <summary>An item as the text form's words for it, its kind first, without its name, construction, label or value:
    /// how a refusal of Kerf's names it.</summary>
    internal static string Words(SketchInput.Item item) => $"{item.Kind} {string.Join(' ', WordsOf(item, units: false))}";

    // An entity's name, then each argument's words in the kind's order.
    private static List<string> WordsOf(SketchInput.Item item, bool units)
    {
        string P(VectorValue v) => units ? PointWithUnits(v) : Point(v);
        var words = new List<string>();
        if (item.IsEntity)
        {
            words.Add(item.Id);
        }

        var (p, r) = (0, 0);
        foreach (var (name, slot) in Shapes[item.Kind])
        {
            switch (slot)
            {
                case "P":
                    words.Add(P(item.Points[p++]));
                    break;
                case "@P":
                    if (item.At is { } at)
                    {
                        words.Add("at");
                        words.Add(P(at));
                    }

                    break;
                case "L":
                    words.Add(RadiusWord(item.Radius!, units));
                    break;
                case "within":
                    if (item.Within)
                    {
                        words.Add("within");
                    }

                    break;
                default:
                    if (r >= item.References.Count)
                    {
                        break; // an optional reference, not given
                    }

                    if (name == "about")
                    {
                        words.Add("about");
                    }

                    words.Add(item.References[r++]);
                    break;
            }
        }

        return words;
    }

    /// <summary>A circle's radius as the text form writes it: where it was drawn, in millimetres, bare as a point's are;
    /// typed in another unit, with it.</summary>
    internal static string RadiusWord(Literal r, bool units) =>
        r.Written is (var x, { } u) && (u != NumberUnit.Millimetre || units) ? N(x) + u.Written : N(r.Written.Number);

    /// <summary>A number as typed, with its unit (D8): 1 in, 40 mm, 30°.</summary>
    internal static string Typed(Literal n) => N(n.Written.Number) + (n.Written.Unit?.Written ?? "");

    private static string? Reference(Argument? argument, IReadOnlyDictionary<NodeId, string> names) => argument switch
    {
        NodeReference r when names.TryGetValue(r.Node, out var name) => name,
        PathReference { Root: NodeReference r, Steps: [NameStep step] } when names.TryGetValue(r.Node, out var name) => $"{name}.{step.Name}",
        _ => null,
    };

    internal static string Point(VectorValue v) => $"({N(v.X)}, {N(v.Y)})";

    private static string PointWithUnits(VectorValue v) => $"({N(v.X)} mm, {N(v.Y)} mm)";

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Each of Kerf's ids in a sketch, as its text gives them (geometry by name, a constraint by its name or
    /// kind and count), and the node it is.</summary>
    public static IReadOnlyDictionary<string, NodeId> Ids(Node sketch, Func<Node, Argument, string?>? value = null)
    {
        var written = Text(sketch, value);
        var ids = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        if (written.Problem is null && Drawing.Read(written.Text) is ({ } drawing, _))
        {
            for (var i = 0; i < drawing.Lines.Count; i++)
            {
                var line = drawing.Lines[i];
                ids[Drawing.Entities.Contains(line.Kind) ? line.Words[0] : drawing.IdOf(line)] = written.Lines[i];
            }
        }

        return ids;
    }

    // ----- Text to nodes

    /// <summary>
    /// A sketch with its geometry and constraints read from the text form, its Number nodes kept first; or
    /// why the text can't be read, naming the line. Nodes already there are kept where the text still has them (geometry
    /// by name, a constraint by what it says), so an edit through the text changes only what it changes. A dimension's
    /// value naming something is a dimension named earlier in the text, else one of the sketch's numbers, else what
    /// <paramref name="resolve"/> finds from the sketch (the graph: a node it can see, <c>inputs.width</c>).
    /// </summary>
    /// <para>A length's value written without a unit is in <paramref name="bare"/> (the document's unit, millimetres if not
    /// given); an angle's in degrees. Points and a circle's radius, where the maker drew, are millimetres where no unit is
    /// written. With <paramref name="refuseBare"/> (the tools, in a document not in millimetres), every bare length is
    /// refused, saying so.</para>
    public static (Node? Sketch, string? Problem) WithText(Node sketch, string text, Func<string, Dimension, Argument?>? resolve = null, NumberUnit? bare = null,
        bool refuseBare = false)
    {
        var (drawing, unreadable) = Drawing.Read(text);
        if (drawing is null)
        {
            return (null, unreadable);
        }

        var nodes = NodesOf(sketch);
        var kept = nodes.Where(n => !InSketchOnly(n)).ToList();
        var oldNames = nodes.Where(IsGeometry).ToDictionary(n => n.Id, n => n.Name ?? Unnamed(n));
        var oldLines = new Dictionary<string, Queue<Node>>(StringComparer.Ordinal);
        foreach (var c in nodes.Where(IsConstraint))
        {
            if (Said(c, oldNames, nodes) is { } said)
            {
                (oldLines.TryGetValue(said, out var q) ? q : oldLines[said] = new Queue<Node>()).Enqueue(c);
            }
        }

        if (refuseBare && Drawing.BareLength(drawing) is { } bareLength)
        {
            return (null, Refused(bareLength));
        }

        var read = new Reading([.. kept], new Dictionary<string, NodeId>(StringComparer.Ordinal), resolve, bare ?? NumberUnit.Millimetre);
        var made = new List<Node>();
        var names = new Dictionary<NodeId, string>();
        foreach (var line in drawing.Lines)
        {
            var (node, problem) = Convert(line, read);
            if (problem is not null)
            {
                return (null, problem);
            }

            if (IsGeometry(node!))
            {
                // Geometry by name: the node of that name, if there was one, keeps its id.
                var name = line.Words[0];
                var old = nodes.FirstOrDefault(n => IsGeometry(n) && (n.Name ?? Unnamed(n)) == name && n.Operation == node!.Operation);
                node = old is not null ? node! with { Id = old.Id } : node;
                read.Geometry[name] = node!.Id;
                names[node.Id] = node.Name ?? Unnamed(node);
            }
            else if (IsConstraint(node!) && Said(node!, names, [.. kept, .. made]) is { } said && oldLines.TryGetValue(said, out var same) &&
                     same.TryDequeue(out var old))
            {
                // A constraint saying what one already said keeps its id, written with the new geometry's names, as it
                // was. Given it here, as it's read, so a dimension after it that takes its value by name refers to the id
                // it keeps (given afterwards, that reference would be to an id no node has).
                node = node! with { Id = old.Id };
            }

            made.Add(node!);
            read.Earlier.Add(node!);
        }

        return (sketch.WithBlocks(Block.Of(Nodes, [.. kept, .. made])), null);
    }

    /// <summary>Lines of the text form added to the end of a sketch, as nodes; or why they can't be, naming the line (of
    /// those added). They may use the sketch's geometry and named dimensions by name.</summary>
    public static (Node? Sketch, string? Problem) Add(Node sketch, IEnumerable<string> lines, Func<string, Dimension, Argument?>? resolve = null, NumberUnit? bare = null,
        bool refuseBare = false)
    {
        var (drawing, unreadable) = Drawing.Read(string.Join('\n', lines));
        if (drawing is null)
        {
            return (null, unreadable);
        }

        if (refuseBare && Drawing.BareLength(drawing) is { } bareLength)
        {
            return (null, Refused(bareLength));
        }

        var nodes = NodesOf(sketch);
        var read = new Reading([.. nodes], nodes.Where(IsGeometry).ToDictionary(n => n.Name ?? Unnamed(n), n => n.Id, StringComparer.Ordinal), resolve, bare ?? NumberUnit.Millimetre);
        var added = new List<Node>();
        foreach (var line in drawing.Lines)
        {
            var (node, problem) = Convert(line, read);
            if (problem is not null)
            {
                return (null, problem);
            }

            if (IsGeometry(node!))
            {
                read.Geometry[line.Words[0]] = node!.Id;
            }

            added.Add(node!);
            read.Earlier.Add(node!);
        }

        return (sketch.WithBlocks(Block.Of(Nodes, [.. nodes, .. added])), null);
    }

    // What a line being read can refer to: the nodes before it (numbers and named dimensions, by name), the geometry by
    // name, and else what the caller finds.
    private sealed record Reading(List<Node> Earlier, Dictionary<string, NodeId> Geometry, Func<string, Dimension, Argument?>? Resolve, NumberUnit Bare);

    private static string Refused(string where) =>
        $"{where}: this document isn't in millimetres, so a length needs its unit: write it, as (40 mm, 0 mm) or 1.5 in.";

    private static (Node? Node, string? Problem) Convert(Drawing.Line line, Reading read)
    {
        string Where(string problem) => $"Line {line.Number}: {problem}";
        if (Drawing.Problem(line) is { } malformed)
        {
            return (null, Where(malformed));
        }

        var kind = line.Kind;
        var words = line.Words.ToList();
        var arguments = new List<(string, Argument)>();
        string? name = line.Name;
        if (Drawing.Entities.Contains(kind))
        {
            name = words[0];
            words.RemoveAt(0);
            if (read.Geometry.ContainsKey(name))
            {
                return (null, Where($"there's already a point, line, circle or arc called {name}."));
            }
        }
        else if (name is not null && read.Earlier.Any(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, Where($"there's already something in the sketch called {name}."));
        }

        var w = 0;
        foreach (var (parameter, slot) in Shapes[kind])
        {
            string? Next() => w < words.Count ? words[w++] : null;
            switch (slot)
            {
                case "P":
                    if (Next() is not { } p || Drawing.Point(p) is not { } point)
                    {
                        return (null, Where($"{kind} needs its points written (x, y)."));
                    }

                    arguments.Add((parameter, new Literal(new VectorValue(point.X, point.Y, 0))));
                    break;
                case "@P":
                    if (w < words.Count && words[w] == "at")
                    {
                        w++;
                        if (Next() is not { } q || Drawing.Point(q) is not { } held)
                        {
                            return (null, Where("fix … at needs a point, written (x, y)."));
                        }

                        arguments.Add((parameter, new Literal(new VectorValue(held.X, held.Y, 0))));
                    }

                    break;
                case "L":
                    if (Next() is not { } r || Drawing.Typed(r) is not ({ } typed and > 0, var unit) || unit is { Dimension: not Dimension.Length })
                    {
                        return (null, Where("a circle's radius is a length more than 0: 5, in millimetres, or with its unit, 0.2 in."));
                    }

                    // Where it was drawn: millimetres where no unit is written, and kept in the unit it was.
                    arguments.Add((parameter, Literal.Number(typed, unit ?? NumberUnit.Millimetre)));
                    break;
                case "within":
                    if (w < words.Count && words[w] == "within")
                    {
                        w++;
                        arguments.Add((parameter, new Literal(new BooleanValue(true))));
                    }

                    break;
                default:
                    if (slot == "about")
                    {
                        if (w < words.Count && words[w] == "about")
                        {
                            w++;
                        }
                        else
                        {
                            return (null, Where("symmetric takes two points, \"about\", and a line or a point."));
                        }
                    }

                    if (Next() is not { } reference)
                    {
                        if (slot == "R?")
                        {
                            break;
                        }

                        return (null, Where($"{kind} needs {Title(parameter).ToLowerInvariant()}."));
                    }

                    var (entity, part) = reference.Split('.') is [var e, var pt] ? (e, pt) : (reference, null);
                    if (!read.Geometry.TryGetValue(entity, out var target))
                    {
                        return (null, Where($"there's no point, line, circle or arc called {entity} above it."));
                    }

                    arguments.Add((parameter, part is null
                        ? new NodeReference(target)
                        : new PathReference(new NodeReference(target), SchematiqList.Create<PathStep>(new NameStep(part)))));
                    break;
            }
        }

        if (w < words.Count)
        {
            return (null, Where($"\"{string.Join(' ', words.Skip(w))}\" isn't part of {kind}."));
        }

        if (line.Construction)
        {
            arguments.Add(("construction", new Literal(new BooleanValue(true))));
        }

        if (line.Label is { } label)
        {
            arguments.Add(("label", new Literal(new VectorValue(label.X, label.Y, 0))));
        }

        if (line.Value is { } value)
        {
            // Of the dimension's own kind (D8): a length's bare number in the document's unit, an angle's in degrees; one
            // with a unit of the other kind is refused, as is any other kind of value.
            var wanted = kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length;
            if (Drawing.Typed(value) is var (typed, unit))
            {
                var given = unit ?? (wanted == Dimension.Angle ? NumberUnit.Degree : read.Bare);
                if (given.Dimension != wanted)
                {
                    return (null, Where($"{kind} needs {(wanted == Dimension.Angle ? "an angle" : "a length")}, and {value} is {(given.Dimension == Dimension.Angle ? "an angle" : "a length")}."));
                }

                arguments.Add(("value", Literal.Number(typed, given)));
            }
            else if (read.Earlier.LastOrDefault(n => string.Equals(n.Name, value, StringComparison.Ordinal) && (IsDimension(n) || !InSketchOnly(n))) is { } earlier)
            {
                arguments.Add(("value", new NodeReference(earlier.Id)));
            }
            else if (read.Resolve?.Invoke(value, wanted) is { } found)
            {
                arguments.Add(("value", found));
            }
            else
            {
                return (null, Where($"there's no number called {value} that the sketch can see: give a value (40 mm), a dimension named before it, " +
                                    "a Number in the sketch, or one above it."));
            }
        }

        var made = Node.Create(OperationOf(kind), 1, [.. arguments]);
        return (name is null || name.StartsWith(kind + "_", StringComparison.Ordinal) ? made : made.WithName(name), null);
    }

    /// <summary>A new sketch node with its drawing read from text, after these Number nodes.</summary>
    public static Node Create(string text, params Node[] numbers)
    {
        var empty = Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(Nodes, numbers));
        var (sketch, problem) = WithText(empty, text);
        return sketch ?? throw new ArgumentException(problem, nameof(text));
    }

    // ----- Edits made directly, as sketch mode makes them

    /// <summary>A sketch with a node taken out: an entity with the constraints that refer to it, or one constraint.</summary>
    public static Node Without(Node sketch, NodeId id)
    {
        var nodes = NodesOf(sketch);
        if (nodes.FirstOrDefault(n => n.Id == id) is not { } gone)
        {
            return sketch;
        }

        bool Refers(Node n) => IsConstraint(n) && n.Arguments.Values.Any(a => a is NodeReference r && r.Node == id || a is PathReference { Root: NodeReference p } && p.Node == id);
        return sketch.WithBlocks(Block.Of(Nodes, [.. nodes.Where(n => n.Id != gone.Id && !(IsGeometry(gone) && Refers(n)))]));
    }

    /// <summary>A sketch with one of its nodes changed.</summary>
    public static Node With(Node sketch, NodeId id, Func<Node, Node> change) =>
        sketch.WithBlocks(Block.Of(Nodes, [.. NodesOf(sketch).Select(n => n.Id == id ? change(n) : n)]));

    /// <summary>A sketch with every entity drawn where a solution put it (to the thousandth of a millimetre), so it
    /// solves to the same place next time; <paramref name="ids"/> gives each of the solution's ids its node.</summary>
    public static Node WithPositions(Node sketch, SketchSolution solution, IReadOnlyDictionary<string, NodeId> ids)
    {
        static Literal P(Point2D p) => new(new VectorValue(Math.Round(p.X, 3) + 0.0, Math.Round(p.Y, 3) + 0.0, 0)); // + 0.0: never -0
        var byNode = ids.ToDictionary(kv => kv.Value, kv => kv.Key);
        return sketch.WithBlocks(Block.Of(Nodes, [.. NodesOf(sketch).Select(n =>
            !IsGeometry(n) || !byNode.TryGetValue(n.Id, out var id) ? n
            : solution.Entities.FirstOrDefault(e => e.Id == id) switch
            {
                SketchPoint e => n.WithArgument("at", P(e.Position)),
                SketchLine e => n.WithArgument("start", P(e.Start)).WithArgument("end", P(e.End)),
                SketchCircle e => n.WithArgument("center", P(e.Center)).WithArgument("radius", new Literal(new NumberValue(Math.Round(e.Radius, 3), Dimension.Length))),
                SketchArc e => n.WithArgument("center", P(e.Center)).WithArgument("start", P(e.Start)).WithArgument("end", P(e.End)),
                _ => n,
            })]));
    }

    // ----- The solve, and each node's result

    /// <summary>A sketch worked out: its own result, and each of its geometry and constraint nodes'.</summary>
    public sealed record Solved(Value Result, IReadOnlyDictionary<NodeId, Value> Nodes);

    /// <summary>
    /// The value each dimension's value argument refers to, to be worked out before the solve: the argument, found by
    /// following dimensions named by others to the one with a value; or why it can't be, if it's a dimension that's
    /// driven, or something that itself depends on the solve (which would go round in a loop).
    /// </summary>
    public static IReadOnlyDictionary<NodeId, (Argument? Argument, string? Problem)> Values(Node sketch)
    {
        var nodes = NodesOf(sketch);
        var byId = nodes.ToDictionary(n => n.Id);
        var index = nodes.Select((n, i) => (n.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var result = new Dictionary<NodeId, (Argument?, string?)>();
        foreach (var dimension in nodes.Where(IsDimension))
        {
            var argument = dimension.Arguments.GetValueOrDefault("value");
            if (argument is null or Literal)
            {
                continue; // driven, or typed: written as it is
            }

            var seen = new HashSet<NodeId> { dimension.Id };
            while (argument is NodeReference r && byId.TryGetValue(r.Node, out var other) && IsDimension(other))
            {
                if (!seen.Add(other.Id))
                {
                    result[dimension.Id] = (null, "its value goes round in a loop of dimensions.");
                    argument = null;
                    break;
                }

                argument = other.Arguments.GetValueOrDefault("value");
                if (argument is null)
                {
                    result[dimension.Id] = (null, $"it uses {other.Name ?? "a dimension"}, which is driven: it's what the solve measures, so it can't size another.");
                    break;
                }
            }

            if (result.ContainsKey(dimension.Id) || argument is null)
            {
                continue;
            }

            if (argument is Literal)
            {
                result[dimension.Id] = (argument, null); // another dimension's typed value
                continue;
            }

            result[dimension.Id] = DependsOnSolve(nodes, argument)
                ? (null, "its value is worked out from the sketch's own solved geometry, so the solve would depend on itself.")
                : (argument, null);
        }

        return result;
    }

    // Whether an argument, followed through a sketch's numbers, reaches its geometry or constraints.
    private static bool DependsOnSolve(ISchematiqList<Node> nodes, Argument argument)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        var todo = new Stack<Argument>([argument]);
        var visited = new HashSet<NodeId>();
        while (todo.TryPop(out var a))
        {
            switch (a)
            {
                case NodeReference r when byId.TryGetValue(r.Node, out var n):
                    if (InSketchOnly(n))
                    {
                        return true;
                    }

                    if (visited.Add(n.Id))
                    {
                        foreach (var inner in n.Arguments.Values)
                        {
                            todo.Push(inner);
                        }
                    }

                    break;
                case PathReference p:
                    todo.Push(p.Root);
                    break;
                case Call c:
                    foreach (var inner in c.Arguments.Values)
                    {
                        todo.Push(inner);
                    }

                    break;
            }
        }

        return false;
    }

    /// <summary>Whether one of a sketch's Number nodes is worked out from the sketch's own solve (its
    /// geometry's or dimensions' results), so comes after it.</summary>
    public static bool UsesSolve(Node sketch, NodeId id)
    {
        var nodes = NodesOf(sketch);
        return nodes.FirstOrDefault(n => n.Id == id) is { } node && !InSketchOnly(node) &&
               DependsOnSolve(nodes, new NodeReference(id));
    }

    /// <summary>
    /// Works out a sketch from its nodes, given the value each dimension that refers to something has (from
    /// <see cref="Values"/>, worked out by the evaluator; an error there is that dimension's), and the names of nodes, to
    /// name those values in Kerf's messages.
    /// </summary>
    public static Solved Evaluate(Node sketch, IReadOnlyDictionary<NodeId, Value> values, Func<NodeId, string?> nameOf)
    {
        var nodes = NodesOf(sketch);
        var all = nodes.Where(InSketchOnly).ToList();
        var parts = new Dictionary<NodeId, Value>();
        Solved Failed(NodeId at, ErrorValue error, string code)
        {
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == at ? error with { Cause = error.Cause ?? at } : ErrorValue.NotRun("the sketch's " + code, error, at);
            }

            return new Solved(error with { Message = $"{Label(sketch, at)}: {error.Message}", Cause = error.IsNotRun ? error.Cause : null }, parts);
        }

        if (values.FirstOrDefault(v => v.Value is ErrorValue) is { Value: ErrorValue bad } failed)
        {
            return Failed(failed.Key, bad, "dimensions");
        }

        // Each value from elsewhere goes to Kerf by a name of its own: what it's called, made unique.
        var used = new HashSet<string>(nodes.Select(n => n.Name).OfType<string>(), StringComparer.Ordinal);
        var keys = new Dictionary<NodeId, string>();
        var dimensions = new Dictionary<string, Value>(StringComparer.Ordinal);
        string? Key(Node constraint, Argument argument)
        {
            if (!values.TryGetValue(constraint.Id, out var given))
            {
                return null;
            }

            if (!keys.TryGetValue(constraint.Id, out var key))
            {
                var stem = argument switch
                {
                    PathReference { Steps: [.., NameStep last] } => last.Name,
                    NodeReference r => nameOf(r.Node) ?? "value",
                    _ => "value",
                };
                // One of the sketch's own numbers or dimensions keeps its name (names are unique in a sketch); anything else
                // is named for what it is, made unique among the sketch's names and the other values'.
                if (nodes.FirstOrDefault(n => argument is NodeReference r && n.Id == r.Node) is { Name: { } own })
                {
                    key = own;
                }
                else
                {
                    key = stem;
                    for (var k = 1; used.Contains(key) || dimensions.ContainsKey(key) && !Equals(dimensions[key], given); k++)
                    {
                        key = $"{stem}{k}";
                    }
                }

                keys[constraint.Id] = key;
                dimensions[key] = given;
            }

            return keys[constraint.Id];
        }

        var written = Text(sketch, Key);
        if (written.Problem is { } problem)
        {
            return Failed(written.At!.Value, new ErrorValue("swarf.drawing", problem), "drawing");
        }

        var outcome = ConstrainedSketches.Solve(written.Text, dimensions);
        var byLine = written.Lines;
        string Named(string message) => LineNumber().Replace(message, m =>
            int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is var n && n >= 1 && n <= byLine.Count ? Label(sketch, byLine[n - 1]) : m.Value);

        if (outcome.Drawing is not { } drawing || outcome.Solution is not { } solution)
        {
            // Not read or built: the line it names is the node at fault.
            var message = outcome.Result is ErrorValue e ? e.Message : "";
            var at = LineNumber().Match(message) is { Success: true } m && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is var k && k >= 1 && k <= byLine.Count
                ? byLine[k - 1] : (NodeId?)null;
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == at ? new ErrorValue("swarf.drawing", LineNumber().Replace(message, "").TrimStart(' ', ':', '(').Trim()) { Cause = at, Detail = (outcome.Result as ErrorValue)?.Detail }
                    : ErrorValue.NotRun("the sketch's drawing", null, at ?? sketch.Id);
            }

            return new Solved(outcome.Result is ErrorValue failure ? failure with { Message = Named(failure.Message), Detail = failure.Detail is { } d ? Named(d) : null } : outcome.Result, parts);
        }

        var errors = solution.Issues.Where(i => i.Severity == Severity.Error).ToList();
        var warnings = solution.Issues.Where(i => i.Severity == Severity.Warning).ToList();
        var free = outcome.Failed ? [] : solution.FreeEntities.ToDictionary(f => f.Id, f => f.Coordinates, StringComparer.Ordinal);
        var named = new Dictionary<string, Value>(StringComparer.Ordinal);
        for (var i = 0; i < drawing.Lines.Count; i++)
        {
            var line = drawing.Lines[i];
            var id = byLine[i];
            var kerf = Drawing.Entities.Contains(line.Kind) ? line.Words[0] : drawing.IdOf(line);
            var error = errors.FirstOrDefault(x => x.Ids.Contains(kerf));
            if (outcome.Failed)
            {
                parts[id] = error is not null ? ConstrainedSketches.ErrorOf(error) with { Cause = id } : ErrorValue.NotRun("the sketch's solve", null, sketch.Id);
                continue;
            }

            Value value = line.Kind switch
            {
                "point" or "line" or "circle" or "arc" => Entity(solution.Entity(kerf), free.TryGetValue(kerf, out var loose) ? loose : null, kerf),
                _ when Drawing.Dimensions.Contains(line.Kind) => new NumberValue(solution.Measure(kerf), line.Kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length),
                _ => new BooleanValue(true),
            };
            var said = warnings.Where(x => x.Ids.Contains(kerf)).Select(ConstrainedSketches.NoticeOf).ToList();
            parts[id] = said.Count > 0 ? value with { Warnings = Explain.Notices(Flow.Sketch, "Sketch", null, said) } : value;
            if (nodes.First(n => n.Id == id).Name is { } name)
            {
                named[name] = parts[id];
            }
        }

        var result = outcome.Result is ErrorValue bad2 ? bad2 with { Message = Named(bad2.Message), Detail = bad2.Detail is { } d2 ? Named(d2) : null }
            : outcome.Result is SketchValue sketched ? sketched with { Parts = named } : outcome.Result;
        return new Solved(result, parts);
    }

    /// <summary>
    /// Works out a sketch from its nodes, given the value each dimension that refers to something has (from
    /// <see cref="Values"/>, worked out by the evaluator; an error there is that dimension's), and the names of nodes, to
    /// name those values in Kerf's messages. The solver's input is read from the nodes (<see cref="SketchInput"/>), not
    /// through the text form.
    /// </summary>
    public static Solved Solve(Node sketch, IReadOnlyDictionary<NodeId, Value> values, Func<NodeId, string?> nameOf)
    {
        var nodes = NodesOf(sketch);
        var all = nodes.Where(InSketchOnly).ToList();
        var parts = new Dictionary<NodeId, Value>();
        Solved Failed(NodeId at, ErrorValue error, string code)
        {
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == at ? error with { Cause = error.Cause ?? at } : ErrorValue.NotRun("the sketch's " + code, error, at);
            }

            return new Solved(error with { Message = $"{Label(sketch, at)}: {error.Message}", Cause = error.IsNotRun ? error.Cause : null }, parts);
        }

        if (values.FirstOrDefault(v => v.Value is ErrorValue) is { Value: ErrorValue bad } failed)
        {
            return Failed(failed.Key, bad, "dimensions");
        }

        var (key, dimensions) = Keys(nodes, values, nameOf);
        var (input, problem, at) = SketchInput.Of(sketch, key);
        if (input is null)
        {
            return Failed(at!.Value, new ErrorValue("swarf.drawing", problem!), "drawing");
        }

        var outcome = ConstrainedSketches.Solve(input, dimensions);
        if (outcome.Solution is not { } solution)
        {
            // Not built: the node it names is the one at fault, its message without the sketch's words around it; the
            // sketch's error names it.
            var refused = outcome.Refused;
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == refused?.At
                    ? new ErrorValue("swarf.drawing", (refused.Words is null ? refused.Problem : $"{refused.Words}): {refused.Problem}").TrimStart(' ', ':', '(').Trim())
                    {
                        Cause = refused.At, Detail = (outcome.Result as ErrorValue)?.Detail,
                    }
                    : ErrorValue.NotRun("the sketch's drawing", null, refused?.At ?? sketch.Id);
            }

            return new Solved(outcome.Result is ErrorValue failure && refused is not null
                ? failure with { Message = refused.Words is null ? $"{Label(sketch, refused.At)}: {failure.Message}" : $"{Label(sketch, refused.At)} ({refused.Words}): {failure.Message}" }
                : outcome.Result, parts);
        }

        var errors = solution.Issues.Where(i => i.Severity == Severity.Error).ToList();
        var warnings = solution.Issues.Where(i => i.Severity == Severity.Warning).ToList();
        var free = outcome.Failed ? [] : solution.FreeEntities.ToDictionary(f => f.Id, f => f.Coordinates, StringComparer.Ordinal);
        var named = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var item in input.Items)
        {
            var error = errors.FirstOrDefault(x => x.Ids.Contains(item.Id));
            if (outcome.Failed)
            {
                parts[item.Node] = error is not null ? ConstrainedSketches.ErrorOf(error) with { Cause = item.Node } : ErrorValue.NotRun("the sketch's solve", null, sketch.Id);
                continue;
            }

            Value value = item.Kind switch
            {
                "point" or "line" or "circle" or "arc" => Entity(solution.Entity(item.Id), free.TryGetValue(item.Id, out var loose) ? loose : null, item.Id),
                _ when Drawing.Dimensions.Contains(item.Kind) => new NumberValue(solution.Measure(item.Id), item.Kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length),
                _ => new BooleanValue(true),
            };
            var said = warnings.Where(x => x.Ids.Contains(item.Id)).Select(ConstrainedSketches.NoticeOf).ToList();
            parts[item.Node] = said.Count > 0 ? value with { Warnings = Explain.Notices(Flow.Sketch, "Sketch", null, said) } : value;
            if (nodes.First(n => n.Id == item.Node).Name is { } name)
            {
                named[name] = parts[item.Node];
            }
        }

        return new Solved(outcome.Result is SketchValue sketched ? sketched with { Parts = named } : outcome.Result, parts);
    }

    // The name each value from elsewhere goes to Kerf by, as a dimension is read, and the values by those names: one of
    // the sketch's own numbers or dimensions by its name (names are unique in a sketch); anything else named for what it
    // is, made unique among the sketch's names and the other values'. Named in the nodes' order, as they're read.
    private static (Func<Node, Argument, string?> Key, Dictionary<string, Value> Values) Keys(ISchematiqList<Node> nodes, IReadOnlyDictionary<NodeId, Value> values,
        Func<NodeId, string?> nameOf)
    {
        var used = new HashSet<string>(nodes.Select(n => n.Name).OfType<string>(), StringComparer.Ordinal);
        var keys = new Dictionary<NodeId, string>();
        var dimensions = new Dictionary<string, Value>(StringComparer.Ordinal);
        string? Key(Node constraint, Argument argument)
        {
            if (!values.TryGetValue(constraint.Id, out var given))
            {
                return null;
            }

            if (!keys.TryGetValue(constraint.Id, out var key))
            {
                var stem = argument switch
                {
                    PathReference { Steps: [.., NameStep last] } => last.Name,
                    NodeReference r => nameOf(r.Node) ?? "value",
                    _ => "value",
                };
                if (nodes.FirstOrDefault(n => argument is NodeReference r && n.Id == r.Node) is { Name: { } own })
                {
                    key = own;
                }
                else
                {
                    key = stem;
                    for (var k = 1; used.Contains(key) || dimensions.ContainsKey(key) && !Equals(dimensions[key], given); k++)
                    {
                        key = $"{stem}{k}";
                    }
                }

                keys[constraint.Id] = key;
                dimensions[key] = given;
            }

            return keys[constraint.Id];
        }

        return (Key, dimensions);
    }

    private static string Label(Node sketch, NodeId? id) =>
        NodesOf(sketch).FirstOrDefault(n => n.Id == id) is { } node
            ? node.Name ?? $"the {Kinds[KindOf(node.Operation) ?? "line"].Display.ToLowerInvariant()} constraint"
            : "the sketch";

    // A solved entity as a group of values: where it ended up, how big, and what of it is still free, if anything.
    private static Value Entity(object? entity, IReadOnlyList<string>? free, string id)
    {
        static Value P(Point2D p) => new VectorValue(p.X, p.Y, 0);
        static Value L(double x) => new NumberValue(x, Dimension.Length);
        (string, Value)[] values = entity switch
        {
            SketchPoint p => [("at", P(p.Position))],
            SketchLine l => [("start", P(l.Start)), ("end", P(l.End)), ("length", L(Math.Sqrt(Math.Pow(l.End.X - l.Start.X, 2) + Math.Pow(l.End.Y - l.Start.Y, 2))))],
            SketchCircle c => [("center", P(c.Center)), ("radius", L(c.Radius))],
            SketchArc a => [("center", P(a.Center)), ("start", P(a.Start)), ("end", P(a.End)), ("radius", L(a.Radius)), ("angle", new NumberValue(a.SweepAngle, Dimension.Angle))],
            _ => [],
        };
        if (free is { Count: > 0 })
        {
            values = [.. values, ("free", new TextValue(string.Join(", ", free.Select(c => c.StartsWith(id + ".", StringComparison.Ordinal) ? c[(id.Length + 1)..] : c))))];
        }

        return new GroupValue(values.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, v) => d.SetItem(v.Item1, v.Item2)));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"Line (\d+)")]
    private static partial System.Text.RegularExpressions.Regex LineNumberPattern();

    private static System.Text.RegularExpressions.Regex LineNumber() => LineNumberPattern();
}
