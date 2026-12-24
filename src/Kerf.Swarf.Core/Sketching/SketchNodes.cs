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
/// can see (a Number in the sketch, a named dimension, one above it). The sketch is solved as one, from its nodes
/// (<see cref="SketchInput"/>); each node then gets its own result from the one solution. The drawing's text form
/// (<see cref="Drawing"/>) is written from the same reading of the nodes and read back into them: what the assistants,
/// the command line and the inspector read and write, never on the way to the solve.
/// </summary>
public static partial class SketchNodes
{
    /// <summary>A sketch's one block (owner, 18 November 2026: no separate blocks for dimensions, geometry and
    /// constraints): its geometry, its constraints and dimensions, and any Number nodes, in one list.</summary>
    public const string Nodes = "nodes";

    /// <summary>A point's name (step 12c of docs/kerf-features.md): among the constraints, as it says something of the geometry
    /// it refers to, but it holds nothing, so the solve is never given it.</summary>
    public const string NameKind = "name";

    /// <summary>The operation prefixes: what's drawn, what holds it, and what measures it.</summary>
    public const string GeometryPrefix = "geometry.", RelationPrefix = "constraint.", DimensionPrefix = "dimension.";

    // ----- The operations

    // How each kind's arguments read in the text form, in order: a reference (R), an optional one (R?), a point (P), three
    // or more points, as many as there are (P+), an optional point after "at" (@P), a length (L), a word that's there or
    // not (within), and a word always written between two references (about).
    private static readonly Dictionary<string, (string Name, string Slot)[]> Shapes = new(StringComparer.Ordinal)
    {
        ["point"] = [("at", "P")],
        ["line"] = [("start", "P"), ("end", "P")],
        ["circle"] = [("center", "P"), ("radius", "L")],
        ["arc"] = [("center", "P"), ("start", "P"), ("end", "P")],
        ["ellipse"] = [("center", "P"), ("major", "P"), ("minor", "L")],
        ["spline"] = [("points", "P+")],
        // An edge of the model (S: a selector of edges), which the text form doesn't write: it is the graph's.
        [ModelEdges.Kind] = [(ModelEdges.Of, "S")],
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
        [NameKind] = [("point", "R")],
        ["distance"] = [("a", "R"), ("b", "R")],
        ["hdistance"] = [("a", "R"), ("b", "R")],
        ["vdistance"] = [("a", "R"), ("b", "R")],
        ["length"] = [("line", "R")],
        ["radius"] = [("curve", "R")],
        ["diameter"] = [("curve", "R")],
        ["angle"] = [("a", "R"), ("b", "R")],
        ["arc-angle"] = [("arc", "R")],
        ["major-radius"] = [("ellipse", "R")],
        ["minor-radius"] = [("ellipse", "R")],
    };

    private static readonly Dictionary<string, (string Display, string Doc)> Kinds = new(StringComparer.Ordinal)
    {
        ["point"] = ("Point", "A point in the sketch: where a hole goes, unless it's construction."),
        ["line"] = ("Line", "A straight line from its start to its end."),
        ["circle"] = ("Circle", "A circle: its centre and radius."),
        ["arc"] = ("Arc", "An arc about its centre, counter-clockwise from its start to its end."),
        ["ellipse"] = ("Ellipse", "An ellipse: its centre, the end of its major axis (major), and its minor radius, its minor axis a quarter turn " +
                                  "counter-clockwise from its major. Its points are center and major; its major and minor radii can be dimensioned."),
        ["spline"] = ("Spline", "A smooth curve steered by its control points: it starts at the first and ends at the last, leaving and arriving " +
                                "along the first and last legs between them, and is drawn towards the points between, which it doesn't pass " +
                                "through. A cubic B-spline (a quadratic with three points). Its points are start, p1, p2, …, end, each held " +
                                "and dimensioned like any point; an end's leg held tangent holds the direction it leaves or arrives in."),
        [ModelEdges.Kind] = ("Model edge", "An edge of the model, seen on the sketch's plane: a line, circle or arc held where the model puts it, " +
                                           "for the sketch's own geometry to be held to and dimensioned from. It moves with the edge when the model " +
                                           "changes, and the sketch follows it there step by step, as it follows a drag, its values going with it; " +
                                           "something gone across what it is measured from on the way, or turned over on the way (a line now running " +
                                           "the other way), is a warning, and where the sketch can't follow it there (there is no answer on the way) " +
                                           "the sketch has none, which is its error. It isn't part of the sketch's " +
                                           "faces. A line's start is the end that keeps it running within a quarter turn of the way it ran when the " +
                                           "sketch was last drawn, whichever way the model's edge runs, and it warns where it has turned more than 45°; " +
                                           "turned more than 135°, nothing can tell (a turn of 150° looks like one of 30° the other way, a half turn " +
                                           "like none), so its ends are taken the other way round, and nothing says so but the selector, where it now " +
                                           "selects an edge that has moved. When it is made, its start is its end with the smaller x on the sketch's " +
                                           "plane (the smaller y, where it stands upright)."),
        ["coincident"] = ("Coincident", "Two points in the same place: joins lines and arcs end to end."),
        ["on"] = ("On", "A point on a line, circle, arc, ellipse or spline; within a line's or an arc's ends if asked."),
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
        [NameKind] = ("Name", "A point's name, for a loft to join sections by: this node's own name is the name, up to 32 letters, digits and _, " +
                              "starting with a letter. A loft set to join At named points runs from the point of a name on one section to the " +
                              "point of that name on the next. It holds nothing and measures nothing. The point is a corner, or any other point " +
                              "on one of the sketch's edges: for a place along a line or a circle, draw a construction point held on it, and name that."),
        ["distance"] = ("Distance", "How far apart two points, or a point and a line, are."),
        ["hdistance"] = ("Horizontal distance", "How far apart two points are across."),
        ["vdistance"] = ("Vertical distance", "How far apart two points are up and down."),
        ["length"] = ("Length", "How long a line is."),
        ["radius"] = ("Radius", "An arc's or a circle's radius."),
        ["diameter"] = ("Diameter", "A circle's or an arc's diameter."),
        ["angle"] = ("Angle", "The angle between two lines."),
        ["arc-angle"] = ("Arc angle", "How far round an arc goes."),
        ["major-radius"] = ("Major radius", "An ellipse's major radius: from its centre to the end of its major axis."),
        ["minor-radius"] = ("Minor radius", "An ellipse's minor radius: from its centre to its rim, square to its major axis."),
    };

    /// <summary>The kind a node's operation draws or constrains ("line", "coincident", "length"), or null.</summary>
    public static string? KindOf(string operation) =>
        operation.StartsWith(GeometryPrefix, StringComparison.Ordinal) ? operation[GeometryPrefix.Length..]
        : operation.StartsWith(RelationPrefix, StringComparison.Ordinal) ? operation[RelationPrefix.Length..]
        : operation.StartsWith(DimensionPrefix, StringComparison.Ordinal) ? operation[DimensionPrefix.Length..]
        : null;

    /// <summary>The operation of a kind: geometry.line, constraint.horizontal, dimension.length.</summary>
    public static string OperationOf(string kind) =>
        (Drawing.Named(kind) ? GeometryPrefix : Drawing.Dimensions.Contains(kind) ? DimensionPrefix : RelationPrefix) + kind;

    /// <summary>Whether an operation only belongs in a sketch: what's drawn, constrained or measured.</summary>
    public static bool InSketchOnly(string operation) =>
        KindOf(operation) is { } kind && (Shapes.ContainsKey(kind) || Drawing.Derived.Contains(kind) && operation.StartsWith(GeometryPrefix, StringComparison.Ordinal));

