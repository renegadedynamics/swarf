using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Docs;

/// <summary>
/// A picture for each operation that makes a shape: a new node of it with its defaults, as the palette adds one, after a
/// 30 × 20 × 10 box, a rectangle or a line where it works on the node above. Drawn by Kerf's own renderer in Swarf's
/// colours (the assistants' pictures), so no window or GPU is needed and every build draws the same.
/// </summary>
public static class OperationPictures
{
    /// <summary>What a new node starts from, for an operation whose first input is the node above.</summary>
    private static string? Base(Operation op) => op.Parameters.FirstOrDefault(p => p.TakesAbove)?.Kind switch
    {
        ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
        ValueKind.Sketch => "sketch.constrained",
        ValueKind.Outline => "outline.helix",
        null => null,
        _ => "unsupported",
    };

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeId Last(AppState s) => s.Graph.Nodes[^1].Id;

    private static AppState Add(AppState s, Registry registry, string op, params (string Name, Argument Value)[] arguments)
    {
        s = Commands.AddNode(s, registry, op);
        var id = Last(s);
        return arguments.Aggregate(s, (st, a) => Commands.SetArgument(st, id, a.Name, a.Value));
    }

    // A sketch holding a drawing (docs/sketch-nodes.md): a starter's, or one of its own.
    private static AppState Sketch(AppState s, Registry registry, string drawing)
    {
        s = Commands.AddNode(s, registry, Core.Operations.Flow.ConstrainedSketch);
        var id = Last(s);
        var sketch = Core.Sketching.SketchNodes.WithText(s.Graph[id].WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)), drawing).Sketch!;
        return s with { Graph = s.Graph.Replace(sketch) };
    }

    /// <summary>
    /// Examples for operations whose defaults alone make nothing worth seeing: a Boolean needs a tool, a draft the sides
    /// of a solid, a revolution a sketch beside its axis, a sweep a path. Each ends with the operation's node.
    /// </summary>
    private static readonly Dictionary<string, Func<Registry, AppState>> Recipes = new(StringComparer.Ordinal)
    {
        ["op.union"] = r => Boolean(r, "op.union"),
        ["op.cut"] = r => Boolean(r, "op.cut"),
        ["op.intersect"] = r => Boolean(r, "op.intersect"),
        ["sketch.union"] = r => SketchBoolean(r, "sketch.union"),
        ["sketch.cut"] = r => SketchBoolean(r, "sketch.cut"),
        ["sketch.intersect"] = r => SketchBoolean(r, "sketch.intersect"),
        ["op.draft"] = r =>
        {
            var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            var box = Last(s);
            var sides = Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z)[1]"), new NodeReference(box));
            return Add(s, r, "op.draft", ("faces", sides), ("angle", new Literal(new NumberValue(10, Dimension.Angle))));
        },
        ["op.revolve"] = r =>
        {
            var s = Sketch(AppState.Empty, r, Core.Sketching.Starters.Rectangle(6, 20));
            s = Add(s, r, "sketch.move", ("offset", new Literal(new VectorValue(15, 0, 0))));
            s = Add(s, r, "sketch.place", ("plane", new Literal(new ChoiceValue("xz"))));
            return Add(s, r, "op.revolve", ("angle", new Literal(new NumberValue(270, Dimension.Angle))));
        },
        ["op.hole"] = r =>
        {
            var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            var box = Last(s);
            s = Sketch(s, r, "point a (-8, 0)\npoint b (8, 0)\nfix a\nfix b");
            var top = Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), new NodeReference(box));
            s = Add(s, r, "sketch.on-face", ("face", top));
            return Add(s, r, "op.hole", ("kind", new Literal(new ChoiceValue("counterbored"))), ("size", new Literal(new ChoiceValue("m5"))));
        },
        ["op.sweep"] = r =>
        {
            var s = Sketch(AppState.Empty, r, Core.Sketching.Starters.Circle(3));
            var circle = Last(s);
            s = Add(s, r, "outline.helix", ("pitch", Mm(6)), ("height", Mm(24)), ("radius", Mm(10)));
            return Add(s, r, "op.sweep", ("sketch", new NodeReference(circle)), ("frenet", new Literal(new BooleanValue(true))));
        },
    };

    private static AppState Boolean(Registry r, string op)
    {
        var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var box = Last(s);
        s = Add(s, r, "part.cylinder", ("radius", Mm(7)), ("height", Mm(20)));
        var cylinder = Last(s);
        return Add(s, r, op, ("shape", new NodeReference(box)), ("tool", new NodeReference(cylinder)));
    }

    private static AppState SketchBoolean(Registry r, string op)
    {
        var s = Sketch(AppState.Empty, r, Core.Sketching.Starters.Rectangle(30, 20));
        var rectangle = Last(s);
        s = Sketch(s, r, Core.Sketching.Starters.Circle(18));
        var circle = Last(s);
        s = Add(s, r, "sketch.move", ("sketch", new NodeReference(circle)), ("offset", new Literal(new VectorValue(15, 10, 0))));
        var moved = Last(s);
        return Add(s, r, op, ("sketch", new NodeReference(rectangle)), ("tool", new NodeReference(moved)));
    }

    /// <summary>The picture of each operation that has one, as a PNG, by the operation's id.</summary>
    public static async Task<IReadOnlyDictionary<string, byte[]>> Draw(Registry registry)
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var op in registry.All)
        {
            if (op.Output is not (ValueKind.Part or ValueKind.Sketch or ValueKind.Faces or ValueKind.Edges) || Base(op) == "unsupported")
            {
                continue;
            }

            var s = AppState.Empty;
            if (Recipes.TryGetValue(op.Id, out var recipe))
            {
                s = recipe(registry);
            }
            else if (Base(op) is { } first)
            {
                s = Commands.AddNode(s, registry, first);
                if (first == "part.box")
                {
                    var box = s.Graph.Nodes[^1].Id;
                    s = Commands.SetArgument(s, box, "length", new Literal(new NumberValue(30, Dimension.Length)));
                    s = Commands.SetArgument(s, box, "width", new Literal(new NumberValue(20, Dimension.Length)));
                }
            }

            try
            {
                s = Recipes.ContainsKey(op.Id) ? s : Commands.AddNode(s, registry, op.Id);
            }
            catch (ArgumentException)
            {
                continue; // an operation the palette can't add on its own (a function's, say)
            }

            var results = await new Evaluator(registry).Evaluate(s.Graph).ConfigureAwait(false);
            Kerf.Modeling.ModelShape? shape = results[s.Graph.Nodes[^1].Id] switch
            {
                PartValue p => p.Part,
                SketchValue k => k.Sketch,
                _ => null, // an error with its defaults (it needs a target, a list): no picture rather than a wrong one
            };
            if (shape is null)
            {
                continue;
            }

            try
            {
                pictures[op.Id] = Pictures.Png(shape, "iso", 720, 440);
            }
            catch (Exception e) when (e is AssistException or InvalidOperationException or ArgumentException)
            {
                Console.Error.WriteLine($"No picture for {op.Id}: {e.Message}");
            }
        }

        return pictures;
    }
}
