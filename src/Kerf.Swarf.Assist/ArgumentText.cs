using Schematiq.Collections;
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
/// Arguments written as text, as the graph shows them, for the tools: <c>40 mm</c>, <c>1.5 in</c>, <c>2 cm</c>,
/// <c>40</c> (a length in the document's unit; D8 of docs/format-4.md), <c>90°</c>, <c>(10, 0, 5)</c> or
/// <c>(width, 0, 5 mm)</c> (a vector, three numbers or expressions), <c>yes</c>, a choice by name or key, a plane or an axis
/// (<c>XY</c>, <c>XY + 5 mm</c>, <c>Z</c>, <c>Z through (10 mm, 0 mm, 0 mm)</c>, or a selector of one face or edge; D10,
/// D19 of docs/format-4.md),
/// a list of points, <c>[(0, 0, 0), @corner, (width, 0, 5 mm)]</c>;
/// <c>"text"</c>; <c>above</c>, a shorthand for the node before the one the argument is for, read when it is given and
/// stored as a reference to that node (D1 of docs/format-4.md); <c>@plate</c> for a node by name or <c>@6.body.2</c>
/// by place, with a path into a group or a list
/// (<c>@design.plate.length</c>, <c>@radii[1]</c>), and inside a group, <c>@parent.plate</c> or <c>@root.plate</c> for a
/// name the group's own hides (<see cref="Scopes"/>); <c>pass(@drilled)</c> for a loop's pass; <c>input(radius)</c> for a
/// function's input; <c>edges(@plate: .GroupBy(Axis.Z).Last())</c> or <c>faces(above: .Where(GeomType.Plane))</c> for a
/// selector, which names the shape it selects of (the node before if it names none), stored as a reference to it, and
/// reads back exactly as the tools print one (<see cref="Selectors.Written"/>); and <c>default</c> (or nothing) for the
/// parameter's default.
/// </summary>
public static partial class ArgumentText
{
    public const string Examples = "40 mm, 1.5 in, 90°, inputs.length - 2 * wall, (10, 0, 5), [(0, 0, 0), @corner], yes, XY, XY + 5 mm, Z, \"text\", above, @plate, @design.plate.length, @parent.plate, pass(@loop), " +
                                   "input(radius), edges(@plate: .GroupBy(Axis.Z).Last()), default";

    /// <param name="from">The node the argument is for: a name is the nearest that node can see (C7, scoped names).</param>
    /// <param name="library">The app's tables, whose rows' keys a size typed in another case is spelled as (D18); Swarf's
    /// alone if null.</param>
    public static Given Parse(Graph graph, Parameter p, string text, NodeId? from = null, TableLibrary? library = null)
    {
        var t = text.Trim();
        // A Number node's value is of the kind the node says (owner's ruling on #158): a bare number there is of it.
        if (p.Name == "value" && from is { } numbered && graph.Find(numbered)?.Node is { Operation: "value.number" } number)
        {
            p = p with { Dimension = BuiltIn.KindOfNumber((number.Arguments.GetValueOrDefault("kind") as Literal)?.Value is ChoiceValue k ? k.Choice : null) };
        }

        if (t.Length == 0 || t.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return Given.Default;
        }

        if (t.Equals("above", StringComparison.OrdinalIgnoreCase))
        {
            // A shorthand, not a kind of input: the node before now, by id. A node put between them later changes nothing.
            return new Given(null, Before(graph, from, $"{p.DisplayName}: above"));
        }

        if (p.Kind is ValueKind.Plane or ValueKind.Axis)
        {
            return PlaneOrAxis(graph, p, t, from);
        }

        // The sketch's own origin (D11), which a sketch's constraints hold things to: named as the text form names it.
        if (t.TrimStart('@') == Core.Sketching.SketchNodes.Origin && from is { } held && graph.Find(held)?.Node is { } constraint &&
            Core.Sketching.SketchNodes.InSketchOnly(constraint.Operation) && p.Name is not ("value" or "label"))
        {
            return new Given(SketchFrame.Origin);
        }

        // A number's expression (docs/expressions.md): anything but a plain number or a single @reference (which may be a
        // place, @3) is read as one, from the node it's for.
        var form = Call().Match(t) is { Success: true } m && m.Groups[1].Value.ToLowerInvariant() is "pass" or "input" or "edges" or "faces";
        var yesOrNo = t.ToLowerInvariant() is "yes" or "no" or "true" or "false" or "on" or "off";
        if ((p.Kind == ValueKind.Number && TryNumber(graph, t, p) is null || p.Kind == ValueKind.Boolean && !yesOrNo) && !form &&
            !(t.StartsWith('@') && !t.Any(c => " +-−*×/÷(),<>=!≤≥≠".Contains(c))))
        {
            // Read for no node at all (a function input's default), nothing can be named, and the expression says so.
            if (from is { } at && graph.Find(at) is null)
            {
                throw new AssistException($"{p.DisplayName}: an expression is read from the node it's for, which isn't in the graph yet.");
            }

            var parsed = Expressions.Parse(graph, from, t, p.Kind == ValueKind.Number ? p.Dimension : null, BareLengths(graph));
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
                    return new Given(new Input(FunctionInput(graph, inside, from)));
                case "edges" or "faces":
                    return Selector(graph, what == "edges" ? Selects.Edges : Selects.Faces, inside, p, from);
            }
        }

