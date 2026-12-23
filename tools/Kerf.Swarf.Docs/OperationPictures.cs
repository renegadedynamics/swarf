using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Docs;

/// <summary>
/// A picture for each operation that makes a shape: a new node of it with its defaults, as the palette adds one, after a
/// 30 × 20 × 10 box, a rectangle or a line where it works on the node before it. Drawn by Kerf's own renderer in Swarf's
/// colours (the assistants' pictures), so no window or GPU is needed and every build draws the same.
/// </summary>
public static class OperationPictures
{
    /// <summary>What a new node starts from, for an operation with a lead: an input given the node before it.</summary>
    private static string? Base(Operation op) => op.Parameters.FirstOrDefault(p => p.Lead)?.Kind switch
    {
        ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
        ValueKind.Sketch => "sketch.drawn",
        ValueKind.Curve => "curve.helix",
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
        s = Commands.AddNode(s, registry, Core.Operations.Flow.Sketch);
        var id = Last(s);
        var sketch = Core.Sketching.SketchNodes.WithText(s.Graph[id].WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)), drawing).Sketch!;
        return s with { Graph = s.Graph.Replace(sketch) };
    }

    /// <summary>
    /// Examples for operations whose defaults alone make nothing worth seeing: a Boolean needs a target and a tool, a
    /// draft the sides of a solid, a revolution a sketch beside its axis, a sweep a path. Each ends with the operation's
    /// node. A recipe is written to work: one that ends in an error stops the guide's build, saying why, where it
    /// once left its operation's page without a picture and without a word.
    /// </summary>
    private static readonly Dictionary<string, Func<Registry, AppState>> Recipes = new(StringComparer.Ordinal)
    {
        ["op.join"] = r => Boolean(r, "op.join"),
        ["op.cut"] = r => Boolean(r, "op.cut"),
        ["op.intersect"] = r => Boolean(r, "op.intersect"),
        ["op.draft"] = r =>
        {
            var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            var box = Last(s);
            var sides = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z)[1]"), new NodeReference(box));
            return Add(s, r, "op.draft", ("faces", sides), ("angle", new Literal(new NumberValue(10, Dimension.Angle))));
        },
        ["op.revolve"] = r =>
        {
            // A 6 × 20 rectangle drawn on XZ beside its own vertical, Z, x from 12 to 18: the new Revolve turns it about
            // that, its default (D10), three quarters of a turn. (It was drawn centred, moved and placed, with Z given: a
            // sketch's plane now moves with it, so the moved rectangle would straddle its own vertical.)
            var s = Sketch(AppState.Empty, r, """
                line bottom (12, -10) (18, -10)
                line right (18, -10) (18, 10)
                line top (18, 10) (12, 10)
                line left (12, 10) (12, -10)
                coincident bottom.end right.start
                coincident right.end top.start
                coincident top.end left.start
                coincident left.end bottom.start
                """);
            s = Commands.SetArgument(s, Last(s), "plane", new Literal(PlaneValue.Named("XZ")!), r);
            return Add(s, r, "op.revolve", ("angle", new Literal(new NumberValue(270, Dimension.Angle))));
        },
        ["op.hole"] = r =>
        {
            var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            var box = Last(s);
            s = Sketch(s, r, "point a (-8, 0)\npoint b (8, 0)\nfix a\nfix b");
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), new NodeReference(box));
            s = Add(s, r, "sketch.place", ("plane", top));
            return Add(s, r, "op.hole", ("kind", new Literal(new ChoiceValue("counterbored"))), ("size", new Literal(new ChoiceValue("M5"))));
        },
        ["op.sweep"] = r =>
        {
            var s = Sketch(AppState.Empty, r, Core.Sketching.Starters.Circle(3));
            var circle = Last(s);
            s = Add(s, r, "curve.helix", ("pitch", Mm(6)), ("height", Mm(24)), ("diameter", Mm(20)));
            return Add(s, r, "op.sweep", ("sketch", new NodeReference(circle)), ("up", new Literal(Core.Values.AxisValue.Named("Z")!)));
        },
    };

    // The body, then the tool, then the Boolean, as a maker builds them: the new node takes the node before as its tool
    // and the solid before that as its target (D2 of docs/format-4.md, rule 2), so the picture is of a new node as it
    // is added, with nothing set by hand. (It set "shape", a parameter renamed target, and so had no picture.)
    private static AppState Boolean(Registry r, string op)
    {
        var s = Add(AppState.Empty, r, "part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        // Centred, so it goes through the box, which stands on the XY plane (D13).
        s = Add(s, r, "part.cylinder", ("diameter", Mm(14)), ("height", Mm(20)), ("align", new Literal(new ChoiceValue("centre"))));
        return Add(s, r, op);
    }

    /// <summary>What a recipe's picture shows, where the page's usual words ("as a new node makes it with its defaults")
    /// wouldn't be true of it; null where they are.</summary>
    public static string? Caption(string id) => id switch
    {
        "op.revolve" => "Revolve, as a new node makes it after a rectangle drawn on XZ beside its own vertical, turning about that, its default, " +
                        "with its Angle set to 270°",
        _ => null,
    };

    /// <summary>The operations that have a page, by category. What expressions are made of isn't a node of its own: the guide
    /// explains expressions in a page of their own.</summary>
    public static List<IGrouping<string, Operation>> Listed(Registry registry) => registry.Offered.GroupBy(op => op.Category).ToList();

    /// <summary>The operations that have a recipe.</summary>
    public static IReadOnlyCollection<string> RecipeIds => Recipes.Keys;

    /// <summary>The picture of each operation that has one, as a PNG, by the operation's id.</summary>
    public static async Task<IReadOnlyDictionary<string, byte[]>> Draw(Registry registry)
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var op in registry.Offered)
        {
            if (await Draw(registry, op).ConfigureAwait(false) is { } picture)
            {
                pictures[op.Id] = picture;
            }
        }

        return pictures;
    }

    /// <summary>The picture of one operation, or null if it has none: it makes no shape, or a new node of it alone makes
    /// an error (it needs a list, say). A recipe that fails is a fault in the recipe, and throws.</summary>
    public static async Task<byte[]?> Draw(Registry registry, Operation op)
    {
        if (!op.Makes.Any(kind => kind is ValueKind.Part or ValueKind.Sketch or ValueKind.Faces or ValueKind.Edges) || Base(op) == "unsupported")
        {
            return null;
        }

        var s = AppState.Empty;
        if (Recipes.TryGetValue(op.Id, out var recipe))
        {
            s = recipe(registry);
        }
        else if (Base(op) is { } first)
        {
            // A sketch to work on holds a rectangle: a new one starts empty (D11 of docs/format-4.md).
            s = first == Core.Operations.Flow.Sketch ? Sketch(s, registry, Core.Sketching.Drawing.Rectangle) : Commands.AddNode(s, registry, first);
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
            return null; // an operation the palette can't add on its own (a function's, say)
        }

        var results = await new Evaluator(registry).Evaluate(s.Graph).ConfigureAwait(false);
        var result = results[s.Graph.Nodes[^1].Id];
        Kerf.Modeling.ModelShape? shape = result switch
        {
            PartValue p => p.Part,
            SketchValue k => k.Sketch,
            _ => null, // an error with its defaults (it needs a target, a list): no picture rather than a wrong one
        };
        if (shape is null)
        {
            // A recipe exists to make its operation's picture: one that makes an error is wrong, and says so.
            return Recipes.ContainsKey(op.Id)
                ? throw new InvalidOperationException($"The picture's recipe for {op.Id} didn't make a shape: {result.Summary}")
                : null;
        }

        try
        {
            // A guide's picture is of a recipe Kerf can bound: one drawn by its edges' extent (C32) is a fault, said.
            var drawn = Pictures.Draw(shape, "iso", 720, 440);
            return drawn.Note is { } note ? throw new InvalidOperationException($"The picture of {op.Id}: {note}") : drawn.Png;
        }
        catch (Exception e) when (e is AssistException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"No picture for {op.Id}: {e.Message}");
            return null;
        }
    }
}