    /// <summary>Whether a node of an operation may go in a sketch: its own nodes, and numbers worked out beside them.</summary>
    public static bool Allowed(string operation) => InSketchOnly(operation) || operation is "value.number";

    /// <summary>Whether a node is geometry: a point, line, circle, arc, ellipse, spline or model edge.</summary>
    public static bool IsGeometry(Node node) => node.Operation.StartsWith(GeometryPrefix, StringComparison.Ordinal) && InSketchOnly(node.Operation);

    /// <summary>Whether a node is a constraint or a dimension.</summary>
    public static bool IsConstraint(Node node) => InSketchOnly(node.Operation) && !IsGeometry(node);

    /// <summary>Whether a node is a dimension: a constraint with a value.</summary>
    public static bool IsDimension(Node node) => node.Operation.StartsWith(DimensionPrefix, StringComparison.Ordinal) && InSketchOnly(node.Operation);

    /// <summary>A sketch's nodes, in order.</summary>
    public static ISchematiqList<Node> NodesOf(Node sketch) => sketch.Block(Nodes)?.Nodes ?? SchematiqList.Empty<Node>();

    /// <summary>Every kind's operation. The evaluator works them out with their sketch, so their own Evaluate is never
    /// called.</summary>
    public static IEnumerable<Operation> Operations() => All.Value;