        // A list written in item by item: a polyline's points.
        if (p.Item is not null && t.StartsWith('['))
        {
            return new Given(Listed(graph, t, p, from));
        }

        // A point written in where one is taken as well as something else (a Hole's At: a sketch's points, or a point).
        if (p.Kind != ValueKind.Vector && p.AlsoAccepts.Contains(ValueKind.Vector) && t.StartsWith('('))
        {
            return new Given(Vector(graph, t, p, from));
        }

        return p.Kind switch
        {
            ValueKind.Number => new Given(Number(graph, t, p)),
            ValueKind.Vector => new Given(Vector(graph, t, p, from)),
            ValueKind.Boolean => new Given(new Literal(Boolean(t, p))),
            ValueKind.Choice => new Given(new Literal(Choice(graph, t, p, from, library ?? TableLibrary.Swarf))),
            ValueKind.Text => new Given(new Literal(new TextValue(Unquote(t)))),
            ValueKind.Any => new Given(TryNumber(graph, t, null) ?? new Literal(new TextValue(Unquote(t)))),
            ValueKind.List when p.Item is { Kind: not ValueKind.Vector } => throw new AssistException(
                $"{p.DisplayName} takes a list in square brackets of nodes that each give {p.Item.Wanted}, as [@left, @right], or a list from another node, as @{p.Name}; not \"{t}\"."),
            ValueKind.List when p.Item is not null => throw new AssistException(
                $"{p.DisplayName} takes a list of points in square brackets, as [(0, 0, 0), @corner, (width, 0, 5 mm)], or a list from another node, as @points; not \"{t}\"."),
            ValueKind.File => throw new AssistException(
                $"{p.DisplayName} is a file, which can't be written as text: bring it in with the import tool (swarf import FILE SOURCE), which reads it and keeps it. (swarf.import-file-as-text)"),
            ValueKind.Edges or ValueKind.Faces => throw new AssistException(
                $"{p.DisplayName} takes a selector, as {(p.Kind == ValueKind.Edges ? "edges" : "faces")}(@plate: .GroupBy(Axis.Z).Last()), or a selector node, as @edges1; not \"{t}\"."),
            _ => throw new AssistException(
                $"{p.DisplayName} takes {Describe(p)} from another node: above, or @name (a node's name or place, such as @3); not \"{t}\"."),
        };
    }

    /// <summary>
    /// A list written in item by item (<see cref="Parameter.Item"/>), read as <see cref="Selectors.Written(Graph, NodeId?, ArgumentList)"/>
    /// writes one: <c>[(0, 0, 0), @corner, (width, 0, 5 mm)]</c>, each item read as one argument of its own kind is. A point
    /// that was deleted is read back only as the missing one the list already has.
    /// </summary>
    private static ArgumentList Listed(Graph graph, string text, Parameter p, NodeId? from)
    {
        if (text[^1] != ']')
        {
            throw new AssistException($"{p.DisplayName}: the list has no closing bracket: \"{text}\".");
        }

        var (parts, depth, start) = (new List<string>(), 0, 1);
        for (var i = 1; i < text.Length - 1; i++)
        {
            depth += text[i] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
            if (text[i] == ',' && depth == 0)
            {
                parts.Add(text[start..i].Trim());
                start = i + 1;
            }
        }

        parts.Add(text[start..^1].Trim());
        if (parts is [""])
        {
            return new ArgumentList([]);
        }

        var held = from is { } at ? graph.Find(at)?.Node.Arguments.GetValueOrDefault(p.Name) : null;
        return new ArgumentList([.. parts.Select((part, k) =>
        {
            var item = p.ItemAt(k) with { DisplayName = $"{p.DisplayName}, item {k + 1}" };
            if (part.Length == 0 || part.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                throw new AssistException(p.Item!.Kind != ValueKind.Vector ? $"{item.DisplayName} is empty: give a node that gives {p.Item.Wanted}, as @left."
                    : $"{item.DisplayName} is empty: give three lengths in brackets, as (0, 0, 5), or a node that gives a point, as @corner.");
            }

            var argument = StepArgument(graph, part, item, from, held);
            if (from is { } user && graph.Find(user) is not null && Nested.All([argument]).OfType<NodeReference>().FirstOrDefault(r => !Tree.Visible(graph, user).Any(v => v.Node.Id == r.Node)) is not null)
            {
                throw new AssistException($"{item.DisplayName}: node {Addresses.Of(graph, user)} can't refer to {part}: a node can use only nodes before it, in its block or the blocks around it.");
            }

            return argument;
        })]);
    }

    // A function's input, by name, as the node it is for can use it: only in a function's body, and only one its function
    // has. Refused here, where it is read, rather than left for the node to fail and the file to refuse on saving.
    private static string FunctionInput(Graph graph, string name, NodeId? from)
    {
        var function = from is { } at ? Tree.FunctionOf(graph, at) : null;
        if (function is null)
        {
            throw new AssistException($"input({name}): a function's input is used only by a node in that function's body, and this node isn't in one. " +
                                      "Add the node with into \"name:\" to put it in a function.");
        }

        return function.Inputs.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))?.Name
               ?? throw new AssistException(function.Inputs.Count == 0
                   ? $"input({name}): {function.Name} has no inputs."
                   : $"input({name}): {function.Name} has no input called {name}; its inputs are {string.Join(", ", function.Inputs.Select(i => i.Name))}.");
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

    // ----- Selectors: edges(@plate: .GroupBy(Axis.Z).Last()), faces(above: .Where(GeomType.Plane)), edges(@plate) for all

    /// <summary>
    /// A selector (D4, D19 of docs/format-4.md), read exactly as <see cref="Selectors.Written"/> writes one: the shape
    /// it selects of, a colon, its steps in Kerf's spelling. The shape is <c>@name</c> (a node, a path into one, or
    /// from inside an if or a loop that node, meaning what it works on), <c>above</c> (the node before, stored by its
    /// id), <c>input(name)</c> in a function's body, or, for a selector whose shape was deleted, the
    /// <c>(missing: was …)</c> it is printed with, which is read only as the missing shape that selector already has.
    /// With no shape named it is the node before. The steps may be none (all of them), or <c>unset</c>: no rule chosen
    /// yet, which selects nothing and says so. What the selector selected when made isn't in the text: it is worked out
    /// from the result when the selector is set.
    /// </summary>
    private static Given Selector(Graph graph, Selects of, string inside, Parameter p, NodeId? from)
    {
        var wanted = of == Selects.Edges ? ValueKind.Edges : ValueKind.Faces;
        if (!p.Accepts(wanted) || p.Kind == ValueKind.Any)
        {
            throw new AssistException($"{p.DisplayName} takes {Describe(p)}, not {of.ToString().ToLowerInvariant()}.");
        }

        var (shapeText, stepsText) = ShapeAndSteps(inside);
        var word = of.ToString().ToLowerInvariant();
        Argument shape;
        if (shapeText is null || shapeText.Equals(Selectors.Above, StringComparison.OrdinalIgnoreCase))
        {
            shape = new NodeReference(Before(graph, from, shapeText is null ? $"{p.DisplayName}: a selector that names no solid" : $"{p.DisplayName}: {word}(above: …)"));
        }
        else if (shapeText.StartsWith('@'))
        {
            var target = Reference(graph, shapeText[1..].Trim(), from);
            shape = target.Path is { Count: > 0 } path
                ? new PathReference(new NodeReference(target.Target!.Value), path.ToSchematiqList())
                : new NodeReference(target.Target!.Value);
        }
        else if (Call().Match(shapeText) is { Success: true } call && call.Groups[1].Value.Equals("input", StringComparison.OrdinalIgnoreCase))
        {
            shape = new Input(FunctionInput(graph, call.Groups[2].Value.Trim(), from));
        }
        else if (shapeText.StartsWith("(missing:", StringComparison.OrdinalIgnoreCase))
        {
            // A shape that was deleted can't be written anew: there is nothing to name. Read back as printed, it is the
            // missing shape the selector already has, so a selector's steps can still be changed round it.
            var was = from is { } at && graph.Find(at)?.Node.Arguments.GetValueOrDefault(p.Name) is { } current
                ? Nested.All([current]).OfType<Selector>().Select(s => s.Of).OfType<Missing>().FirstOrDefault(m => $"(missing: was {m.Was})" == shapeText)
                : null;
            shape = was ?? throw new AssistException(
                $"{p.DisplayName}: {shapeText} says a shape that was deleted, which can't be given: name the solid to select {word} of, as {word}(@plate: …).");
        }
        else
        {
            throw new AssistException($"{p.DisplayName}: a selector's shape is a node (@plate, or above for the node before), a path into one (@parts[0]) " +
                                      $"or a function's input (input(shape)); not \"{shapeText}\". Its steps come after the shape and a colon, each " +
                                      $"starting with a dot, as {word}(@plate: .GroupBy(Axis.Z).Last()).");
        }

        // By the one rule the inspector's steps box reads by too (Selectors.Read): unset, in any case, is no rule chosen
        // yet (D7), which selects nothing, and the node says so.
        SelectorSteps? steps;
        try
        {
            steps = Selectors.Read(stepsText, (written, given) => StepArgument(graph, written, given, from, from is { } at ? graph.Find(at)?.Node.Arguments.GetValueOrDefault(p.Name) : null));
        }
        catch (SelectorException e)
        {
            throw new AssistException($"These steps can't be read: {InWords.In(e.Carrying.Message, graph.Settings)} Write them as Kerf does, such as .GroupBy(Axis.Z).Last().");
        }

        return new Given(Selectors.Make(of, steps, shape));
    }

    /// <summary>
    /// Which group a step takes, where that isn't a number written in (D5 of docs/format-4.md): read as a plain number
    /// is read anywhere, so it can be a number node (<c>@count</c>), a loop's pass (<c>pass(@holes)</c>), a function's
    /// input or an expression of them. A number that was deleted is read back only as the missing one the selector
    /// already has, as a missing shape is. For the tools' text, and the inspector's steps box, which shows the same.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="text">What is written between the square brackets.</param>
    /// <param name="from">The node the selector is written in.</param>
    /// <param name="current">What the input holds now, where a missing number may be found.</param>
    public static Argument GroupPlace(Graph graph, string text, NodeId? from, Argument? current) =>
        StepArgument(graph, text, SelectorStep.TakeParameter, from, current);

    /// <summary>
    /// What a selector's step is given, where it isn't a plain number written in (D5 of docs/format-4.md), read as that
    /// kind of argument is read anywhere: which group (<c>[@count]</c>, <c>[pass(@holes)]</c>); an axis from a node
    /// (<c>.ParallelTo(@axis1)</c>); an <c>of</c> step's faces, a selector of its own (<c>.OuterEdgesOf(faces(@plate:
    /// .GroupBy(Axis.Z).Last()))</c>); a point (<c>.Near(10, 0, 5)</c>, a bare length in the document's unit); how many
    /// it keeps. What was deleted is read back only as the missing one the selector already has, as a missing shape is.
    /// For the tools' text, and the inspector's steps box, which shows the same.
    /// </summary>
    public static Argument StepArgument(Graph graph, string text, Parameter parameter, NodeId? from, Argument? current)
    {
        if (text.StartsWith("(missing:", StringComparison.OrdinalIgnoreCase))
        {
            return (current is null ? null : Nested.All([current]).OfType<Missing>().FirstOrDefault(m => $"(missing: was {m.Was})" == text))
                   ?? throw new AssistException($"{text} says something that was deleted, which can't be given: write what the step takes, as [2] or [@count].");
        }

        var given = Parse(graph, parameter, text, from);
        if (ReferenceEquals(parameter, SelectorStep.MakerParameter))
        {
            // A made-by step names what made them as a selector names its shape (F14): a node, a path into a group to one, or
            // a function's input; never a value.
            return given.Target is { } maker
                ? given.Path is { Count: > 0 } steps ? new PathReference(new NodeReference(maker), steps.ToSchematiqList()) : new NodeReference(maker)
                : given.Argument is Input input ? input
                : throw new AssistException($"The step .MadeBy(…) names what made them as the selector names its shape, as @cut1 or @feature.drilled; not \"{text}\".");
        }

        return given.Target is { } target
            ? given.Path is { Count: > 0 } path ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target)
            : given.Argument ?? throw new AssistException(ReferenceEquals(parameter, SelectorStep.TakeParameter)
                ? $"A group's place is a whole number, or what gives one ([2], [^1], [@count], [pass(@holes)]); not \"{text}\"."
                : $"{parameter.DisplayName}: \"{text}\" can't be read as one.");
    }

    // What is inside a selector's brackets, as its shape and its steps: "@plate: .Where(…)" is plate and the steps;
    // "@plate" alone is plate and no steps (all of them); ".Where(…)" alone names no shape. The colon that parts them
    // is the first outside any brackets with steps after it (nothing, a dot, or unset): a place in a function's body
    // (@hole:2) has a colon of its own, and so does a missing shape's text.
    private static (string? Shape, string Steps) ShapeAndSteps(string inside)
    {
        static bool Steps(string text) => text.Length == 0 || text[0] == '.' || text.Equals(Selectors.Unset, StringComparison.OrdinalIgnoreCase);
        var depth = 0;
        for (var i = 0; i < inside.Length; i++)
        {
            depth += inside[i] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
            if (inside[i] == ':' && depth == 0 && Steps(inside[(i + 1)..].Trim()))
            {
                return (inside[..i].Trim(), inside[(i + 1)..].Trim());
            }
        }

        var whole = inside.Trim();
        return Steps(whole) ? (null, whole) : (whole, "");
    }

    // ----- Planes and axes (D10, D19): XY, XY + 5 mm, XZ - 2 in, Z, @plane1, @top + 5 mm, faces(@plate: .GroupBy(Axis.Z).Last())

    /// <summary>
    /// A plane or an axis: a standard one by its key (<c>XY</c>, <c>Z</c>), a node (<c>@plane1</c>), or a face's or an
    /// edge's selector; a plane may be moved along its normal by a length after it, <c>XY + 5 mm</c>, stored as an inline
    /// <c>plane.offset</c>.
    /// </summary>
    private static Given PlaneOrAxis(Graph graph, Parameter p, string text, NodeId? from)
    {
        var plane = p.Kind == ValueKind.Plane;
        // One of the sketch's own axes (D10): only where the operation takes a sketch to have them of (a Revolve's Axis).
        if (!plane && OwnAxis(text) is { } own)
        {
            return p.SketchAxesOf is not null
                ? new Given(own)
                : throw new AssistException($"{p.DisplayName} can't be {own.Text}: only an axis of an operation that takes a sketch (op.revolve's axis) can be " +
                                            "one of a sketch's own. Give X, Y or Z, an axis node, an edge, or a round or flat face.");
        }

        if (!plane && Through().Match(text) is { Success: true } through)
        {
            return new Given(ThroughPoint(graph, p, through.Groups["axis"].Value, through.Groups["point"].Value, through.Groups["unit"].Value, from));
        }

        if (!plane && Towards().Match(text) is { Success: true } towards)
        {
            return new Given(PointedTowards(graph, p, towards.Groups["from"].Value, towards.Groups["way"].Value, from));
        }

        var (start, sign, distance) = Moved(text);
        if (distance is not null)
        {
            if (!plane)
            {
                throw new AssistException($"{p.DisplayName} takes an axis (X, Y or Z, @name, or a selector of one edge or one face, round or flat); an axis isn't moved " +
                                          "along a normal: for one through a point, add axis.through.");
            }

            var length = new Parameter("distance", $"{p.DisplayName}'s distance", ValueKind.Number) { Dimension = Dimension.Length };
            // A plain length is stored as a number, a negative one for −, as the inspector stores it; else an expression.
            Argument moved;
            if (TryNumber(graph, distance, length) is { } plain)
            {
                moved = sign == '-' ? plain.Negated() : plain;
            }
            else
            {
                moved = Parse(graph, length, sign == '-' ? $"-({distance})" : distance, from).Argument
                        ?? throw new AssistException($"{p.DisplayName}: the distance after {sign} is a length, such as 5 mm; not \"{distance}\".");
            }

            var base_ = PlaneOrAxis(graph, p, start, from);
            Argument startArgument = base_.Argument ?? (base_.Target is { } target
                ? base_.Path is { Count: > 0 } path ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target)
                : throw new AssistException($"{p.DisplayName}: give what the plane starts from before {sign}, as XY {sign} {distance}."));
            return new Given(PlaneArguments.Join(startArgument, moved));
        }

        var standard = plane ? PlaneValue.Named(text.ToUpperInvariant()) : (Value?)AxisValue.Named(text.ToUpperInvariant());
        if (standard is not null)
        {
            return new Given(new Literal(standard));
        }

        if (text.StartsWith('@'))
        {
            return Reference(graph, text[1..], from);
        }

        if (Call().Match(text) is { Success: true } call && call.Groups[1].Value.ToLowerInvariant() is "edges" or "faces")
        {
            return Selector(graph, call.Groups[1].Value.ToLowerInvariant() == "edges" ? Selects.Edges : Selects.Faces, call.Groups[2].Value.Trim(), p, from);
        }

        // A node by its bare name, as the tools print one (work + 3 mm, pivot through …), as well as by @work.
        if (Regex.IsMatch(text, @"^[A-Za-z_][\w.\[\]]*$"))
        {
            try
            {
                return Reference(graph, text, from);
            }
            catch (AssistException)
            {
                // not a node: refused below, saying what a plane or an axis can be
            }
        }

        if (!plane && text.Length > 1 && text[0] is '-' or '−' && AxisValue.Named(text[1..].Trim().ToUpperInvariant()) is not null)
        {
            throw new AssistException($"{p.DisplayName}: an axis isn't reversed. X, Y and Z point along +X, +Y and +Z, and a positive angle turns " +
                                      "anticlockwise seen from the axis's tip; for the other way, give a negative angle.");
        }

        throw new AssistException(plane
            ? $"{p.DisplayName} takes a plane: XY, XZ or YZ, moved along its normal if need be (XY + 5 mm), a plane node (@plane1), or {(p.TakesFaces ? "faces to cut along" : "one flat face")} " +
              $"(faces(@plate: .GroupBy(Axis.Z).Last())); not \"{text}\"."
            : $"{p.DisplayName} takes an axis: {(p.SketchAxesOf is null ? "" : "sketch vertical or sketch horizontal (the sketch's own, which follow it), ")}" +
              $"X, Y or Z, an axis node (@axis1), one straight edge (edges(@plate: …) towards +X), one round face (faces(@bore: .Where(GeomType.Cylinder)) towards +Z), or one flat face, its normal; not \"{text}\".");
    }

    // "sketch vertical" or "sketch horizontal", as the tools write them, or as the inspector says them ("the sketch's
    // vertical"), in any case; null for anything else.
    private static SketchFrame? OwnAxis(string text)
    {
        var words = Regex.Replace(text.Trim().ToLowerInvariant().Replace('’', '\''), @"\s+", " ");
        words = words.StartsWith("the ", StringComparison.Ordinal) ? words[4..] : words;
        return words switch
        {
            "sketch vertical" or "sketch's vertical" => SketchFrame.Vertical,
            "sketch horizontal" or "sketch's horizontal" => SketchFrame.Horizontal,
            _ => null,
        };
    }

    // "Z through (10, 0, 0) mm", as an axis's summary says it, or "Z through (10 mm, 0 mm, 0 mm)", as the tools write an
    // inline axis.through: the axis, read as any is, moved to pass through the point, a unit after the bracket applying
    // to each bare figure in it.
    private static Call ThroughPoint(Graph graph, Parameter p, string axisText, string pointText, string unit, NodeId? from)
    {
        if (OwnAxis(axisText) is { } own)
        {
            // Moved through a point it would be fixed there, and no longer the sketch's: refused, saying what to do.
            throw new AssistException($"{p.DisplayName}: {own.Text} passes through the sketch's own origin and follows the sketch; it isn't moved through a " +
                                      "point. For a fixed axis through a point, give X, Y or Z through it.");
        }

        var axis = PlaneOrAxis(graph, p, axisText.Trim(), from);
        Argument start = axis.Argument ?? (axis.Target is { } target
            ? axis.Path is { Count: > 0 } path ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target)
            : throw new AssistException($"{p.DisplayName}: give the axis before through, as Z through (10, 0, 0) mm."));
        if (unit.Length > 0)
        {
            var items = Expressions.Items(pointText.Trim()) ?? throw new AssistException($"{p.DisplayName}: the point after through is three lengths in brackets; not \"{pointText}\".");
            pointText = "(" + string.Join(", ", items.Select(i => double.TryParse(i.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? $"{i.Trim()} {unit}" : i.Trim())) + ")";
        }

        var point = Vector(graph, pointText, new Parameter("point", $"{p.DisplayName}'s point", ValueKind.Vector), from);
        return new Call(PlaneArguments.AxisThrough, 1, Node.Args(("axis", start), ("point", point)));
    }

    // "edges(@plate: …) towards +X", or a node that gives an edge or a face: an axis along it, and which of its two ways it points
    // (KeptWays). With no way said it is the way it runs now, filled in by the edit (AxisWays), as a pick's is.
    private static Call PointedTowards(Graph graph, Parameter p, string fromText, string wayText, NodeId? from)
    {
        var given = PlaneOrAxis(graph, p, fromText.Trim(), from);
        var argument = given.Argument ?? (given.Target is not { } target ? null
            : given.Path is { Count: > 0 } path ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target));
        var edge = argument switch
        {
            Selector selector => selector.Selects == Selects.Edges,
            NodeReference or PathReference when from is { } at => Chains.Gives(graph, Registry.Default, at, argument) switch { ValueKind.Edges => true, ValueKind.Faces => false, _ => (bool?)null },
            _ => null,
        };
        if (edge is not { } isEdge)
        {
            throw new AssistException($"{p.DisplayName}: only an axis taken from an edge or a face is pointed towards a way (edges(@plate: …) towards +X), and {fromText.Trim()} isn't one: " +
                                      "it has its own. For the other way, give a negative angle or distance.");
        }

        Argument points = Way(wayText) is { } way ? AxisWays.Way(way)
            : wayText.Trim().StartsWith('@') ? new NodeReference(Reference(graph, wayText.Trim()[1..], from).Target!.Value)
            : throw new AssistException($"{p.DisplayName}: the way after towards is +X, -X, +Y, -Y, +Z or -Z; not \"{wayText}\".");
        return AxisWays.Written(isEdge, argument!, points);
    }

    // A way as it is written: "+X", "-X" or "−X", "minus-x", "towards +X"; null where it is none.
    private static string? Way(string text)
    {
        var word = text.Trim().Replace('−', '-').ToLowerInvariant();
        word = word.StartsWith("towards ", StringComparison.Ordinal) ? word["towards ".Length..].Trim() : word;
        return word is ['+' or '-', 'x' or 'y' or 'z'] ? (word[0] == '-' ? "minus-" : "plus-") + word[1]
            : word is "plus-x" or "plus-y" or "plus-z" or "minus-x" or "minus-y" or "minus-z" ? word : null;
    }

    [GeneratedRegex(@"^(?<from>.+)\s+towards\s+(?<way>[^\s()]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Towards();

    [GeneratedRegex(@"^(?<axis>.+?)\s+through\s+(?<point>\(.*\))\s*(?<unit>[^\s()]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Through();

    // "XY + 5 mm" as ("XY", '+', "5 mm"): the last + or − between spaces outside brackets; none, (text, ' ', null).
    private static (string Start, char Sign, string? Distance) Moved(string text)
    {
        // From the very end, so a distance written in brackets, XY - (1 mm + 2 mm), has its closing bracket counted.
        var depth = 0;
        for (var i = text.Length - 1; i > 0; i--)
        {
            depth += text[i] switch { ')' => 1, '(' => -1, _ => 0 };
            if (depth == 0 && i + 1 < text.Length && text[i] is '+' or '-' or '−' && text[i - 1] == ' ' && text[i + 1] == ' ')
            {
                return (text[..i].Trim(), text[i] == '+' ? '+' : '-', text[(i + 1)..].Trim());
            }
        }

        return (text, ' ', null);
    }

    // ----- Values

    private static string Wanted(Parameter p) => p.Dimension switch
    {
        Dimension.Length => "a length, such as 40 mm",
        Dimension.Angle => "an angle, such as 90°",
        Dimension.None => "a plain number, such as 4",
        _ => "a number, such as 40 mm",
    };

    private static Literal Number(Graph graph, string text, Parameter p) =>
        TryNumber(graph, text, p) ?? throw new AssistException($"{p.DisplayName} takes {Wanted(p)}; not \"{text}\".");

    /// <summary>
    /// A number on its own, as typed, with its unit: <c>40 mm</c>, <c>1.5 in</c>, <c>90°</c>. A bare number is given its
    /// unit now (D8): a length's is the document's, an angle's degrees, a count's none. Never a decimal comma: in the
    /// tools' text a comma always separates, so <c>(2,5, 0, 1)</c> can't be misread.
    /// </summary>
    private static Literal? TryNumber(Graph graph, string text, Parameter? p)
    {
        var m = NumberPattern().Match(text);
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.IsFinite(x))
        {
            return null;
        }

        var typed = m.Groups[2].Value.ToLowerInvariant() switch
        {
            "" => null,
            "degrees" => NumberUnit.Degree,
            var u => NumberUnit.Typed(u),
        };
        if (p?.Dimension is { } wanted && typed is { } given && given.Dimension != wanted)
        {
            throw new AssistException($"{p.DisplayName} takes {Parameter.Describe(wanted)}, not {Parameter.Describe(given.Dimension)}: \"{text}\".");
        }

        return Literal.Number(x, typed ?? (p?.Dimension switch
        {
            Dimension.Length => BareLength(graph, m.Groups[1].Value),
            Dimension.Angle => NumberUnit.Degree,
            _ => null,
        }));
    }

    /// <summary>Whether the tools read a bare length (owner's ruling on #158): in a document in millimetres, as
    /// millimetres; in any other, never, since an assistant reading 25.4 mm and writing 25.4 back would get 645 mm.</summary>
    public static bool BareLengths(Graph graph) => graph.Settings.Length == NumberUnit.Millimetre;

    // The unit of a bare length in the tools' text: millimetres, in a document in millimetres; else refused, saying so.
    private static NumberUnit BareLength(Graph graph, string number) =>
        BareLengths(graph) ? NumberUnit.Millimetre : throw new AssistException(BareLengthRefused(graph, number));

    /// <summary>What the tools say of a bare length in a document not in millimetres.</summary>
    public static string BareLengthRefused(Graph graph, string number) =>
        $"This document is in {graph.Settings.Length.Name}: write {number} mm or {number} in, whichever you mean; a length without its unit isn't read here.";

    /// <summary>
    /// A vector (D9): three numbers or expressions, <c>(10, 0, 5)</c> or <c>(width, 0, 5 mm)</c>, as an inline
    /// <c>value.vector</c>; a bare number in it is a length in the document's unit. A sketch's point, where it was drawn,
    /// is two numbers in millimetres on its plane: <c>(10, 0)</c>.
    /// </summary>
    private static Argument Vector(Graph graph, string text, Parameter p, NodeId? from)
    {
        var t = text.Trim();
        var parts = Expressions.Items(t)?.ToList() ?? [];
        var sketch = from is { } at && graph.Find(at) is { } place && Core.Sketching.SketchNodes.InSketchOnly(place.Node.Operation);
        if (sketch)
        {
            // Lengths where the maker drew, kept in millimetres; a bare one is millimetres only in a document in them.
            var xy = parts.Select(s => Core.Sketching.Drawing.Typed(s) switch
            {
                ({ } n, null) => BareLengths(graph) ? n : throw new AssistException(BareLengthRefused(graph, s.Trim())),
                ({ } n, { Dimension: Dimension.Length } u) => u.ToValue(n),
                _ => (double?)null,
            }).ToList();
            return xy is [{ } px, { } py]
                ? new Literal(new VectorValue(px, py, 0))
                : throw new AssistException($"{p.DisplayName} takes a point on the sketch's plane, two lengths, such as (10 mm, 0 mm); not \"{text}\".");
        }

        if (parts.Count is not (2 or 3))
        {
            throw new AssistException($"{p.DisplayName} takes a vector, three numbers or expressions in brackets, such as (10, 0, 5) or (width, 0, 5 mm); not \"{text}\".");
        }

        var length = new Parameter(p.Name, p.DisplayName, ValueKind.Number) { Dimension = Dimension.Length };
        var xyz = parts.Append("0").Take(3).Select((s, i) =>
        {
            if (TryNumber(graph, s, length) is { } n)
            {
                return n;
            }

            if (from is { } node && graph.Find(node) is null)
            {
                throw new AssistException($"{p.DisplayName}: an expression is read from the node it's for, which isn't in the graph yet; give numbers, as (10, 0, 5).");
            }

            var parsed = Expressions.Parse(graph, from, s, Dimension.Length, BareLengths(graph));
            return parsed.Argument ?? throw new AssistException($"{p.DisplayName}'s {"xyz"[i]} isn't a length: \"{s}\": {parsed.Problem}");
        }).ToList();
        return Literals.Vector(xyz[0], xyz[1], xyz[2]);
    }

    private static BooleanValue Boolean(string text, Parameter p) => text.ToLowerInvariant() switch
    {
        "yes" or "true" or "on" => new BooleanValue(true),
        "no" or "false" or "off" => new BooleanValue(false),
        _ => throw new AssistException($"{p.DisplayName} takes yes or no; not \"{text}\"."),
    };

    // By its name or its key, either way (D15 of docs/format-4.md): "New solid" or new. Stored by the key. A screw size
    // (a Hole's, D18) is a row of the document's table, or of Swarf's, matched in any case, or a new key as written, which
    // the node then says it has no row for. A Choice node's value is "M3 of M3, M4": the option it holds, and the options
    // it offers; or the option alone, where the node offers it already.
    // By its name or its key, either way (D15 of docs/format-4.md): "New solid" or new. Stored by the key. A screw size
    // (a Hole's, D18) is a row of the document's table or of the app's, matched in any case and written as that row is
    // spelled, or a new key as written, which the node then says it has no row for. A Choice node's value is "M3 of M3,
    // M4": the option it holds, and the options it offers, each spelled as a key already offered where it is one in
    // another case (m3 of m3, m4 is M3 of M3, M4); or the option alone, matched to the options the node offers already.
    private static ChoiceValue Choice(Graph graph, string text, Parameter p, NodeId? from, TableLibrary library)
    {
        var t = Unquote(text);
        if (p.OptionNamed(t) is { } match)
        {
            return new ChoiceValue(match.Key);
        }

        // Which way something points, as it is said anywhere else: "+X", "-X", "towards +X".
        if (Way(t) is { } way && p.Choices?.Any(o => o.Key == way) == true)
        {
            return new ChoiceValue(way);
        }

        // A call's choice input: where it reaches a parameter that reads a table inside the function (a Hole's size), it is
        // a size as that parameter's is (D18); else any key, by the one rule for keys.
        var node = from is { } here ? graph.Find(here)?.Node : null;
        if (p.Choices is null && node is not null && node.Operation != BuiltIn.ChoiceNode)
        {
            if (State.Rows.Reached(graph, Registry.Default, node.Operation, p.Name) is { Table: not null } reads)
            {
                return Choice(graph, text, reads, null, library);
            }

            var plain = Unquote(text);
            return TableKind.KeyRule(plain) is { } bad ? throw new AssistException($"{p.DisplayName}: \"{text}\" can't be a choice: {bad}.") : new ChoiceValue(plain);
        }

        if (p.Table is { } table)
        {
            var key = State.Rows.Spelled(graph, library, Registry.Default, t, [.. graph.Table(table)?.Rows.Select(r => r.Key) ?? [], .. library.Rows(table).Select(r => r.Key)]);
            return TableKind.KeyProblem(key) is { } problem
                ? throw new AssistException($"{p.DisplayName} is a {table.RowName} (such as {string.Join(", ", TableLibrary.Swarf.Rows(table).Take(3).Select(r => r.Key))}) " +
                                            $"or {p.ChoiceNames()}; not \"{text}\": {problem}.")
                : new ChoiceValue(key);
        }

        if (p.Choices is null)
        {
            // A Choice node's own options.
            var held = from is { } at && graph.Find(at)?.Node.Arguments.GetValueOrDefault(p.Name) is Literal { Value: ChoiceValue { Of: { } of } } ? of : null;
            var parts = t.Split(" of ", 2, StringSplitOptions.TrimEntries);
            IReadOnlyList<string>? options = parts.Length == 2
                ? [.. parts[1].Split(',', StringSplitOptions.TrimEntries).Select(o => State.Rows.Spelled(graph, library, Registry.Default, Unquote(o)))]
                : held;
            var chosen = options is null ? null : new ChoiceValue(State.Rows.Spelled(graph, library, Registry.Default, Unquote(parts[0]), options)) { Of = options };
            return chosen is null
                ? throw new AssistException($"{p.DisplayName} is the option it holds and the options it offers, as M3 of M3, M4; not \"{text}\".")
                : BuiltIn.ChoiceProblem(chosen) is { } wrong ? throw new AssistException($"{p.DisplayName}: {wrong}.") : chosen;
        }

        throw new AssistException($"{p.DisplayName} is one of {string.Join(", ", p.Choices.Select(o => o.Name))}, or a Choice node, as @screw; not \"{text}\".");
    }

    private static string Unquote(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;

    [GeneratedRegex(@"^([A-Za-z]+)\((.*)\)$", RegexOptions.Singleline)]
    private static partial Regex Call();

    [GeneratedRegex(@"([^.\[\]]+)|\[(\d+)\]")]
    private static partial Regex Segment();

    [GeneratedRegex(@"^([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)\s*(mm|cm|m|in|ft|°|degrees|deg)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberPattern();
}
