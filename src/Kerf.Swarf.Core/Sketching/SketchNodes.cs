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
/// A sketch's drawing as nodes (docs/sketch-nodes.md, owner, 18 November 2026): its <c>geometry</c> block holds a node for
/// each point, line, circle and arc, its arguments where it was drawn; its <c>constraints</c> block a node for each
/// constraint and dimension, its arguments references to the geometry (<c>bottom</c>, <c>bottom.end</c>) and, for a
/// dimension, its value: typed, or a dimension node of the sketch's <c>dimensions</c> block. The sketch is solved as
/// one, through the drawing's text form (<see cref="Drawing"/>), which these nodes write and are read back from, so
/// the two never disagree; each node then gets its own result from the one solution.
/// </summary>
public static partial class SketchNodes
{
    public const string Dimensions = "dimensions", Geometry = "geometry", Constraints = "constraints";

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
        ["sweep"] = [("arc", "R")],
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
        ["sweep"] = ("Sweep", "How far round an arc goes."),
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

    /// <summary>Which of a sketch's blocks an operation goes in: its geometry, its constraints (dimensions too), or
    /// null for one that doesn't belong in a sketch.</summary>
    public static string? BlockFor(string operation) =>
        operation.StartsWith(GeometryPrefix, StringComparison.Ordinal) && InSketchOnly(operation) ? Geometry
        : InSketchOnly(operation) ? Constraints
        : null;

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
            var angle = kind is "angle" or "sweep";
            parameters.Add(new Parameter("value", "Value", ValueKind.Number)
            {
                Dimension = angle ? Dimension.Angle : Dimension.Length,
                Documentation = "What it should be: typed, or one of the sketch's dimension nodes. Without one it's driven: it measures.",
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
            Output = geometry ? ValueKind.Object : dimension ? ValueKind.Number : ValueKind.Boolean,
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

    /// <summary>The sketch's geometry and constraint nodes as its drawing's text: the geometry first, then the constraints,
    /// each in its block's order.</summary>
    public static Written Text(Node sketch)
    {
        var geometry = sketch.Block(Geometry)?.Nodes ?? SchematiqList.Empty<Node>();
        var constraints = sketch.Block(Constraints)?.Nodes ?? SchematiqList.Empty<Node>();
        var dimensions = sketch.Block(Dimensions)?.Nodes ?? SchematiqList.Empty<Node>();
        var names = geometry.ToDictionary(n => n.Id, n => n.Name ?? Unnamed(n));
        var text = new StringBuilder();
        var lines = new List<NodeId>();
        foreach (var node in geometry.Concat(constraints))
        {
            var (line, problem) = Line(node, names, dimensions);
            if (problem is not null)
            {
                return new Written("", [], problem, node.Id);
            }

            text.Append(line).Append('\n');
            lines.Add(node.Id);
        }

        return new Written(text.ToString().TrimEnd('\n'), lines);
    }

    // An unnamed entity, which the text needs a name for: what a new one would be called, made unique by its id.
    private static string Unnamed(Node node) => $"{KindOf(node.Operation)}_{node.Id.Value}";

    private static (string? Line, string? Problem) Line(Node node, IReadOnlyDictionary<NodeId, string> names, IEnumerable<Node> dimensions)
    {
        if (KindOf(node.Operation) is not { } kind || !Shapes.TryGetValue(kind, out var shape))
        {
            return (null, $"{node.Operation} doesn't belong in a sketch: only points, lines, circles, arcs, constraints and dimensions do.");
        }

        var words = new List<string> { kind };
        if (Drawing.Entities.Contains(kind))
        {
            words.Add(names[node.Id]);
        }

        foreach (var (name, slot) in shape)
        {
            var given = node.Arguments.GetValueOrDefault(name);
            switch (slot)
            {
                case "P":
                    if (given is not Literal { Value: VectorValue v })
                    {
                        return (null, $"{Title(name)} must be a point, written (x, y).");
                    }

                    words.Add(Point(v));
                    break;
                case "@P":
                    if (given is Literal { Value: VectorValue at })
                    {
                        words.Add("at");
                        words.Add(Point(at));
                    }

                    break;
                case "L":
                    if (given is not Literal { Value: NumberValue { Number: > 0 } r })
                    {
                        return (null, $"{Title(name)} must be a length, more than 0.");
                    }

                    words.Add(N(r.Number));
                    break;
                case "within":
                    if (given is Literal { Value: BooleanValue { Boolean: true } })
                    {
                        words.Add("within");
                    }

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

                    if (name == "about")
                    {
                        words.Add("about");
                    }

                    words.Add(written);
                    break;
            }
        }

        if (Drawing.Entities.Contains(kind) && node.Arguments.GetValueOrDefault("construction") is Literal { Value: BooleanValue { Boolean: true } })
        {
            words.Add("construction");
        }

        if (Drawing.Dimensions.Contains(kind))
        {
            if (node.Arguments.GetValueOrDefault("label") is Literal { Value: VectorValue label })
            {
                words.Add("label");
                words.Add(Point(label));
            }

            switch (node.Arguments.GetValueOrDefault("value"))
            {
                case null:
                    break;
                case Literal { Value: NumberValue n }:
                    words.Add("=");
                    words.Add(N(n.Number) + n.Dimension switch { Dimension.Length => " mm", Dimension.Angle => "°", _ => "" });
                    break;
                case NodeReference r when dimensions.FirstOrDefault(d => d.Id == r.Node) is { Name: { } dimension }:
                    words.Add("=");
                    words.Add(dimension);
                    break;
                default:
                    // Not yet a reference to a node outside the sketch: a dimension node takes it (width = inputs.width).
                    return (null, "A dimension's value is typed, or one of the sketch's named dimension nodes; for a value from outside the " +
                                  "sketch, add a dimension node that uses it.");
            }
        }

        return (string.Join(' ', words), null);
    }

    private static string? Reference(Argument? argument, IReadOnlyDictionary<NodeId, string> names) => argument switch
    {
        NodeReference r when names.TryGetValue(r.Node, out var name) => name,
        PathReference { Root: NodeReference r, Steps: [PropertyStep step] } when names.TryGetValue(r.Node, out var name) => $"{name}.{step.Name}",
        _ => null,
    };

    private static string Point(VectorValue v) => $"({N(v.X)}, {N(v.Y)})";

    private static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // ----- Text to nodes

    /// <summary>
    /// A sketch with its geometry and constraints read from the text form; or why the text can't be read, naming the line.
    /// Nodes already there are kept where the text still has them (geometry by name, a constraint by what it says), so
    /// an edit through the text changes only what it changes. A dimension's value naming a node refers to the sketch's
    /// dimension node of that name, which must be there.
    /// </summary>
    public static (Node? Sketch, string? Problem) WithText(Node sketch, string text)
    {
        var (drawing, unreadable) = Drawing.Read(text);
        if (drawing is null)
        {
            return (null, unreadable);
        }

        var oldGeometry = (sketch.Block(Geometry)?.Nodes ?? SchematiqList.Empty<Node>()).ToList();
        var oldConstraints = (sketch.Block(Constraints)?.Nodes ?? SchematiqList.Empty<Node>()).ToList();
        var dimensions = sketch.Block(Dimensions)?.Nodes ?? SchematiqList.Empty<Node>();
        var oldNames = oldGeometry.ToDictionary(n => n.Id, n => n.Name ?? Unnamed(n));
        var oldLines = new Dictionary<string, Queue<Node>>(StringComparer.Ordinal);
        foreach (var c in oldConstraints)
        {
            if (Line(c, oldNames, dimensions) is ({ } said, null))
            {
                (oldLines.TryGetValue(said, out var q) ? q : oldLines[said] = new Queue<Node>()).Enqueue(c);
            }
        }

        var byName = new Dictionary<string, NodeId>(StringComparer.Ordinal);
        var geometry = new List<Node>();
        var constraints = new List<Node>();
        foreach (var line in drawing.Lines)
        {
            string Where(string problem) => $"Line {line.Number}: {problem}";
            if (Drawing.Problem(line) is { } malformed)
            {
                return (null, Where(malformed));
            }

            var kind = line.Kind;
            var shape = Shapes[kind];
            var words = line.Words.ToList();
            var arguments = new List<(string, Argument)>();
            string? name = null;
            if (Drawing.Entities.Contains(kind))
            {
                name = words[0];
                words.RemoveAt(0);
                if (byName.ContainsKey(name))
                {
                    return (null, Where($"there's already a point, line, circle or arc called {name}."));
                }
            }

            var w = 0;
            foreach (var (parameter, slot) in shape)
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
                        if (Next() is not { } r || Drawing.Literal(r) is not { Dimension: Dimension.Length or Dimension.None, Number: > 0 } radius)
                        {
                            return (null, Where("a circle's radius is a length in millimetres, more than 0."));
                        }

                        arguments.Add((parameter, new Literal(new NumberValue(radius.Number, Dimension.Length))));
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

                        var (entity, point2) = reference.Split('.') is [var e, var pt] ? (e, pt) : (reference, null);
                        if (!byName.TryGetValue(entity, out var target))
                        {
                            return (null, Where($"there's no point, line, circle or arc called {entity} above it."));
                        }

                        arguments.Add((parameter, point2 is null
                            ? new NodeReference(target)
                            : new PathReference(new NodeReference(target), SchematiqList.Create<PathStep>(new PropertyStep(point2)))));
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
                if (Drawing.Literal(value) is { } number)
                {
                    arguments.Add(("value", new Literal(number)));
                }
                else if (dimensions.FirstOrDefault(d => string.Equals(d.Name, value, StringComparison.Ordinal)) is { } d)
                {
                    arguments.Add(("value", new NodeReference(d.Id)));
                }
                else
                {
                    return (null, Where($"there's no dimension node called {value} in the sketch."));
                }
            }

            var made = Node.Create(OperationOf(kind), 1, [.. arguments]);
            if (name is not null)
            {
                // Geometry by name: the node of that name, if there was one, keeps its id.
                var kept = oldGeometry.FirstOrDefault(n => (n.Name ?? Unnamed(n)) == name && n.Operation == made.Operation);
                made = (kept is not null ? made with { Id = kept.Id } : made).WithName(name.StartsWith(kind + "_", StringComparison.Ordinal) ? null : name);
                byName[name] = made.Id;
                geometry.Add(made);
            }
            else
            {
                constraints.Add(made);
            }
        }

        // A constraint saying what one already said keeps its id; written with the new geometry's names, as it was.
        var names = geometry.ToDictionary(n => n.Id, n => n.Name ?? Unnamed(n));
        for (var i = 0; i < constraints.Count; i++)
        {
            if (Line(constraints[i], names, dimensions) is ({ } said, null) && oldLines.TryGetValue(said, out var same) && same.TryDequeue(out var old))
            {
                constraints[i] = constraints[i] with { Id = old.Id, Name = old.Name };
            }
        }

        return (sketch.WithBlocks(
            Block.Of(Dimensions, [.. dimensions]),
            Block.Of(Geometry, [.. geometry]),
            Block.Of(Constraints, [.. constraints])), null);
    }

    /// <summary>A new sketch node with its drawing read from text, and these dimension nodes.</summary>
    public static Node Create(string text, params Node[] dimensions)
    {
        var empty = Node.Create(Flow.ConstrainedSketch, 1).WithBlocks(Block.Of(Dimensions, dimensions), Block.Of(Geometry), Block.Of(Constraints));
        return WithText(empty, text) is ({ } sketch, _) ? sketch : throw new ArgumentException(WithText(empty, text).Problem, nameof(text));
    }

    // ----- The solve, and each node's result

    /// <summary>A sketch worked out: its own result, and each of its geometry and constraint nodes'.</summary>
    public sealed record Solved(Value Result, IReadOnlyDictionary<NodeId, Value> Nodes);

    /// <summary>Works out a sketch from its nodes and its dimension nodes' values (by name).</summary>
    public static Solved Evaluate(Node sketch, IReadOnlyDictionary<string, Value> dimensions)
    {
        var written = Text(sketch);
        var parts = new Dictionary<NodeId, Value>();
        var all = (sketch.Block(Geometry)?.Nodes ?? SchematiqList.Empty<Node>()).Concat(sketch.Block(Constraints)?.Nodes ?? SchematiqList.Empty<Node>()).ToList();
        if (written.Problem is { } problem)
        {
            foreach (var node in all)
            {
                parts[node.Id] = node.Id == written.At ? new ErrorValue("swarf.drawing", problem) : ErrorValue.NotRun("the sketch's drawing");
            }

            return new Solved(new ErrorValue("swarf.drawing", $"{Label(sketch, written.At)}: {problem}"), parts);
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
                parts[node.Id] = node.Id == at ? new ErrorValue("swarf.drawing", LineNumber().Replace(message, "").TrimStart(' ', ':', '(').Trim())
                    : ErrorValue.NotRun("the sketch's drawing");
            }

            return new Solved(outcome.Result is ErrorValue failed ? new ErrorValue(failed.Code, Named(failed.Message)) { Warnings = failed.Warnings } : outcome.Result, parts);
        }

        var errors = solution.Issues.Where(i => i.Severity == Severity.Error).ToList();
        var warnings = solution.Issues.Where(i => i.Severity == Severity.Warning).ToList();
        for (var i = 0; i < drawing.Lines.Count; i++)
        {
            var line = drawing.Lines[i];
            var id = byLine[i];
            var kerf = Drawing.Entities.Contains(line.Kind) ? line.Words[0] : drawing.IdOf(line);
            var error = errors.FirstOrDefault(x => x.Ids.Contains(kerf));
            if (outcome.Failed)
            {
                parts[id] = error is not null ? new ErrorValue("sketching.conflicting", error.Message) : ErrorValue.NotRun("the sketch's solve");
                continue;
            }

            Value value = line.Kind switch
            {
                "point" or "line" or "circle" or "arc" => Entity(solution.Entity(kerf)),
                _ when Drawing.Dimensions.Contains(line.Kind) => new NumberValue(solution.Measure(kerf), line.Kind is "angle" or "sweep" ? Dimension.Angle : Dimension.Length),
                _ => new BooleanValue(true),
            };
            var said = warnings.Where(x => x.Ids.Contains(kerf)).Select(x => x.Message).ToList();
            parts[id] = said.Count > 0 ? value with { Warnings = [.. said] } : value;
        }

        return new Solved(outcome.Result is ErrorValue bad ? new ErrorValue(bad.Code, Named(bad.Message)) { Warnings = bad.Warnings } : outcome.Result, parts);
    }