    // Made once: what reads a node's operation asks often (what a node is called, a pattern read).
    private static readonly Lazy<Operation[]> All = new(() => [.. Shapes.Keys.Select(Make), .. DerivedOperations()]);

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
                    Documentation = $"The {(kind == "ellipse" ? "minor radius" : "radius")} it was drawn with, in millimetres. The solve may change it.",
                },
                "P+" => new Parameter(name, Title(name), ValueKind.List)
                {
                    Documentation = $"Its control points where they were drawn, {Drawing.FewestSplinePoints} or more, each (x, y) in millimetres, from " +
                                    "its start to its end. The solve may move them.",
                },
                "within" => new Parameter(name, "Within its ends", ValueKind.Boolean)
                {
                    Default = new BooleanValue(false), Documentation = "Keep the point between the curve's ends, not anywhere along it.",
                },
                "S" => new Parameter(name, "Edge", ValueKind.Edges)
                {
                    Documentation = "The one edge of the model it is: a selector of the edges of a shape before the sketch, which remembers " +
                                    "the edge it selected and warns if it now selects another. Picked in the view in sketch mode, with Model edge.",
                },
                _ => new Parameter(name, Title(name), ValueKind.Any)
                {
                    Documentation = slot == "R?" ? "A second point, to line up with the first (level for Horizontal, one above the other for Vertical); or nothing, for a line."
                        : name == "ellipse" ? "An ellipse of the sketch."
                        : "A point, line, circle, arc, ellipse or spline of the sketch, or a point of one (bottom.end).",
                },
            });
        }

        // A model edge is the model's, not drawn, so it is never construction: it is never part of the faces anyway. It
        // stores where it was when the sketch was last drawn, as drawn geometry stores where it was drawn.
        if (kind == ModelEdges.Kind)
        {
            parameters.AddRange(ModelEdges.StoredParameters());
        }

        if (geometry && Drawing.Drawn.Contains(kind))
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
            Id = OperationOf(kind), DisplayName = display, Icon = "pen-line",
            NameStem = kind == ModelEdges.Kind ? ModelEdges.Stem : kind,
            Category = geometry ? "Sketch geometry" : dimension ? "Sketch dimensions" : "Sketch constraints",
            Documentation = doc + " Only in a sketch.",
            Parameters = parameters,
            Output = geometry ? ValueKind.Group : dimension ? ValueKind.Number : ValueKind.Boolean,
            // A sketch's own nodes are its drawing: none works on the node before it, and none is carried on.
            Chain = Chain.None,
            Evaluate = _ => new ErrorValue("swarf.internal", "A sketch's nodes are worked out with their sketch."),
            Export = _ => throw new InvalidOperationException("A sketch's nodes are written with their sketch."),
        };
    }

    private static string Title(string name) => name switch
    {
        "a" => "First", "b" => "Second", "at" => "At", "center" => "Centre", "major" => "Major axis's end", "minor" => "Minor radius",
        "points" => "Control points",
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

    /// <summary>
    /// The name of a sketch's origin (D11 of docs/format-4.md): the point (0, 0) on its plane, which every sketch has and
    /// no node is. A constraint holds something to it by naming it (<c>coincident circle.center origin</c>); in the file,
    /// as an argument of its own, <see cref="SketchFrame"/> (<c>{"sketch": "origin"}</c>), which is no node's id, so nothing
    /// that follows references counts it as a use, and a copy carries it as it is.
    /// </summary>
    public const string Origin = SketchFrame.OriginName;

    /// <summary>Whether a reference in the text form is to the sketch's origin.</summary>
    public static bool IsOrigin(string reference) => reference == Origin;

    /// <summary>
    /// The names of a sketch's own axes in the text form (draft 37; C20): its X axis and its Y axis, lines through its
    /// origin that the solve never moves, named by its constraints and dimensions wherever a line can be
    /// (<c>angle x-axis line1 = 30°</c>), as the origin is a point. In the file, <see cref="SketchFrame.Horizontal"/> and
    /// <see cref="SketchFrame.Vertical"/> (<c>{"sketch": "x"}</c>, <c>{"sketch": "y"}</c>, F9b's), no node's id. Never drawn as
    /// lines a maker can grab.
    /// </summary>
    public const string XAxis = "x-axis", YAxis = "y-axis";

    /// <summary>Whether a reference in the text form is to one of the sketch's own axes.</summary>
    public static bool IsAxis(string reference) => reference is XAxis or YAxis;

    /// <summary>Whether a reference in the text form is to a part of the sketch's own frame: its origin or an axis.</summary>
    public static bool IsFrame(string reference) => IsOrigin(reference) || IsAxis(reference);

    /// <summary>What each of a sketch's geometry nodes is called in the text form.</summary>
    public static Dictionary<NodeId, string> Names(Node sketch) => NodesOf(sketch).Where(IsGeometry).ToDictionary(n => n.Id, n => n.Name ?? Unnamed(n));

    // What a constraint says, to tell whether a constraint read from the text says what one already did: its line, with a
    // value that refers to a node written as exactly what it refers to (by id, through any path or expression), so a
    // value from outside the sketch is compared as surely as one inside it.
    private static string? Said(Node node, IReadOnlyDictionary<NodeId, string> names, IEnumerable<Node> sketch) =>
        Read(node, names, sketch, (_, argument) => Exactly(argument)) is ({ } item, null) ? Render(item, units: false) : null;

    private static string Exactly(Argument argument) => argument switch
    {
        NodeReference r => $"@{r.Node.Value}",
        SketchFrame f => f.InSketch,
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
        if (Drawing.Derived.Contains(kind))
        {
            return ReadDerived(node, kind, names, sketch, value);
        }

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
                case "P+":
                    if (given is not Literal { Value: ListValue list } || list.Items.Any(i => i is not VectorValue))
                    {
                        return (null, $"{Title(name)} must be a list of points, each written (x, y).");
                    }

                    if (list.Items.Count < Drawing.FewestSplinePoints)
                    {
                        return (null, $"A spline needs {Drawing.FewestSplinePoints} or more control points, and this has {list.Items.Count}.");
                    }

                    points.AddRange(list.Items.Cast<VectorValue>());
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
                case "S":
                    break; // a model edge's edge: where it is comes from the evaluation (SketchInput.Item.Projected)
                default:
                    if (given is null && slot == "R?")
                    {
                        break;
                    }

                    if (Reference(given, names, sketch as IReadOnlyList<Node> ?? [.. sketch]) is not { } written)
                    {
                        return (null, given is null
                            ? $"{Kinds[kind].Display} needs {Title(name).ToLowerInvariant()}: a point, line, circle, arc, ellipse or spline of the sketch."
                            : $"{Title(name)} must be a point, line, circle, arc, ellipse or spline of the sketch, or a point of one (bottom.end).");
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
                // Its value went with what it used (a Number or a named dimension deleted): said by what it measures, as the
                // question before the delete said it, and what went.
                case Missing:
                    return (null, MissingValues(sketch, [node]));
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
        words.AddRange(item.IsDerived ? DerivedWords(item, units) : WordsOf(item, units));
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
    internal static string Words(SketchInput.Item item) => $"{item.Kind} {string.Join(' ', item.IsDerived ? DerivedWords(item, units: false) : WordsOf(item, units: false))}";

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
                case "P+":
                    words.AddRange(item.Points.Skip(p).Select(P));
                    p = item.Points.Count;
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
                case "S":
                    break; // a model edge's edge is the graph's selector, not the text's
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

    private static string? Reference(Argument? argument, IReadOnlyDictionary<NodeId, string> names, IReadOnlyList<Node>? nodes = null) => argument switch
    {
        NodeReference r when names.TryGetValue(r.Node, out var name) => name,
        SketchFrame f => f.InSketch,
        // Into a pattern or an offset (C20): a copy, or an offset's curve, by the id its geometry has (row[2]/hole.center).
        PathReference p when nodes is not null && DerivedReference(p, names, nodes) is { } derived => derived,
        PathReference { Root: NodeReference r, Steps: [NameStep step] } when names.TryGetValue(r.Node, out var name) &&
                                                                          (nodes?.FirstOrDefault(n => n.Id == r.Node) is not { } root || !IsDerived(root)) => $"{name}.{step.Name}",
        _ => null,
    };

    internal static string Point(VectorValue v) => $"({N(v.X)}, {N(v.Y)})";

    private static string PointWithUnits(VectorValue v) => $"({N(v.X)} mm, {N(v.Y)} mm)";

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Each of Kerf's ids in a sketch (geometry by name, a constraint by its name, its value's or its kind and a
    /// count, as the text form's reading gives them too), and the node it is; none if a node can't be read.</summary>
    public static IReadOnlyDictionary<string, NodeId> Ids(Node sketch, Func<Node, Argument, string?>? value = null)
    {
        var ids = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        foreach (var item in SketchInput.Of(sketch, value).Input?.Items ?? [])
        {
            ids[item.Id] = item.Node; // two of one name (which Kerf refuses) the later, as the text's reading had it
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
        var oldNames = Names(sketch);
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
                if (line.Kind == ModelEdges.Kind)
                {
                    // Its edge is its node's selector, which the text doesn't carry: the model edge there is is kept whole,
                    // with what it remembers; one the sketch hasn't got can't be made from words alone.
                    if (old is null)
                    {
                        return (null, $"Line {line.Number}: {NoModelEdgeInText(name)}");
                    }

                    node = old;
                }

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
        // The geometry by name, for the lines added to name. A sketch made some other way than the text (a file, a rename)
        // may have two of one name, or one called origin: refused, saying which, as nothing added could say which it meant.
        var geometry = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        if (SketchInput.Clash(nodes, Names(sketch)) is { } clash)
        {
            return (null, clash.Problem);
        }

        foreach (var (id, name) in Names(sketch))
        {
            if (name == Origin)
            {
                return (null, $"Something in the sketch is called {Origin}, which is the sketch's own origin, the point (0, 0) on its plane: rename it first.");
            }

            if (IsAxis(name))
            {
                return (null, $"Something in the sketch is called {name}, which is the sketch's own axis, a line through its origin: rename it first.");
            }

            if (!geometry.TryAdd(name, id))
            {
                return (null, $"Two of the sketch's points, lines, circles, arcs, ellipses or splines are called {name}: rename one first.");
            }
        }

        var read = new Reading([.. nodes], geometry, resolve, bare ?? NumberUnit.Millimetre);
        var added = new List<Node>();
        foreach (var line in drawing.Lines)
        {
            if (line.Kind == ModelEdges.Kind)
            {
                return (null, $"Line {line.Number}: {NoModelEdgeInText(line.Words[0])}");
            }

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

    // A model edge written in the text that the sketch hasn't got: the text can't say which edge, so it isn't guessed.
    private static string NoModelEdgeInText(string name) =>
        $"there's no model edge called {name} in the sketch. A model edge is made by picking the edge in sketch mode (Model edge, N), or by " +
        $"adding a {ModelEdges.Operation} node to the sketch with its edge as a selector (of=edges(@plate: …)); the text form keeps the model " +
        "edges a sketch has, by name, but can't make one.";

    private static string Refused(string where) =>
        $"{where}: this document isn't in millimetres, so a length needs its unit: write it, as {Core.Values.InWords.AsTyped("(40 mm, 0 mm)")} or 1.5 in.";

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
        if (Drawing.Named(kind))
        {
            name = words[0];
            words.RemoveAt(0);
            // A / or a bracket names a copy (row[2]/hole, C20), so no name of the maker's has one.
            if (name.Any(c => c is '/' or '[' or ']'))
            {
                return (null, Where($"\"{name}\" can't be a name: a / or a bracket names a pattern's copy or an offset's curve (row[2]/hole)."));
            }

            if (name == Origin)
            {
                return (null, Where($"{Origin} is the sketch's own origin, the point (0, 0) on its plane: give the {kind} another name, and hold it " +
                                    $"to the origin with coincident, as in: coincident c.center {Origin}."));
            }

            if (IsAxis(name))
            {
                return (null, Where($"{name} is the sketch's own axis, a line through its origin: give the {kind} another name, and hold it " +
                                    $"to the axis with a constraint, as in: angle {name} line1 = 30°."));
            }

            // Unique among everything in the sketch, ignoring case, as the graph's names are (C7): never beside a Circle1, or
            // a Number of the sketch called the same, so what refers to it by name can only mean one thing.
            if (read.Geometry.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) is { } same)
            {
                return (null, Where($"there's already a point, line, circle, arc, ellipse or spline called {same}."));
            }

            if (read.Earlier.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)) is { Name: { } other })
            {
                return (null, Where($"there's already something in the sketch called {other}."));
            }
        }
        else if (name is not null && read.Earlier.Any(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, Where($"there's already something in the sketch called {name}."));
        }

        if (Drawing.Derived.Contains(kind))
        {
            return ConvertDerived(line, read, Where);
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
                case "P+":
                {
                    // Every point written, in order: a spline's control points (Drawing has checked there are enough).
                    var list = new List<Value>();
                    while (w < words.Count && Drawing.Point(words[w]) is { } each)
                    {
                        list.Add(new VectorValue(each.X, each.Y, 0));
                        w++;
                    }

                    arguments.Add((parameter, new Literal(new ListValue(list.ToSchematiqList()))));
                    break;
                }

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
                case "S":
                    break; // a model edge's edge: kept from the node of its name (WithText), never read from the text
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
                    if (entity == Origin)
                    {
                        // The sketch's own origin (D11): an argument of its own, not a reference to any node.
                        if (part is not null)
                        {
                            return (null, Where($"{Origin} is a point, the sketch's own origin: it has no {part}. Write {Origin} alone."));
                        }

                        arguments.Add((parameter, SketchFrame.Origin));
                        break;
                    }

                    if (IsAxis(entity))
                    {
                        // One of the sketch's own axes (draft 37): a line, an argument of its own, as the origin is.
                        if (part is not null)
                        {
                            return (null, Where($"{entity} is the sketch's own axis, a line without end: it has no {part}. Write {entity} alone."));
                        }

                        arguments.Add((parameter, entity == XAxis ? SketchFrame.Horizontal : SketchFrame.Vertical));
                        break;
                    }

                    // A pattern's copy or an offset's curve (C20): a path into the node that makes it.
                    if (entity.Contains('/', StringComparison.Ordinal) || entity.Contains('[', StringComparison.Ordinal))
                    {
                        if (DerivedArgument(entity, part, read.Geometry) is not { } copy)
                        {
                            return (null, Where($"there's no pattern or offset called {entity.Split('/')[0].Split('[')[0]} above it, for {entity}."));
                        }

                        arguments.Add((parameter, copy));
                        break;
                    }

                    if (!read.Geometry.TryGetValue(entity, out var target))
                    {
                        return (null, Where($"there's no point, line, circle, arc, ellipse or spline called {entity} above it."));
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
                return (null, Where($"there's no number called {value} that the sketch can see: give a value ({Core.Values.InWords.AsTyped("40 mm")}), a dimension named before it, " +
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

    /// <summary>
    /// The sketch's snapshot written whole (D11, C20): every entity drawn where a solution put it (to the thousandth of a
    /// millimetre), so it solves to the same place next time, and every model edge's place stored as the same solution had
    /// it, so the two are of one moment: the sketch as it was last drawn, solved against the model as it then was. The one
    /// writer of either; a model edge the solution hasn't got (its edge gone, nothing held to it) stores nothing, rather
    /// than a place from another moment. <paramref name="ids"/> gives each of the solution's ids its node.
    /// </summary>
    public static Node WithPositions(Node sketch, SketchSolution solution, IReadOnlyDictionary<string, NodeId> ids)
    {
        var byNode = ids.ToDictionary(kv => kv.Value, kv => kv.Key);
        var entities = solution.Entities.ToDictionary(e => e.Id, StringComparer.Ordinal);
        SketchEntity? Of(NodeId node) => byNode.TryGetValue(node, out var id) ? entities.GetValueOrDefault(id) : null;
        var geometry = NodesOf(sketch).Where(n => IsGeometry(n) && !ModelEdges.Is(n)).ToList();
        // Points the solve put at one place (ends joined) are written as one: where any of them moved, all are written to the
        // same thousandth, so what was joined stays exactly joined and the drawing solves as the drag's preview showed (the
        // review: a corner's two ends, rounded each on its own, came apart and the faces changed when let go).
        var joined = Joined([.. geometry.SelectMany(n => Of(n.Id) is { } e ? PointsOf(n, e) : [])]);
        return sketch.WithBlocks(Block.Of(Nodes, [.. NodesOf(sketch).Select(n =>
            // A pattern in a line (draft 38): with a driven spacing, its step where the solve put it, signed along its way, so
            // the next solve starts there; with a spacing given, none.
            IsDerived(n) && KindOf(n.Operation) == PatternLine && n.Name is { } rule
                ? WithStep(n, n.Arguments.ContainsKey("spacing") ? null : SketchDerived.StepOf(solution, rule))
            : !IsGeometry(n) || !byNode.ContainsKey(n.Id) ? n
            // A model edge is where the model puts it: stored as it is now, so a later change to the model can be followed.
            : ModelEdges.Is(n) ? Stored(n, Of(n.Id))
            : Positioned(n, Of(n.Id), joined))]));
    }

    /// <summary>A line pattern with its stored step (draft 38) as given: one copy's step along its way, to the thousandth of
    /// a millimetre, kept as it was where that is the same; none, taken out.</summary>
    public static Node WithStep(Node pattern, double? step)
    {
        if (step is not { } length)
        {
            return pattern.Arguments.ContainsKey(StepArgument) ? pattern with { Arguments = pattern.Arguments.Remove(StepArgument) } : pattern;
        }

        return pattern.Arguments.GetValueOrDefault(StepArgument) is Literal { Value: NumberValue kept } && Math.Abs(kept.Number - length) <= 5e-4
            ? pattern : pattern.WithArgument(StepArgument, new Literal(new NumberValue(Math.Round(length, 3) + 0.0, Dimension.Length)));
    }

    // Each point of an entity, where the solve put it, and as its node holds it.
    private static IEnumerable<(Point2D At, VectorValue? Stored)> PointsOf(Node n, SketchEntity e)
    {
        VectorValue? At(string name) => n.Arguments.GetValueOrDefault(name) is Literal { Value: VectorValue v } ? v : null;
        switch (e)
        {
            case SketchPoint p:
                yield return (p.Position, At("at"));
                break;
            case SketchLine l:
                yield return (l.Start, At("start"));
                yield return (l.End, At("end"));
                break;
            case SketchCircle c:
                yield return (c.Center, At("center"));
                break;
            case SketchArc a:
                yield return (a.Center, At("center"));
                yield return (a.Start, At("start"));
                yield return (a.End, At("end"));
                break;
            case SketchEllipse o:
                yield return (o.Center, At("center"));
                yield return (o.MajorAxisEnd, At("major"));
                break;
            case SketchSpline sp:
                var was = n.Arguments.GetValueOrDefault("points") is Literal { Value: ListValue list } ? list.Items : null;
                for (var i = 0; i < sp.ControlPoints.Length; i++)
                {
                    yield return (sp.ControlPoints[i], was is not null && i < was.Count ? was[i] as VectorValue : null);
                }

                break;
        }
    }

    // Where each solved point is written when it moved: the points within a billionth of a millimetre of one another one
    // place, written to the thousandth from the first, where any of them moved; null where none did.
    private static Func<Point2D, Literal?> Joined(IReadOnlyList<(Point2D At, VectorValue? Stored)> points)
    {
        const double cell = 1e-6;
        static (long, long) Key(Point2D p) => ((long)Math.Floor(p.X / cell), (long)Math.Floor(p.Y / cell));
        var groups = new List<(Point2D First, bool Moved)>();
        var grid = new Dictionary<(long, long), List<int>>();
        int GroupOf(Point2D p, bool add)
        {
            var (kx, ky) = Key(p);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    foreach (var g in grid.GetValueOrDefault((kx + dx, ky + dy)) ?? [])
                    {
                        if (Math.Abs(groups[g].First.X - p.X) <= 1e-9 && Math.Abs(groups[g].First.Y - p.Y) <= 1e-9)
                        {
                            return g;
                        }
                    }
                }
            }

            if (!add)
            {
                return -1;
            }

            groups.Add((p, false));
            (grid.TryGetValue((kx, ky), out var list) ? list : grid[(kx, ky)] = []).Add(groups.Count - 1);
            return groups.Count - 1;
        }

        foreach (var (at, stored) in points)
        {
            var g = GroupOf(at, add: true);
            if (stored is not { } v || !Near(v, at))
            {
                groups[g] = groups[g] with { Moved = true };
            }
        }

        return p => GroupOf(p, add: false) is var g and >= 0 && groups[g].Moved ? Rounded(groups[g].First) : null;
    }

    // An entity's node with where a solve put it: each value the solve moved written to the thousandth of a millimetre (a
    // point joined to others as they are, Joined), and each it left where it is drawn (within a billionth) kept exactly as
    // written, so a drag rounds only what it changed: an imported drawing's curves, a hole's radius, a spline's other control
    // points stay as the file had them (Make editable, 23 November 2026, and its review).
    private static Node Positioned(Node n, SketchEntity? solved, Func<Point2D, Literal?> joined)
    {
        Literal P(string name, Point2D p) => joined(p) ?? (n.Arguments.GetValueOrDefault(name) is Literal { Value: VectorValue v } kept && Near(v, p) ? kept : Rounded(p));
        Literal L(string name, double x) => n.Arguments.GetValueOrDefault(name) is Literal { Value: NumberValue v } kept && Math.Abs(v.Number - x) <= 1e-9
            ? kept : new Literal(new NumberValue(Math.Round(x, 3), Dimension.Length));
        Literal Points(SketchSpline e)
        {
            var was = n.Arguments.GetValueOrDefault("points") is Literal { Value: ListValue list } && list.Items.Count == e.ControlPoints.Length ? list.Items : null;
            return SketchNodes.Points(e.ControlPoints.Select((p, i) => joined(p)?.Value ?? (was?[i] is VectorValue v && Near(v, p) ? v : (Value)Rounded(p).Value)));
        }

        // An arc's ends are written as any point is (to the thousandth where moved, as one with the ends joined to them),
        // and its centre, where anything of it moved, worked out from those ends and the radius the solve gave it, on the
        // side the solve put it, unrounded: so both ends lie on its circle exactly and it meets what it is joined to. Its
        // ends are what other curves share, so they are what must stay put; the centre is its own. A centre rounded on its
        // own left the ends off the circle (radii 5.5085 and 5.5087), the arc missed the joined line and the faces changed
        // when let go (the review's fourth round).
        Node Arc(SketchArc e)
        {
            var (start, end, centre) = (P("start", e.Start), P("end", e.End), P("center", e.Center));
            var stored = n.Arguments;
            if (ReferenceEquals(start, stored.GetValueOrDefault("start")) && ReferenceEquals(end, stored.GetValueOrDefault("end")) &&
                ReferenceEquals(centre, stored.GetValueOrDefault("center")))
            {
                return n;
            }

            var (a, b) = ((VectorValue)start.Value, (VectorValue)end.Value);
            var radius = Math.Sqrt(((e.Start.X - e.Center.X) * (e.Start.X - e.Center.X)) + ((e.Start.Y - e.Center.Y) * (e.Start.Y - e.Center.Y)));
            var (mx, my) = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var (dx, dy) = (b.X - a.X, b.Y - a.Y);
            var chord = Math.Sqrt((dx * dx) + (dy * dy));
            if (chord > 1e-12)
            {
                // Along the chord's normal, as far as the radius puts the centre, on the solved centre's side.
                var (nx, ny) = (-dy / chord, dx / chord);
                var away = Math.Sqrt(Math.Max(0, (radius * radius) - (chord * chord / 4)));
                var side = (((e.Center.X - mx) * nx) + ((e.Center.Y - my) * ny)) < 0 ? -1.0 : 1.0;
                centre = new Literal(new VectorValue(mx + (side * away * nx) + 0.0, my + (side * away * ny) + 0.0, 0));
            }

            return n.WithArgument("center", centre).WithArgument("start", start).WithArgument("end", end);
        }

        return solved switch
        {
            SketchPoint e => n.WithArgument("at", P("at", e.Position)),
            SketchLine e => n.WithArgument("start", P("start", e.Start)).WithArgument("end", P("end", e.End)),
            SketchCircle e => n.WithArgument("center", P("center", e.Center)).WithArgument("radius", L("radius", e.Radius)),
            SketchArc e => Arc(e),
            SketchEllipse e => n.WithArgument("center", P("center", e.Center)).WithArgument("major", P("major", e.MajorAxisEnd)).WithArgument("minor", L("minor", e.MinorRadius)),
            SketchSpline e => n.WithArgument("points", Points(e)),
            _ => n,
        };
    }

    private static bool Near(VectorValue v, Point2D p) => Math.Abs(v.X - p.X) <= 1e-9 && Math.Abs(v.Y - p.Y) <= 1e-9;

    private static Literal Rounded(Point2D p) => new(new VectorValue(Math.Round(p.X, 3) + 0.0, Math.Round(p.Y, 3) + 0.0, 0)); // + 0.0: never -0

    /// <summary>A sketch's Faces from (<see cref="SketchFaces"/>, draft 32): its argument's key, Every region where it has
    /// none.</summary>
    public const string FacesFrom = "faces", EveryRegion = "regions", ClosedPaths = "paths";

    /// <summary>Whether a sketch's faces are its closed curves' by the even-odd rule (Faces from: Every closed path).</summary>
    public static bool EveryClosedPath(Node sketch) =>
        sketch.Arguments.GetValueOrDefault(FacesFrom) is Literal { Value: ChoiceValue { Choice: ClosedPaths } };

    /// <summary>A spline's control points as its node holds them: a list of points.</summary>
    public static Literal Points(IEnumerable<Value> points) => new(new ListValue(points.ToSchematiqList()));

    // A model edge with where it is in a solution stored, in place of whatever it stored before; nothing, where the solution
    // hasn't got it.
    private static Node Stored(Node edge, SketchEntity? solved)
    {
        ModelEdges.Projection? now = solved switch
        {
            SketchLine e => new("line", [e.Start, e.End]),
            SketchCircle e => new("circle", [e.Center], e.Radius),
            SketchArc e => new("arc", [e.Center, e.Start, e.End], e.Radius),
            _ => null,
        };
        var cleared = edge with { Arguments = ModelEdges.StoredArguments.Aggregate(edge.Arguments, (a, name) => a.Remove(name)) };
        return now is null ? cleared : now.Arguments().Aggregate(cleared, (n, a) => n.WithArgument(a.Name, a.Value));
    }

    // A failed solve's words where it names a copy's hold (SketchDerived.Explained), as a node's error.
    private static ErrorValue Said(SketchDerived.Trouble trouble) => new(trouble.Code, trouble.Words + ".")
    {
        Where = [.. trouble.Geometry.Select(Explain.Sketch)], KerfCodes = [trouble.Code],
    };

    // ----- The solve, and each node's result

    /// <summary>A sketch worked out: its own result, and each of its geometry and constraint nodes'.</summary>
    public sealed record Solved(Value Result, IReadOnlyDictionary<NodeId, Value> Nodes)
    {
        /// <summary>
        /// For a sketch that owes its snapshot (<see cref="Sketching.Snapshot.Owes"/>) and solved against the model as it
        /// is: the snapshot this solve gives, written whole (<see cref="WithPositions"/>), every geometry where the solve put
        /// it and every model edge where the model puts it. What the graph that owes it is paid (D11, C20). Null otherwise.
        /// </summary>
        public Node? Snapshot { get; init; }
    }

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
                case Selector s:
                    // Its shape, and whatever its steps take (a group's place may be one of the sketch's numbers).
                    foreach (var inner in s.Arguments)
                    {
                        todo.Push(inner);
                    }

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
    /// name those values in Kerf's messages. The solver's input is read from the nodes (<see cref="SketchInput"/>), not
    /// through the text form.
    /// </summary>
    /// <param name="edges">Each model edge's edge seen on the sketch's plane (<see cref="ModelEdges.Project"/>), by its
    /// node: its projection's named values, or why it has none. That is the node's error, and the sketch's if anything in
    /// the sketch is held to it; if nothing is, it is a warning on the model edge and on the sketch, and stops nothing.</param>
    /// <param name="sizes">Each of its patterns' and offsets' sizes that names something (<see cref="Sizes"/>), worked out,
    /// by its node and parameter; an error there is that node's, and the sketch's.</param>
    public static Solved Evaluate(Node sketch, IReadOnlyDictionary<NodeId, Value> values, Func<NodeId, string?> nameOf,
        IReadOnlyDictionary<NodeId, Value>? edges = null, IReadOnlyDictionary<(NodeId Node, string Parameter), Value>? sizes = null)
    {
        var nodes = NodesOf(sketch);
        var all = nodes.Where(InSketchOnly).ToList();
        var parts = new Dictionary<NodeId, Value>();
        Solved Failed(NodeId at, ErrorValue error, string code, string? more = null)
        {
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == at ? error with { Cause = error.Cause ?? at } : ErrorValue.NotRun("the sketch's " + code, error, at);
            }

            return new Solved(error with { Message = $"{Opening(sketch, at)}: {error.Carrying.Message}{more}", Cause = error.IsNotRun ? error.Cause : null }, parts);
        }

        // Every dimension whose value failed is named, in the sketch's order, not only the first (a delete that took a
        // Number two dimensions used leaves both without a value): the first, then up to three more of those that failed
        // themselves (not those that only didn't run because something before them failed), then how many beyond.
        var order = nodes.Select((n, i) => (n.Id, i)).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().i);
        var bad = values.Where(v => v.Value is ErrorValue).Select(v => (Id: v.Key, Failure: (ErrorValue)v.Value))
                        .OrderBy(v => order.GetValueOrDefault(v.Id, int.MaxValue)).ThenBy(v => v.Id.Value, StringComparer.Ordinal).ToList();
        if (bad.Count > 0)
        {
            var others = bad.Skip(1).Where(b => !b.Failure.IsNotRun).ToList();
            var more = string.Concat(others.Take(MoreNamed).Select(o => $" {Opening(sketch, o.Id)}: {o.Failure.Carrying.Message}")) +
                       (others.Count > MoreNamed ? $" And {others.Count - MoreNamed} more of its dimensions can't be worked out." : "");
            return Failed(bad[0].Id, bad[0].Failure, "dimensions", more.Length == 0 ? null : more);
        }

        // What a model edge says travels with the sketch, and with what is made from it (C24: said once, at the model edge,
        // with what carries it under it): a changed selection, a pick by number, ends that changed places, an edge the
        // model can't give that nothing is held to. Never quietly dropped, whatever becomes of the solve.
        edges ??= new Dictionary<NodeId, Value>();
        var carried = new List<Notice>();
        IReadOnlyList<Notice> Raised(Node edge, IEnumerable<Notice> notices)
        {
            var own = notices.Select(w => w with { RaisedAt = w.RaisedAt ?? edge.Id }).ToList();
            carried.AddRange(own.Select(w => w.After(edge.Name ?? Unnamed(edge))));
            return own;
        }

        Value Carrying(Value value) =>
            carried.Count == 0 ? value : value with { Warnings = [.. carried, .. value.Warnings.Where(w => !carried.Contains(w))] };

        // A model edge whose edge has gone, or can't be held by a sketch: if anything is held to it, its error and the
        // sketch's, naming what (never a sketch solved as if the edge were somewhere else, or not there); if nothing is, a
        // warning on it, and the sketch solves without it (one hole's rim gone from a face clicked whole stops nothing).
        foreach (var edge in nodes.Where(ModelEdges.Is))
        {
            var given = edges.GetValueOrDefault(edge.Id);
            if (ModelEdges.Projection.From(given) is not null)
            {
                continue;
            }

            var held = HeldBy(nodes, edge);
            if (given is GroupValue said && held.Count == 0)
            {
                // Already said as a warning, where it was worked out before (the view's, given the results): kept as it is.
                parts[edge.Id] = said with { Warnings = Raised(edge, said.Warnings) };
                continue;
            }

            var error = given as ErrorValue ?? new ErrorValue("swarf.internal", "Where its edge is wasn't worked out.");
            if (held.Count > 0)
            {
                return Failed(edge.Id, error, "model edges", $" {Listed(held)} {(held.Count == 1 ? "is" : "are")} held to it.");
            }

            // The model edge's own error (Swarf's words, ModelEdges.Project's or the selector's; Kerf's are its detail),
            // said as a warning, with why it stops nothing.
            var told = error with { Message = $"{error.Carrying.Message} Nothing in the sketch is held to it, so the sketch is worked out without it." };
            var (words, tryThis) = told.Carrying;
            parts[edge.Id] = new GroupValue(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal))
            {
                Warnings = Raised(edge, [new Notice(told.Code, words) { Try = tryThis, Where = told.Where, Detail = told.CarryingDetail }]),
            };
        }

        // A pattern's or an offset's size that couldn't be worked out is its error, and the sketch's, as a dimension's value's is.
        if (sizes?.Where(v => v.Value is ErrorValue).OrderBy(v => order.GetValueOrDefault(v.Key.Node, int.MaxValue)).FirstOrDefault() is { Value: ErrorValue failedSize } size)
        {
            return Failed(size.Key.Node, failedSize with { Message = $"Its {size.Key.Parameter} can't be worked out: {failedSize.Carrying.Message}" }, "sizes");
        }

        var (key, dimensions) = Keys(nodes, values, nameOf, sizes);
        var (input, problem, at) = SketchInput.Of(sketch, key, edges.GetValueOrDefault);
        if (input is null)
        {
            return Failed(at!.Value, new ErrorValue("swarf.drawing", problem!), "drawing");
        }

        // A model edge is where the model puts its edge, whatever becomes of the solve: so sketch mode can draw it, and
        // snap to it, while nothing else is drawn or the drawing can't be built. With what its selector says, and whether
        // its ends could be told apart by where they were (ModelEdges.Project).
        foreach (var item in input.Items.Where(i => i.Kind == ModelEdges.Kind))
        {
            var edge = nodes.First(n => n.Id == item.Node);
            var said = Raised(edge, [.. edges[item.Node].Warnings.Distinct()]);
            parts[item.Node] = said.Count > 0 ? edges[item.Node] with { Warnings = said } : edges[item.Node] with { Warnings = [] };
        }

        if (input.Items.All(i => i.Kind == ModelEdges.Kind))
        {
            // Nothing drawn yet (D11): a value, saying nothing of its own. Model edges alone draw nothing of the maker's:
            // they are what the drawing will be held to.
            return new Solved(Carrying(ConstrainedSketches.Empty), parts);
        }

        var outcome = ConstrainedSketches.Solve(input, dimensions, EveryClosedPath(sketch));
        if (outcome.Solution is not { } solution)
        {
            // Not built: the node it names is the one at fault, its message without the sketch's words around it; the
            // sketch's error names it.
            var refused = outcome.Refused;
            foreach (var node in all.Where(n => !ModelEdges.Is(n) || n.Id == refused?.At))
            {
                parts[node.Id] = node.Id == refused?.At
                    ? new ErrorValue(refused.Code ?? "swarf.drawing", (refused.Words is null ? refused.Problem : $"{refused.Words}): {refused.Problem}").TrimStart(' ', ':', '(').Trim())
                    {
                        Cause = refused.At, Detail = (outcome.Result as ErrorValue)?.CarryingDetail,
                    }
                    : ErrorValue.NotRun("the sketch's drawing", null, refused?.At ?? sketch.Id);
            }

            return new Solved(Carrying(outcome.Result is ErrorValue failure && refused is not null
                ? failure with { Message = refused.Words is null ? $"{Opening(sketch, refused.At)}: {failure.Carrying.Message}" : $"{Opening(sketch, refused.At)} ({refused.Words}): {failure.Carrying.Message}" }
                : outcome.Result), parts);
        }

        var errors = solution.Diagnostics.Where(i => i.Severity == Severity.Error).ToList();
        var warnings = solution.Diagnostics.Where(i => i.Severity == Severity.Warning).ToList();
        // A failed solve's error names only the constraints still unmet; the fewest that may not hold together are Kerf's
        // warning beside it (Kerf 0.10.0, sketching.suspected-conflict). Each of those has the failure as its error too,
        // naming those fewest alone, so its error names only what it is suspected with.
        var suspected = solution.Diagnostics.FirstOrDefault(i => i.Code == SketchingDiagnostics.SuspectedConflict);
        var free = outcome.Failed ? [] : solution.FreeEntities.ToDictionary(f => f.Id, f => f.Coordinates, StringComparer.Ordinal);
        Dictionary<string, SketchEntity>? solved = null;
        var named = new Dictionary<string, Value>(StringComparer.Ordinal);
        // Where the failure names what holds a pattern's or an offset's copies (request 36), Swarf's words, on every node
        // they name, the pattern or offset among them.
        var copies = outcome.Failed ? SketchDerived.Explained(solution) : null;
        foreach (var item in input.Items)
        {
            if (copies is not null && copies.Geometry.Contains(item.Id))
            {
                // Kerf's words kept as the detail (D17): the error that names this node, else the solve's first.
                parts[item.Node] = Said(copies) with { Cause = item.Node, Detail = (errors.FirstOrDefault(x => x.Ids.Contains(item.Id)) ?? errors.FirstOrDefault())?.Message };
                continue;
            }

            var error = errors.FirstOrDefault(x => x.Ids.Contains(item.Id)) ?? (suspected is { } s && s.Ids.Contains(item.Id) ? errors.FirstOrDefault()?.WithIds(s.Ids) : null);
            if (item.Kind == ModelEdges.Kind)
            {
                // A model edge is where the model puts it whatever the solve did: what conflicts with it is the maker's
                // geometry or constraints, whose errors name it. Its result, and what it says, were given above.
                if (nodes.First(n => n.Id == item.Node).Name is { } edgeName)
                {
                    named[edgeName] = parts[item.Node];
                }

                continue;
            }

            if (outcome.Failed)
            {
                parts[item.Node] = error is not null ? ConstrainedSketches.ErrorOf(error) with { Cause = item.Node } : ErrorValue.NotRun("the sketch's solve", null, sketch.Id);
                continue;
            }

            Value value = item.Kind switch
            {
                _ when Drawing.Drawn.Contains(item.Kind) => Entity(solution.Entity(item.Id), free.TryGetValue(item.Id, out var loose) ? loose : null, item.Id),
                // A pattern's copies, or an offset's curves, as the solve holds them (C20).
                _ when item.IsDerived => DerivedValue(item, input.Items, solved ??= solution.Entities.ToDictionary(e => e.Id, StringComparer.Ordinal)),
                _ when Drawing.Dimensions.Contains(item.Kind) => new NumberValue(solution.Measure(item.Id) is var measure ? measure.Distance ?? measure.Angle!.Value.Degrees : 0, item.Kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length),
                _ => new BooleanValue(true),
            };
            var said = warnings.Where(x => x.Ids.Contains(item.Id)).Select(ConstrainedSketches.NoticeOf).ToList();
            parts[item.Node] = said.Count > 0 ? value with { Warnings = Explain.Notices(Flow.Sketch, "Sketch", null, said) } : value;
            if (nodes.First(n => n.Id == item.Node).Name is { } name)
            {
                named[name] = parts[item.Node];
            }
        }

        // A point's name with nowhere to go: its node's error as well as the sketch's, whose other nodes are as they were solved.
        if (outcome.Refused is { } nowhere && outcome.Result is ErrorValue unplaced)
        {
            parts[nowhere.At] = unplaced with { Cause = nowhere.At, Warnings = [] };
            return new Solved(Carrying(unplaced with { Message = $"{Opening(sketch, nowhere.At)}: {unplaced.Carrying.Message}" }), parts);
        }

        var result = Carrying(outcome.Result is SketchValue sketched ? sketched with { Parts = named } : outcome.Result);
        if (Snapshot.Owes(sketch) && !outcome.Failed && result is SketchValue && input.Items.Any(i => i.Kind == ModelEdges.Kind))
        {
            // No place of its model edges is stored, so nothing was followed: this was one solve from the drawing, checked
            // against nothing. Said, so it is never quietly shown as surely right; and the snapshot it gives is reported, for
            // the graph that owes it to remember (the app's store, the assistants' tools, the kept files), after which a
            // change to the model is followed from this moment and this warning has gone.
            var ids = input.Items.ToDictionary(i => i.Id, i => i.Node, StringComparer.Ordinal);
            return new Solved(result with { Warnings = [.. result.Warnings, NotRemembered()] }, parts) { Snapshot = WithPositions(sketch, solution, ids) };
        }

        return new Solved(result, parts);
    }

    /// <summary>What a sketch says while its snapshot is owed (<see cref="Sketching.Snapshot.NotRemembered"/>).</summary>
    public static Notice NotRemembered() =>
        new(Sketching.Snapshot.NotRemembered,
            "Where its model edges were when it was drawn isn't remembered yet (it was written without that), so it was solved in one go against the model " +
            "as it is, and a change to the model can't be followed surely from here: what is held to a model edge could land on its other side.")
        {
            Try = "Work it out in Swarf, or with the assistants' tools: where its model edges are is then remembered with the drawing, and saved with the next " +
                  "save. Or open the sketch and draw, add or delete something, which stores it so.",
        };

    // The maker's geometry held to a model edge, by name, in the sketch's order: what a constraint or dimension that names
    // the edge (or one of its points) also names; the constraint itself where it names nothing else of the maker's.
    private static List<string> HeldBy(ISchematiqList<Node> nodes, Node edge)
    {
        static NodeId? Of(Argument a) => a switch
        {
            NodeReference r => r.Node,
            PathReference { Root: NodeReference p } => p.Node,
            _ => null,
        };

        var held = new List<string>();
        foreach (var constraint in nodes.Where(IsConstraint))
        {
            var named = constraint.Arguments.Values.Select(Of).OfType<NodeId>().ToList();
            if (!named.Contains(edge.Id))
            {
                continue;
            }

            var others = named.Where(id => id != edge.Id).Select(id => nodes.FirstOrDefault(n => n.Id == id)).OfType<Node>()
                              .Where(n => IsGeometry(n) && !ModelEdges.Is(n)).Select(n => n.Name ?? Unnamed(n)).ToList();
            held.AddRange(others.Count > 0 ? others : [Label(nodes, constraint)]);
        }

        return [.. held.Distinct(StringComparer.Ordinal)];
    }

    private static string Label(ISchematiqList<Node> nodes, Node constraint) => Called(nodes, constraint);

    /// <summary>
    /// What a maker calls one of a sketch's nodes, the one way it is said wherever it's said (the sketch's own problems,
    /// a question, what an edit changed, a missing input): by its name if it has one; an unnamed shape as the drawing
    /// writes it (<c>circle_…</c>); a dimension by what it measures ("the length of left", "the distance between
    /// bottom.start and top.end"); a constraint by what it holds ("the horizontal constraint on bottom"). Never by its
    /// place among the sketch's nodes.
    /// </summary>
    public static string Called(Node sketch, Node node) => Called(NodesOf(sketch), node);

    private static string Called(IEnumerable<Node> nodes, Node node)
    {
        if (node.Name is { } name)
        {
            return name;
        }

        if (IsGeometry(node))
        {
            return Unnamed(node);
        }

        var kind = KindOf(node.Operation) ?? "line";
        var what = Kinds.TryGetValue(kind, out var k) ? k.Display.ToLowerInvariant() : kind;
        string? Subject(Argument argument) => argument switch
        {
            NodeReference r => nodes.FirstOrDefault(n => n.Id == r.Node) is { } n ? n.Name ?? Unnamed(n) : null,
            PathReference { Root: NodeReference r, Steps: [NameStep step] } => nodes.FirstOrDefault(n => n.Id == r.Node) is { } n ? $"{n.Name ?? Unnamed(n)}.{step.Name}" : null,
            _ => null,
        };

        // In the order the operation takes them, never the order a dictionary keeps.
        var subjects = (Operations().FirstOrDefault(o => o.Id == node.Operation)?.Parameters ?? [])
            .Where(p => p.Kind == ValueKind.Any && node.Arguments.ContainsKey(p.Name)).Select(p => Subject(node.Arguments[p.Name])).OfType<string>().ToList();
        var on = subjects.Count switch
        {
            0 => "",
            1 => subjects[0],
            _ => $"{string.Join(", ", subjects.Take(subjects.Count - 1))} and {subjects[^1]}",
        };
        if (Drawing.Dimensions.Contains(kind))
        {
            return on.Length == 0 ? $"the {what} dimension" : $"the {what} {(subjects.Count > 1 ? "between" : "of")} {on}";
        }

        return on.Length == 0 ? $"the {what} constraint" : $"the {what} constraint on {on}";
    }

    private static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? Capital(names[0]) : $"{Capital(string.Join(", ", names.Take(names.Count - 1)))} and {names[^1]}";

    // How many more a sketch's problem names after the first, where several of its dimensions have no value; beyond them,
    // it says how many.
    private const int MoreNamed = 3;

    /// <summary>
    /// What a sketch says where dimensions' values are missing (each's source was deleted, or couldn't come with a paste):
    /// one by what it measures, as the question before the delete said it; several, each named, the first four and then how
    /// many more, and what went. Null for none.
    /// </summary>
    internal static string? MissingValues(IEnumerable<Node> sketch, IReadOnlyList<Node> dimensions)
    {
        var gone = dimensions.Select(d => (Called: d.Name ?? Called(sketch, d), Missing: (Missing)d.Arguments["value"])).ToList();
        if (gone.Count == 0)
        {
            return null;
        }

        string Undo(IEnumerable<Missing> missing) => missing.All(m => m.Gone == Missing.WasDeleted) ? "the delete" : missing.All(m => m.Gone != Missing.WasDeleted) ? "the paste" : "the delete and the paste";
        if (gone.Count == 1)
        {
            var (called, missing) = gone[0];
            return $"{Capital(called)}'s value is missing: {missing.Deleted} {missing.Gone}. Give it a value, or undo {Undo([missing])}.";
        }

        var named = gone.Take(MoreNamed + 1).ToList();
        var causes = gone.Select(g => $"{g.Missing.Deleted} {g.Missing.Gone}").Distinct(StringComparer.Ordinal).ToList();
        // One cause said once ("width was deleted"); several, each beside the dimension it took the value of.
        var list = causes.Count == 1 ? named.Select(g => g.Called).ToList() : named.Select(g => $"{g.Called} ({g.Missing.Deleted} {g.Missing.Gone})").ToList();
        var listed = gone.Count > named.Count
            ? $"{string.Join(", ", list)} and {gone.Count - named.Count} more"
            : $"{string.Join(", ", list.Take(list.Count - 1))} and {list[^1]}";
        return $"{gone.Count} dimensions' values are missing: {listed}{(causes.Count == 1 ? $", as {causes[0]}" : "")}. Give each a value, or undo {Undo(gone.Select(g => g.Missing))}.";
    }

    private static string Capital(string text) => text.Length > 0 && text.StartsWith("the ", StringComparison.Ordinal) ? "T" + text[1..] : text;

    // The name each value from elsewhere goes to Kerf by, as a dimension is read, and the values by those names: one of
    // the sketch's own numbers or dimensions by its name (names are unique in a sketch); anything else named for what it
    // is, made unique among the sketch's names and the other values'. Named in the nodes' order, as they're read.
    private static (Func<Node, Argument, string?> Key, Dictionary<string, Value> Values) Keys(ISchematiqList<Node> nodes, IReadOnlyDictionary<NodeId, Value> values,
        Func<NodeId, string?> nameOf, IReadOnlyDictionary<(NodeId Node, string Parameter), Value>? sizes = null)
    {
        var used = new HashSet<string>(nodes.Select(n => n.Name).OfType<string>(), StringComparer.Ordinal);
        var keys = new Dictionary<(NodeId, string), string>();
        var dimensions = new Dictionary<string, Value>(StringComparer.Ordinal);
        string? Key(Node constraint, Argument argument)
        {
            // A dimension's value; or one of a pattern's or an offset's sizes (C20), found by the argument it is.
            var parameter = values.ContainsKey(constraint.Id) ? "value" : constraint.Arguments.FirstOrDefault(a => ReferenceEquals(a.Value, argument) || a.Value.Equals(argument)).Key;
            if (!values.TryGetValue(constraint.Id, out var given) && (parameter is null || sizes?.TryGetValue((constraint.Id, parameter), out given) != true))
            {
                return null;
            }

            if (!keys.TryGetValue((constraint.Id, parameter!), out var key))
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

                keys[(constraint.Id, parameter!)] = key;
                dimensions[key] = given!;
            }

            return keys[(constraint.Id, parameter!)];
        }

        return (Key, dimensions);
    }

    // A node as a message about it begins: what it's called, with a capital where that's the sketch's words for it ("The
    // length of left"), never where it's the node's own name, which keeps its case ("the bottom" stays as it was named).
    private static string Opening(Node sketch, NodeId? id) =>
        NodesOf(sketch).FirstOrDefault(n => n.Id == id) is { Name: { } own } ? own : Capital(Label(sketch, id));

    private static string Label(Node sketch, NodeId? id) =>
        NodesOf(sketch).FirstOrDefault(n => n.Id == id) is { } node
            ? Called(sketch, node)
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
            SketchArc a => [("center", P(a.Center)), ("start", P(a.Start)), ("end", P(a.End)), ("radius", L(a.Radius)), ("angle", new NumberValue(a.SweepAngle.Degrees, Dimension.Angle))],
            // Its points by Kerf's names, its radii, and which way its major axis points (from the sketch's X, counter-clockwise).
            SketchEllipse e => [("center", P(e.Center)), ("major", P(e.MajorAxisEnd)), ("major_radius", L(e.MajorRadius)), ("minor_radius", L(e.MinorRadius)),
                                ("angle", new NumberValue(Math.Atan2(e.MajorAxisEnd.Y - e.Center.Y, e.MajorAxisEnd.X - e.Center.X) * 180 / Math.PI, Dimension.Angle))],
            // Each control point by Kerf's name for it: start, p1, …, end.
            SketchSpline s => [.. s.ControlPoints.Select((q, i) => (SketchGeometry.ControlPoint(i, s.ControlPoints.Length), P(q)))],
            _ => [],
        };
        if (free is { Count: > 0 })
        {
            values = [.. values, ("free", new TextValue(string.Join(", ", free.Select(c => c.StartsWith(id + ".", StringComparison.Ordinal) ? c[(id.Length + 1)..] : c))))];
        }

        return new GroupValue(values.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, v) => d.SetItem(v.Item1, v.Item2)));
    }
}
