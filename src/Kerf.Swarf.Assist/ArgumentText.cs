using System.Globalization;
using System.Text.RegularExpressions;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>What an argument's text means: an argument to set, a node to refer to (named first if need be, C7), or the
/// parameter's default.</summary>
public sealed record Given(Argument? Argument, NodeId? Target = null, IReadOnlyList<PathStep>? Path = null)
{
    public static Given Default { get; } = new((Argument?)null);

    public bool IsDefault => Argument is null && Target is null;
}

/// <summary>
/// Arguments written as text, as the graph shows them, for the tools: <c>40 mm</c>, <c>40</c> (in the parameter's
/// unit), <c>90°</c>, <c>(10, 0, 5)</c>, <c>yes</c>, a choice by name or key (<c>Z</c>), <c>"text"</c>; <c>above</c>, a
/// shorthand for the node before the one the argument is for, read when it is given and stored as a reference to that
/// node (D1 of docs/format-4.md); <c>@plate</c> for a node by name or <c>@6.body.2</c> by place, with a path into a group or a list
/// (<c>@design.plate.length</c>, <c>@radii[1]</c>), and inside a group, <c>@parent.plate</c> or <c>@root.plate</c> for a
/// name the group's own hides (<see cref="Scopes"/>); <c>pass(@drilled)</c> for a loop's pass; <c>input(radius)</c> for a
/// function's input; <c>edges(.GroupBy(Axis.Z).Last())</c> or <c>faces(@block: .Where(GeomType.Plane))</c> for a
/// selector (of the node before unless a solid is named, stored as a reference to it); and <c>default</c> (or nothing)
/// for the parameter's default.
/// </summary>
public static partial class ArgumentText
{
    public const string Examples = "40 mm, 90°, inputs.length - 2 * wall, (10, 0, 5), yes, Z, \"text\", above, @plate, @design.plate.length, @parent.plate, pass(@loop), " +
                                   "input(radius), edges(.GroupBy(Axis.Z).Last()), default";

    /// <param name="from">The node the argument is for: a name is the nearest that node can see (C7, scoped names).</param>
    public static Given Parse(Graph graph, Parameter p, string text, NodeId? from = null)
    {
        var t = text.Trim();
        if (t.Length == 0 || t.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return Given.Default;
        }

        if (t.Equals("above", StringComparison.OrdinalIgnoreCase))
        {
            // A shorthand, not a kind of input: the node before now, by id. A node put between them later changes nothing.
            return new Given(null, Before(graph, from, $"{p.DisplayName}: above"));
        }

        // A number's expression (docs/expressions.md): anything but a plain number or a single @reference (which may be a
        // place, @3) is read as one, from the node it's for.
        var form = Call().Match(t) is { Success: true } m && m.Groups[1].Value.ToLowerInvariant() is "pass" or "input" or "edges" or "faces";
        var yesOrNo = t.ToLowerInvariant() is "yes" or "no" or "true" or "false" or "on" or "off";
        if ((p.Kind == ValueKind.Number && TryNumber(t, p) is null || p.Kind == ValueKind.Boolean && !yesOrNo) && !form &&
            !(t.StartsWith('@') && !t.Any(c => " +-−*×/÷(),<>=!≤≥≠".Contains(c))))
        {
            if (from is not { } at || graph.Find(at) is null)
            {
                throw new AssistException($"{p.DisplayName}: an expression is read from the node it's for, which isn't in the graph yet.");
            }

            var parsed = Expressions.Parse(graph, at, t, p.Kind == ValueKind.Number ? p.Dimension : null);
            return parsed.Argument is { } expression
                ? new Given(expression)
                : throw new AssistException($"{p.DisplayName} takes {(p.Kind == ValueKind.Boolean ? "yes, no" : Wanted(p))}, a name it can see (@width), or an expression of them " +
                                            $"(inputs.length - 2 * wall); not \"{t}\": {parsed.Problem} (at character {parsed.At + 1})");
        }

        if (t.StartsWith('@'))
        {
            return Reference(graph, t[1..], from);
        }

        if (Call().Match(t) is { Success: true } call)
        {
            var (what, inside) = (call.Groups[1].Value.ToLowerInvariant(), call.Groups[2].Value.Trim());
            switch (what)
            {
                case "pass":
                    var loop = Addresses.Find(graph, inside);
                    return graph[loop].Operation is Flow.Repeat or Flow.While or Flow.Until
                        ? new Given(new LoopVariable(loop))
                        : throw new AssistException($"pass({inside}): node {Addresses.Of(graph, loop)} isn't a loop (repeat, while or until).");
                case "input":
                    return new Given(new Input(inside));
                case "edges" or "faces":
                    return Selector(graph, what == "edges" ? SelectorOf.Edges : SelectorOf.Faces, inside, p, from);
            }
        }

        return p.Kind switch
        {
            ValueKind.Number => new Given(new Literal(Number(t, p))),
            ValueKind.Vector => new Given(new Literal(Vector(t, p))),
            ValueKind.Boolean => new Given(new Literal(Boolean(t, p))),
            ValueKind.Choice => new Given(new Literal(Choice(t, p))),
            ValueKind.Text => new Given(new Literal(new TextValue(Unquote(t)))),
            ValueKind.Any => new Given(new Literal(TryNumber(t, null) ?? (Value)new TextValue(Unquote(t)))),
            ValueKind.Edges or ValueKind.Faces => throw new AssistException(
                $"{p.DisplayName} takes a selector, as {(p.Kind == ValueKind.Edges ? "edges" : "faces")}(.GroupBy(Axis.Z).Last()), or a selector node, as @edges1; not \"{t}\"."),
            _ => throw new AssistException(
                $"{p.DisplayName} takes {Describe(p)} from another node: above, or @name (a node's name or place, such as @3); not \"{t}\"."),
        };
    }