    private static string Label(Node sketch, NodeId? id)
    {
        var nodes = (sketch.Block(Geometry)?.Nodes ?? SchematiqList.Empty<Node>()).Concat(sketch.Block(Constraints)?.Nodes ?? SchematiqList.Empty<Node>());
        return nodes.FirstOrDefault(n => n.Id == id) is { } node
            ? node.Name ?? $"the {Kinds[KindOf(node.Operation) ?? "line"].Display.ToLowerInvariant()} constraint"
            : "the sketch";
    }

    // A solved entity as a group of values: where it ended up, and how big.
    private static Value Entity(object? entity)
    {
        static Value P(Point2D p) => new VectorValue(p.X, p.Y, 0);
        static Value L(double x) => new NumberValue(x, Dimension.Length);
        (string, Value)[] values = entity switch
        {
            SketchPoint p => [("at", P(p.Position))],
            SketchLine l => [("start", P(l.Start)), ("end", P(l.End)), ("length", L(Math.Sqrt(Math.Pow(l.End.X - l.Start.X, 2) + Math.Pow(l.End.Y - l.Start.Y, 2))))],
            SketchCircle c => [("center", P(c.Center)), ("radius", L(c.Radius))],
            SketchArc a => [("center", P(a.Center)), ("start", P(a.Start)), ("end", P(a.End)), ("radius", L(a.Radius)), ("sweep", new NumberValue(a.SweepAngle, Dimension.Angle))],
            _ => [],
        };
        return new ObjectValue(values.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, v) => d.SetItem(v.Item1, v.Item2)));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"Line (\d+)")]
    private static partial System.Text.RegularExpressions.Regex LineNumberPattern();

    private static System.Text.RegularExpressions.Regex LineNumber() => LineNumberPattern();
}