    private static string Describe(Parameter p) => string.Join(" or ", p.AlsoAccepts.Prepend(p.Kind).Select(Parameter.Describe));

    // The node before the one an argument is for (Tree.Before): what "above" means, and what a selector selects from
    // when it names no solid.
    private static NodeId Before(Graph graph, NodeId? from, string what) =>
        from is { } at && graph.Find(at) is not null
            ? Tree.Before(graph, at) ?? throw new AssistException($"{what} means the node before this one, and there is none: it is the first. Name the node to use, as @plate.")
            : throw new AssistException($"{what} means the node before the one it is for, which isn't in the graph yet. Name the node to use, as @plate.");

    // ----- References: @name, @3, @6.body.2, @design.plate.length, @radii[1]

    private static Given Reference(Graph graph, string text, NodeId? from = null)
    {
        var segments = Segment().Matches(text).Select(m => m.Groups[1].Success ? (Name: m.Groups[1].Value, Index: (int?)null)
            : (Name: (string?)null, Index: int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).ToList();
        if (segments.Count > 0 && segments[0].Name is { } first && Scopes.Reserved(first))
        {
            return Outward(graph, text, from, segments);
        }

        // The longest start that is a node (by name, or by place, which has dots of its own); the rest is a path into it.
        for (var k = segments.Count; k >= 1; k--)
        {
            if (segments.Take(k).Any(s => s.Name is null))
            {
                continue;
            }

            NodeId node;
            try
            {
                // Not qualified: lid.body is the group lid, then its node body, a path a node outside can follow.
                node = Addresses.Find(graph, string.Join('.', segments.Take(k).Select(s => s.Name)), from, qualified: false);
            }
            catch (AssistException) when (k > 1)
            {
                continue;
            }

            var path = segments.Skip(k).Select(s => s.Name is { } n ? (PathStep)new NameStep(n) : new IndexStep(s.Index!.Value)).ToList();
            return new Given(null, node, path.Count > 0 ? path : null);
        }

        throw new AssistException($"@{text} isn't a node: give a node's name, or its place (3, 6.body.2, hole:1).");
    }

    // @parent.plate, @root.plate.length: the name looked up from one group out, or from the top, then any path into it.
    private static Given Outward(Graph graph, string text, NodeId? from, List<(string? Name, int? Index)> segments)
    {
        if (from is not { } at || graph.Find(at) is null)
        {
            throw new AssistException($"@{text}: parent and root reach out of a group from a node in it, and this argument isn't for a node in the graph yet.");
        }

        var words = segments.TakeWhile(s => s.Name is { } n && Scopes.Reserved(n)).Select(s => s.Name!).ToList();
        var (start, used, problem) = Scopes.Start(graph, at, words);
        if (problem is not null || start is not { } origin)
        {
            throw new AssistException($"@{text}: {problem}.");
        }

        if (used >= segments.Count || segments[used].Name is not { } name)
        {
            throw new AssistException($"@{text}: give a name after {string.Join('.', words)}, such as @{string.Join('.', words)}.plate.");
        }

        var node = Scopes.Nearest(graph, origin, name)
                   ?? throw new AssistException($"@{text}: there's no node called {name} that {string.Join('.', words)} can see.");
        var path = segments.Skip(used + 1).Select(s => s.Name is { } n ? (PathStep)new NameStep(n) : new IndexStep(s.Index!.Value)).ToList();
        return new Given(null, node, path.Count > 0 ? path : null);
    }

    // ----- Selectors: edges(.GroupBy(Axis.Z).Last()), faces(@block: .Where(GeomType.Plane)), edges() for all

    private static Given Selector(Graph graph, SelectorOf of, string inside, Parameter p, NodeId? from)
    {
        var wanted = of == SelectorOf.Edges ? ValueKind.Edges : ValueKind.Faces;
        if (p.Kind != wanted)
        {
            throw new AssistException($"{p.DisplayName} takes {Describe(p)}, not {of.ToString().ToLowerInvariant()}.");
        }

        Argument shape;
        var steps = inside;
        if (inside.StartsWith('@') && inside.IndexOf(':', StringComparison.Ordinal) is var colon and > 0)
        {
            var target = Reference(graph, inside[1..colon].Trim(), from);
            shape = new NodeReference(target.Target!.Value);
            steps = inside[(colon + 1)..].Trim();
        }
        else
        {
            shape = new NodeReference(Before(graph, from, $"{p.DisplayName}: a selector that names no solid"));
        }

        SelectorSteps parsed;
        try
        {
            parsed = SelectorSteps.Parse(steps);
        }
        catch (SelectorException e)
        {
            throw new AssistException($"These steps can't be read: {e.Message} Write them as Kerf does, such as .GroupBy(Axis.Z).Last().");
        }

        return new Given(Selectors.Inline(of, parsed, shape));
    }

    // ----- Values

    private static string Wanted(Parameter p) => p.Dimension switch
    {
        Dimension.Length => "a length, such as 40 mm",
        Dimension.Angle => "an angle, such as 90°",
        Dimension.None => "a plain number, such as 4",
        _ => "a number, such as 40 mm",
    };

    private static NumberValue Number(string text, Parameter p) =>
        TryNumber(text, p) ?? throw new AssistException(
            $"{p.DisplayName} takes {(p.Dimension switch { Dimension.Length => "a length, such as 40 mm", Dimension.Angle => "an angle, such as 90°", Dimension.None => "a plain number, such as 4", _ => "a number, such as 40 mm" })}; not \"{text}\".");

    private static NumberValue? TryNumber(string text, Parameter? p)
    {
        var m = NumberPattern().Match(text);
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x))
        {
            return null;
        }

        Dimension? unit = m.Groups[2].Value.ToLowerInvariant() switch
        {
            "mm" => Dimension.Length,
            "°" or "deg" or "degrees" => Dimension.Angle,
            _ => null,
        };
        if (p?.Dimension is { } wanted && unit is { } given && given != wanted)
        {
            throw new AssistException($"{p.DisplayName} takes {Parameter.Describe(wanted)}, not {Parameter.Describe(given)}: \"{text}\".");
        }

        return new NumberValue(x, unit ?? p?.Dimension ?? Dimension.None);
    }

    private static VectorValue Vector(string text, Parameter p)
    {
        var parts = text.Trim('(', ')', ' ').Split(',', StringSplitOptions.TrimEntries);
        var numbers = parts.Select(s => double.TryParse(s.Replace("mm", "", StringComparison.OrdinalIgnoreCase).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : (double?)null).ToList();
        if (numbers.Count is < 2 or > 3 || numbers.Any(n => n is null))
        {
            throw new AssistException($"{p.DisplayName} takes a point or vector in millimetres, such as (10, 0, 5), or (10, 0) in the sketch's plane; not \"{text}\".");
        }

        return new VectorValue(numbers[0]!.Value, numbers[1]!.Value, numbers.Count == 3 ? numbers[2]!.Value : 0);
    }

    private static BooleanValue Boolean(string text, Parameter p) => text.ToLowerInvariant() switch
    {
        "yes" or "true" or "on" => new BooleanValue(true),
        "no" or "false" or "off" => new BooleanValue(false),
        _ => throw new AssistException($"{p.DisplayName} takes yes or no; not \"{text}\"."),
    };

    // By its name or its key, either way (D15 of docs/format-4.md): "New solid" or new. Stored by the key.
    private static ChoiceValue Choice(string text, Parameter p) =>
        p.OptionNamed(Unquote(text)) is { } match
            ? new ChoiceValue(match.Key)
            : throw new AssistException($"{p.DisplayName} is one of {string.Join(", ", (p.Choices ?? []).Select(o => o.Name))}; not \"{text}\".");

    private static string Unquote(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;

    [GeneratedRegex(@"^([A-Za-z]+)\((.*)\)$", RegexOptions.Singleline)]
    private static partial Regex Call();

    [GeneratedRegex(@"([^.\[\]]+)|\[(\d+)\]")]
    private static partial Regex Segment();

    [GeneratedRegex(@"^([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)\s*(mm|°|deg|degrees)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberPattern();
}
