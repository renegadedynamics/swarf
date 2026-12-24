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
/// A sketch's patterns and offsets as nodes (C20, 22 November 2026): <c>geometry.pattern-line</c>,
/// <c>geometry.pattern-circle</c> and <c>geometry.offset</c>, each naming what it copies by reference (an
/// <see cref="ArgumentList"/>) and holding its sizes as values that take expressions, as a dimension's value does. Their
/// geometry is never stored: it is worked out from what it copies each time the sketch is solved (<see cref="SketchDerived"/>),
/// and named by where it is in the node's value, <c>row[2]/hole</c> (the hole's second copy) and <c>wall/bottom</c> (the
/// offset of bottom), in the text form and to Kerf, and <c>row[2].hole</c>, <c>wall.bottom</c> as a path.
/// </summary>
public static partial class SketchNodes
{
    /// <summary>The kinds that make geometry from the sketch's own: copies in a line, copies round a circle, an offset.</summary>
    public const string PatternLine = "pattern-line", PatternCircle = "pattern-circle", OffsetKind = "offset";

    /// <summary>The error of a constraint or dimension held to a copy the pattern no longer makes (its count made smaller), or
    /// to an offset's curve it no longer has.</summary>
    public const string CopyGone = "swarf.copy-gone";

    /// <summary>A pattern in a line's stored step (draft 38): with a driven spacing, one copy's step where the sketch last put it.</summary>
    public const string StepArgument = "step";

    /// <summary>How the text form writes what a pattern or an offset copied that is gone: missing:hole.</summary>
    public const string MissingWord = "missing:";

    /// <summary>Whether a node is a pattern or an offset.</summary>
    public static bool IsDerived(Node node) => KindOf(node.Operation) is { } kind && Drawing.Derived.Contains(kind) && node.Operation.StartsWith(GeometryPrefix, StringComparison.Ordinal);

    // Each kind's sizes, in the order the text form writes them: the parameter, the word before it, its dimension.
    private static readonly Dictionary<string, (string Name, Dimension Dimension)[]> SizesOf = new(StringComparer.Ordinal)
    {
        [PatternLine] = [("count", Dimension.None), ("spacing", Dimension.Length), ("angle", Dimension.Angle)],
        [PatternCircle] = [("count", Dimension.None), ("angle", Dimension.Angle)],
        [OffsetKind] = [("distance", Dimension.Length)],
    };

    // Each kind's choices: the parameter and its options (the first the default).
    private static readonly Dictionary<string, (string Name, string Display, ChoiceOption[] Options)[]> ChoicesOf = new(StringComparer.Ordinal)
    {
        [PatternLine] = [("spacing-is", "Spacing is", [new("between", "Between copies"), new("whole", "First to last")])],
        [PatternCircle] = [],
        [OffsetKind] =
        [
            ("side", "Side", [new("outside", "Outside"), new("inside", "Inside"), new("left", "Left"), new("right", "Right")]),
            ("corners", "Corners", [new("sharp", "Sharp"), new("round", "Rounded")]),
        ],
    };

    // The reference each kind may take besides what it copies: a line to run along, a point to turn about.
    private static string? HeldBy(string kind) => kind switch { PatternLine => "along", PatternCircle => "center", _ => null };

    private static IEnumerable<Operation> DerivedOperations()
    {
        yield return new Operation
        {
            Id = GeometryPrefix + PatternLine, DisplayName = "Pattern in a line", Icon = "layout-grid", NameStem = "pattern", Category = "Sketch geometry",
            Documentation = "Copies of the sketch's geometry in a line, what it copies the first: Count in all, Spacing apart, at Angle from the sketch's X (or from " +
                            "a line it runs Along). The copies are worked out from what they copy whenever the sketch is solved, so they follow it, and the count stays " +
                            "a value to change: each copy is row[2].hole, and can be held to and dimensioned from. A pattern of a pattern makes a grid. Only in a sketch.",
            Parameters =
            [
                Copied(),
                Count(3),
                new Parameter("spacing", "Spacing", ValueKind.Number)
                {
                    // No default: left out, it is driven, as a dimension's value is.
                    Dimension = Dimension.Length, EmptyIsDriven = true,
                    Documentation = "How far apart the copies are: from one to the next, or, with Spacing is First to last, from the first to the last. Not 0. " +
                                    "Left out, it is driven, as a dimension without a value is: the sketch's solve sets it, so a dimension on a copy places the copies.",
                },
                Choice(PatternLine, "spacing-is"),
                new Parameter("along", "Along", ValueKind.Any)
                {
                    Optional = true,
                    Documentation = "A line of the sketch (or a model edge) the copies run along, from its start to its end, so the pattern stays parallel to it; " +
                                    "none, and they run along the sketch's X.",
                },
                new Parameter("angle", "Angle", ValueKind.Number)
                {
                    Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle),
                    Documentation = "Which way the copies run, counter-clockwise from the sketch's X, or from the line they run Along.",
                },
                new Parameter(StepArgument, "Step", ValueKind.Number)
                {
                    Dimension = Dimension.Length,
                    Documentation = "With a driven Spacing, one copy's step from the next where the sketch last put it, signed along the way the copies run: " +
                                    "written by Swarf with the drawing's positions (and from the spacing as it was, when Spacing is emptied), so the next solve " +
                                    "starts there. Not needed: without it, the solve starts 10 mm the copies' way.",
                },
            ],
            Output = ValueKind.List, Chain = Chain.None,
            Evaluate = _ => new ErrorValue("swarf.internal", "A sketch's nodes are worked out with their sketch."),
            Export = _ => throw new InvalidOperationException("A sketch's nodes are written with their sketch."),
        };

        yield return new Operation
        {
            Id = GeometryPrefix + PatternCircle, DisplayName = "Pattern round a circle", Icon = "orbit", NameStem = "pattern", Category = "Sketch geometry",
            Documentation = "Copies of the sketch's geometry turned about a point, what it copies the first: Count in all, spread over Angle (360° all the way round). " +
                            "The copies follow what they copy, and the count stays a value to change; each copy is ring[2].hole. Only in a sketch.",
            Parameters =
            [
                Copied(),
                Count(6),
                new Parameter("center", "Centre", ValueKind.Any)
                {
                    Optional = true,
                    Documentation = "The point the copies turn about: a point of the sketch, a circle's or an arc's centre; none, the sketch's origin.",
                },
                new Parameter("angle", "Angle", ValueKind.Number)
                {
                    Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = -360, Maximum = 360,
                    Documentation = "How far round the copies go: all the way (360°), evenly, or from the first to the last; positive is counter-clockwise.",
                },
            ],
            Output = ValueKind.List, Chain = Chain.None,
            Evaluate = _ => new ErrorValue("swarf.internal", "A sketch's nodes are worked out with their sketch."),
            Export = _ => throw new InvalidOperationException("A sketch's nodes are written with their sketch."),
        };

        yield return new Operation
        {
            Id = GeometryPrefix + OffsetKind, DisplayName = "Offset", Icon = "square-dashed", NameStem = "offset", Category = "Sketch geometry",
            Documentation = "A chain of the sketch's lines and arcs (or a circle) offset by Distance to one side, held there: the offset follows the chain, and " +
                            "changing Distance moves it. Corners the offset opens are sharp, the lines carried on until they meet, or rounded about the corner; an " +
                            "offset that would collapse or cross itself is refused, saying how far would work. Each curve of it is wall.bottom. Only in a sketch.",
            Parameters =
            [
                Copied("The chain it offsets: its lines and arcs joined end to end, a closed profile or an open run, or one circle."),
                new Parameter("distance", "Distance", ValueKind.Number)
                {
                    Dimension = Dimension.Length, Default = new NumberValue(2, Dimension.Length), Minimum = 0, MinimumExclusive = true,
                    Documentation = "How far the offset is from the chain, more than 0.",
                },
                Choice(OffsetKind, "side"),
                Choice(OffsetKind, "corners"),
            ],
            Output = ValueKind.Group, Chain = Chain.None,
            Evaluate = _ => new ErrorValue("swarf.internal", "A sketch's nodes are worked out with their sketch."),
            Export = _ => throw new InvalidOperationException("A sketch's nodes are written with their sketch."),
        };
    }

    private static Parameter Copied(string? doc = null) => new("geometry", "Geometry", ValueKind.Any)
    {
        TakesSeveral = true,
        Documentation = doc ?? "What it copies: the sketch's points, lines, circles, arcs, ellipses and splines, a profile whole, or a pattern or an offset " +
                        "(all it makes). Not a model edge, which the model holds.",
    };

    private static Parameter Count(double @default) => new("count", "Count", ValueKind.Number)
    {
        Dimension = Dimension.None, Default = new NumberValue(@default, Dimension.None), Minimum = 1, Maximum = SketchDerived.Most,
        Documentation = "How many, what it copies included: a whole number, 2 or more to make any copies (1 is what it copies alone, and says so).",
    };

    private static Parameter Choice(string kind, string name)
    {
        var (_, display, options) = ChoicesOf[kind].First(c => c.Name == name);
        return new Parameter(name, display, ValueKind.Choice)
        {
            Choices = options, Default = new ChoiceValue(options[0].Key),
            Documentation = name switch
            {
                "spacing-is" => "Whether Spacing is from one copy to the next, or from the first to the last.",
                "side" => "Which side the offset is on: a closed chain's outside or inside; an open chain's left or right, going along it from its start.",
                _ => "How corners the offset opens are met: sharp, the lines carried on until they meet, or rounded about the corner.",
            },
        };
    }

    // ----- Reading a pattern or an offset

    private static (SketchInput.Item? Item, string? Problem) ReadDerived(Node node, string kind, IReadOnlyDictionary<NodeId, string> names, IEnumerable<Node> sketch,
        Func<Node, Argument, string?>? value)
    {
        var nodes = sketch.ToList();
        var display = Operations().First(o => o.Id == node.Operation).DisplayName;
        if (node.Arguments.GetValueOrDefault("geometry") is not ArgumentList { Items.Count: > 0 } list)
        {
            return (null, $"{display} needs geometry to copy: give it the sketch's points, lines, circles, arcs, ellipses or splines.");
        }

        var of = new List<string>();
        string? lost = null;
        foreach (var item in list.Items)
        {
            if (item is Missing gone)
            {
                // What it copied is gone (deleted, or not pasted with it): kept in the text form as missing:…, which can't be read
                // back as geometry, and the node's error, never a pattern quietly copying less.
                of.Add($"{MissingWord}{gone.Was}");
                lost ??= $"{display} copied {InWords.AsTyped(gone.Was)}, and {gone.Deleted} {gone.Gone}: give it what to copy again, or undo {(gone.Gone == Missing.WasDeleted ? "the delete" : "the paste")}.";
                continue;
            }

            if (Reference(item, names, nodes) is not { } written || written.Contains('.', StringComparison.Ordinal))
            {
                return (null, $"{display} copies the sketch's geometry, and one of what it is given isn't: give it points, lines, circles, arcs, ellipses, splines, " +
                              "or a pattern or an offset whole.");
            }

            of.Add(written);
        }

        var references = new List<string>();
        if (HeldBy(kind) is { } held && node.Arguments.GetValueOrDefault(held) is { } along)
        {
            if (along is Missing gone)
            {
                return (null, $"{display}'s {Title(held).ToLowerInvariant()} was {InWords.AsTyped(gone.Was)}, and {gone.Deleted} {gone.Gone}: give it another, or none.");
            }

            if (Reference(along, names, nodes) is not { } written)
            {
                return (null, kind == PatternLine
                    ? $"{display} runs along a line of the sketch: Along must be one (or none, for the sketch's X)."
                    : $"{display} turns about a point of the sketch: Centre must be one (a point, a circle's centre), or none, for its origin.");
            }

            references.Add(written);
        }

        var sizes = new Dictionary<string, (Literal?, string?)>(StringComparer.Ordinal);
        foreach (var (name, dimension) in SizesOf[kind])
        {
            switch (node.Arguments.GetValueOrDefault(name))
            {
                case null:
                    break;
                case Literal { Value: NumberValue } typed:
                    sizes[name] = (typed, null);
                    break;
                case Missing gone:
                    return (null, $"{display}'s {name} is missing: {gone.Deleted} {gone.Gone}. Give it a value, or undo {(gone.Gone == Missing.WasDeleted ? "the delete" : "the paste")}.");
                case { } given when value?.Invoke(node, given) is { } key:
                    sizes[name] = (null, key);
                    break;
                case NodeReference r when value is null && nodes.FirstOrDefault(d => d.Id == r.Node) is { Name: { } local }:
                    sizes[name] = (null, local);
                    break;
                default:
                    return (null, $"{display}'s {name} is typed, or a number it can see: a Number node, a named dimension, or a sum of them.");
            }
        }

        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, _, options) in ChoicesOf[kind])
        {
            if (node.Arguments.GetValueOrDefault(name) is Literal { Value: ChoiceValue c } && options.Any(o => o.Key == c.Choice))
            {
                choices[name] = c.Choice;
            }
            else if (node.Arguments.ContainsKey(name))
            {
                return (null, $"{display}'s {name} is one of {string.Join(", ", options.Select(o => o.Key))}, written in.");
            }
        }

        // A driven spacing's stored step (draft 38), where the next solve starts; kept only while the spacing is driven.
        var step = kind == PatternLine && !sizes.ContainsKey("spacing") && node.Arguments.GetValueOrDefault(StepArgument) is Literal { Value: NumberValue v }
            ? v.Number : (double?)null;
        return (new SketchInput.Item(node.Id, kind, names[node.Id]) { Of = of, References = references, Sizes = sizes, Choices = choices, Lost = lost, Step = step }, null);
    }

    // The Kerf id a path into a pattern or an offset reaches (row[2]/hole, wall/bottom, grid[1]/row[2]/hole), and a point of
    // it after a dot (row[2]/hole.center); null where it reaches nothing a pattern or an offset makes.
    private static string? DerivedReference(PathReference path, IReadOnlyDictionary<NodeId, string> names, IReadOnlyList<Node> nodes)
    {
        if (path.Root is not NodeReference r || !names.TryGetValue(r.Node, out var root) || nodes.FirstOrDefault(n => n.Id == r.Node) is not { } node || !IsDerived(node))
        {
            return null;
        }

        var text = new StringBuilder(root);
        var at = node;
        var wantsIndex = KindOf(node.Operation) != OffsetKind;
        var entity = false;
        for (var i = 0; i < path.Steps.Count; i++)
        {
            var step = path.Steps[i];
            if (entity)
            {
                // A point of what was reached: the path's last step.
                if (step is NameStep point && i == path.Steps.Count - 1)
                {
                    text.Append('.').Append(point.Name);
                    return text.ToString();
                }

                return null;
            }

            if (wantsIndex)
            {
                // A copy by its number: the first copy is 1, 0 being what it copies, which is named as itself.
                if (step is not IndexStep { Position: > 0 } index)
                {
                    return null;
                }

                text.Append('[').Append(index.Position.ToString(CultureInfo.InvariantCulture)).Append(']');
                wantsIndex = false;
                continue;
            }

            if (step is not NameStep name)
            {
                return null;
            }

            text.Append('/').Append(name.Name);
            var copied = (at.Arguments.GetValueOrDefault("geometry") as ArgumentList)?.Items
                .Select(a => a switch { NodeReference n => n.Node, PathReference { Root: NodeReference p } => p.Node, _ => (NodeId?)null })
                .OfType<NodeId>().Select(id => nodes.FirstOrDefault(n => n.Id == id)).OfType<Node>().FirstOrDefault(n => names.GetValueOrDefault(n.Id) == name.Name);
            if (copied is not null && IsDerived(copied))
            {
                at = copied;
                wantsIndex = KindOf(copied.Operation) != OffsetKind;
            }
            else
            {
                // An entity it copies or offsets, or an offset's rounded corner: what follows is a point of it.
                entity = true;
            }
        }

        return wantsIndex ? null : text.ToString();
    }

    // A reference of the text form into a pattern or an offset (row[2]/hole, wall/bottom) as the path it is: the pattern by
    // id, then each copy's number and name; null where the first name isn't geometry of the sketch.
    private static Argument? DerivedArgument(string entity, string? part, IReadOnlyDictionary<string, NodeId> geometry)
    {
        var segments = entity.Split('/');
        var steps = new List<PathStep>();
        NodeId? root = null;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var open = segment.IndexOf('[', StringComparison.Ordinal);
            var name = open < 0 ? segment : segment[..open];
            if (i == 0)
            {
                if (!geometry.TryGetValue(name, out var id))
                {
                    return null;
                }

                root = id;
            }
            else
            {
                steps.Add(new NameStep(name));
            }

            if (open >= 0)
            {
                if (!segment.EndsWith(']') || !int.TryParse(segment[(open + 1)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var k))
                {
                    return null;
                }

                steps.Add(new IndexStep(k));
            }
        }

        if (part is not null)
        {
            steps.Add(new NameStep(part));
        }

        return steps.Count == 0 ? new NodeReference(root!.Value) : new PathReference(new NodeReference(root!.Value), steps.ToSchematiqList());
    }

    // ----- The text form

    // A pattern's or an offset's words after its kind: its name, "of" and what it copies, each size after its word, its
    // choices where they aren't the first, and what it runs along or turns about.
    private static List<string> DerivedWords(SketchInput.Item item, bool units)
    {
        var words = new List<string> { item.Id, "of" };
        words.AddRange(item.Of);
        foreach (var (name, _) in SizesOf[item.Kind])
        {
            if (!item.Sizes.TryGetValue(name, out var size))
            {
                continue;
            }

            words.Add(name);
            // One word each: a number with its unit, a name, or a sum in brackets.
            words.Add(size.Typed is { } typed ? (units && typed.Written.Unit?.Dimension == Dimension.Length ? Typed(typed) : Typed(typed))
                : size.Key!.Any(char.IsWhiteSpace) ? $"({size.Key})" : size.Key!);
        }

        if (item.Kind == PatternLine && item.Choices.GetValueOrDefault("spacing-is") == "whole")
        {
            words.Add("whole");
        }

        // A driven spacing's step where the sketch last put it, as an entity's points are written where they are.
        if (item.Kind == PatternLine && item.Step is { } step)
        {
            words.Add(StepArgument);
            words.Add($"{(Math.Round(step, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture)} mm"); // + 0.0: never "-0"
        }

        if (HeldBy(item.Kind) is { } held && item.References.Count > 0)
        {
            words.Add(held == "along" ? "along" : "about");
            words.Add(item.References[0]);
        }

        if (item.Kind == OffsetKind)
        {
            words.Add(item.Choices.GetValueOrDefault("side") ?? "outside");
            if (item.Choices.GetValueOrDefault("corners") == "round")
            {
                words.Add("round");
            }
        }

        return words;
    }

    // A pattern's or an offset's line of the text form as its node: what it copies, by name; its sizes, typed or what they
    // name; its choices and what it runs along or turns about.
    private static (Node? Node, string? Problem) ConvertDerived(Drawing.Line line, Reading read, Func<string, string> where)
    {
        var kind = line.Kind;
        var words = line.Words.ToList();
        var name = words[0];
        var example = kind switch
        {
            PatternLine => $"pattern-line row of hole count 5 spacing {Core.Values.InWords.AsTyped("10 mm")}",
            PatternCircle => "pattern-circle ring of hole count 6 about origin",
            _ => $"offset wall of bottom right top left distance {Core.Values.InWords.AsTyped("2 mm")} outside",
        };
        if (words.Count < 3 || words[1] != "of")
        {
            return (null, where($"{kind} takes its name, \"of\" and what it copies, as in: {example}."));
        }

        var sizes = SizesOf[kind].Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var w = 2;
        var copied = new List<Argument>();
        while (w < words.Count && !sizes.Contains(words[w]))
        {
            var (entity, part) = words[w].Split('.') is [var e, var pt] ? (e, pt) : (words[w], null);
            Argument? reference = entity.Contains('/', StringComparison.Ordinal) || entity.Contains('[', StringComparison.Ordinal)
                ? DerivedArgument(entity, part, read.Geometry)
                : part is null && read.Geometry.TryGetValue(entity, out var id) ? new NodeReference(id) : null;
            if (reference is null)
            {
                return (null, where($"there's no point, line, circle, arc, ellipse, spline, pattern or offset called {words[w]} above it to copy."));
            }

            copied.Add(reference);
            w++;
        }

        if (copied.Count == 0)
        {
            return (null, where($"{kind} needs something to copy, as in: {example}."));
        }

        var arguments = new List<(string, Argument)> { ("geometry", new ArgumentList(copied.ToSchematiqList())) };
        while (w < words.Count)
        {
            var word = words[w++];
            if (sizes.Contains(word))
            {
                if (w >= words.Count)
                {
                    return (null, where($"{word} needs a value after it, as in: {example}."));
                }

                var text = words[w++];
                var dimension = SizesOf[kind].First(s => s.Name == word).Dimension;
                var bare = text.StartsWith('(') && text.EndsWith(')') ? text[1..^1].Trim() : text;
                if (Drawing.Typed(bare) is var (number, unit))
                {
                    var given = unit ?? (dimension == Dimension.Angle ? NumberUnit.Degree : dimension == Dimension.Length ? read.Bare : null);
                    if (given is not null && given.Dimension != dimension || dimension == Dimension.None && unit is not null)
                    {
                        return (null, where($"{word} needs {Parameter.Describe(dimension)}, and {text} isn't one."));
                    }

                    arguments.Add((word, Literal.Number(number, given)));
                }
                else if (read.Earlier.LastOrDefault(n => string.Equals(n.Name, bare, StringComparison.Ordinal) && (IsDimension(n) || !InSketchOnly(n))) is { } earlier)
                {
                    arguments.Add((word, new NodeReference(earlier.Id)));
                }
                else if (read.Resolve?.Invoke(bare, dimension) is { } found)
                {
                    arguments.Add((word, found));
                }
                else
                {
                    return (null, where($"there's no number called {bare} that the sketch can see, for {word}."));
                }

                continue;
            }

            if (kind == PatternLine && word == StepArgument)
            {
                // One copy's step along the way, a length: written as a size is, with its unit (step 20 mm).
                var text = w < words.Count ? words[w++] : "";
                if (w < words.Count && !text.Any(char.IsLetter) && words[w] is "mm" or "cm" or "m" or "in" or "ft")
                {
                    text += " " + words[w++];
                }

                if (Drawing.Typed(text) is not var (number, unit) || unit is not null && unit.Dimension != Dimension.Length)
                {
                    return (null, where($"step needs a length after it, one copy's step along the way the copies run, as in: {example} step {Core.Values.InWords.AsTyped("10 mm")}."));
                }

                arguments.Add((StepArgument, Literal.Number(number, unit ?? read.Bare)));
                continue;
            }

            if (word is "along" or "about" && HeldBy(kind) is { } held && (word == "along") == (held == "along") && w < words.Count)
            {
                var target = words[w++];
                var (entity, part) = target.Split('.') is [var e, var pt] ? (e, pt) : (target, null);
                if (IsAxis(entity))
                {
                    // Not yet (C20): a pattern's direction or centre is a line or a point of the drawing, the sketch's own
                    // axes only for its constraints and dimensions.
                    return (null, where($"{entity} is the sketch's own {(entity == XAxis ? "X" : "Y")} axis, which can't be a pattern's " +
                                        $"{(word == "along" ? "direction" : "centre")} yet: draw a construction line along it and name that."));
                }

                Argument? reference = entity == Origin && part is null ? SketchFrame.Origin
                    : entity.Contains('/', StringComparison.Ordinal) || entity.Contains('[', StringComparison.Ordinal) ? DerivedArgument(entity, part, read.Geometry)
                    : read.Geometry.TryGetValue(entity, out var id) ? part is null ? new NodeReference(id)
                        : new PathReference(new NodeReference(id), SchematiqList.Create<PathStep>(new NameStep(part)))
                    : null;
                if (reference is null)
                {
                    return (null, where($"there's no {(word == "along" ? "line" : "point")} called {target} above it."));
                }

                arguments.Add((held, reference));
                continue;
            }

            var choice = ChoicesOf[kind].FirstOrDefault(c => c.Options.Any(o => o.Key == word));
            if (choice.Name is not null && !(kind == PatternLine && word == "between"))
            {
                arguments.Add((choice.Name, new Literal(new ChoiceValue(word))));
                continue;
            }

            if (kind == PatternLine && word is "whole" or "between")
            {
                arguments.Add(("spacing-is", new Literal(new ChoiceValue(word))));
                continue;
            }

            return (null, where($"\"{word}\" isn't part of {kind}, as in: {example}."));
        }

        return (Node.Create(OperationOf(kind), 1, [.. arguments]).WithName(name), null);
    }

    // ----- What is held to derived geometry that isn't there

    /// <summary>Why a constraint or dimension held to derived geometry can't be added: the copy or the curve it names isn't
    /// made now, in words that say what there is.</summary>
    internal static string Gone(IReadOnlyList<SketchInput.Item> items, SketchInput.Item item, string entity)
    {
        var root = entity.Split('/')[0];
        var open = root.IndexOf('[', StringComparison.Ordinal);
        var rule = items.FirstOrDefault(i => i.IsDerived && i.Id == (open < 0 ? root : root[..open]));
        var held = item.Name ?? item.Kind;
        if (rule is null)
        {
            return $"{held} is held to {entity}, which isn't in the sketch: hold it to something that is, or delete it.";
        }

        if (open < 0 && rule.Kind != OffsetKind)
        {
            return $"{held} is held to {rule.Id} whole, which is a pattern: hold it to one copy, as {rule.Id}[1]/{rule.Of.FirstOrDefault() ?? "…"}.";
        }

        if (open < 0)
        {
            return $"{held} is held to {entity}, which {rule.Id} doesn't make now (it offsets {string.Join(", ", rule.Of)}): hold it to one of its curves, or delete it.";
        }

        var count = rule.Sizes.GetValueOrDefault("count") is { Typed: { } typed } ? NumberValue.Format(typed.Written.Number) : "its count";
        return $"{held} is held to {entity}, a copy {rule.Id} doesn't make now: its count is {count}, so its copies are 1 to {(count == "its count" ? "one less" : NumberValue.Format(double.Parse(count, CultureInfo.InvariantCulture) - 1))}. " +
               $"Give {rule.Id} a larger count, or hold {held} to a copy there is, or delete it.";
    }

    // ----- Its value

    // A pattern's or an offset's value, from a solution that holds its geometry: a pattern's, a list of every copy, what it
    // copies the first, each a group of what it copies by name (row[2].hole); an offset's, a group of its curves by the name
    // of what each offsets (wall.bottom). Inside another pattern's copy, every id is that copy's (prefix).
    private static Value DerivedValue(SketchInput.Item item, IReadOnlyList<SketchInput.Item> items, IReadOnlyDictionary<string, SketchEntity> solved, string prefix = "")
    {
        Value Of(string id) => solved.TryGetValue(id, out var e) ? Entity(e, null, id) : new GroupValue(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal));
        if (item.Kind == OffsetKind)
        {
            var tree = new Tree();
            var start = $"{prefix}{item.Id}/";
            foreach (var id in solved.Keys.Where(k => k.StartsWith(start, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            {
                tree.Insert(id[start.Length..].Split('/'), Of(id));
            }

            return tree.Value();
        }

        var copies = new List<Value>();
        for (var k = 0; k == 0 || solved.Keys.Any(id => id.StartsWith($"{prefix}{item.Id}[{k.ToString(CultureInfo.InvariantCulture)}]/", StringComparison.Ordinal)); k++)
        {
            var at = k == 0 ? prefix : $"{prefix}{item.Id}[{k.ToString(CultureInfo.InvariantCulture)}]/";
            var tree = new Tree();
            foreach (var source in item.Of)
            {
                if (items.FirstOrDefault(i => i.IsDerived && i.Id == source) is { } rule)
                {
                    tree.Insert([source], DerivedValue(rule, items, solved, at));
                }
                else
                {
                    tree.Insert(source.Split('/'), Of(k == 0 ? prefix + source : at + source));
                }
            }

            copies.Add(tree.Value());
        }

        return new ListValue(copies.ToSchematiqList());
    }

    // Groups and lists built from ids' parts: "row[2]" a list's item, anything else a group's name.
    private sealed class Tree
    {
        private readonly List<(string Name, object Child)> _named = [];

        public void Insert(IReadOnlyList<string> parts, Value value)
        {
            var part = parts[0];
            var open = part.IndexOf('[', StringComparison.Ordinal);
            var name = open < 0 ? part : part[..open];
            if (open < 0 && parts.Count == 1)
            {
                _named.Add((name, value));
                return;
            }

            if (_named.FirstOrDefault(n => n.Name == name).Child is not { } child)
            {
                child = open < 0 ? new Tree() : new SortedDictionary<int, Tree>();
                _named.Add((name, child));
            }

            var tree = child as Tree;
            if (child is SortedDictionary<int, Tree> list && int.TryParse(part[(open + 1)..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var k))
            {
                tree = list.TryGetValue(k, out var t) ? t : list[k] = new Tree();
            }

            if (parts.Count > 1)
            {
                tree?.Insert(parts.Skip(1).ToList(), value);
            }
        }

        public Value Value() => new GroupValue(_named.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, n) => d.SetItem(n.Name, n.Child switch
        {
            Value v => v,
            Tree t => t.Value(),
            SortedDictionary<int, Tree> list => new ListValue(Enumerable.Range(0, list.Count == 0 ? 0 : list.Keys.Max() + 1)
                .Select(i => list.TryGetValue(i, out var t) ? t.Value() : new GroupValue(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal))).ToSchematiqList()),
            _ => new GroupValue(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal)),
        })));
    }

    /// <summary>Whether an argument written in a sketch, followed through its numbers, reaches its geometry or constraints:
    /// worked out from its own solve, so it can't size anything in it.</summary>
    public static bool DependsOnSolve(Node sketch, Argument argument) => DependsOnSolve(NodesOf(sketch), argument);

    /// <summary>A pattern's or an offset's sizes that name something (a Number, a dimension, a sum): each to be worked out
    /// before the solve, as a dimension's value is (<see cref="Values"/>).</summary>
    public static IReadOnlyList<(NodeId Node, string Parameter, Argument Argument)> Sizes(Node sketch) =>
        [.. NodesOf(sketch).Where(IsDerived).SelectMany(n => SizesOf[KindOf(n.Operation)!]
            .Where(s => n.Arguments.GetValueOrDefault(s.Name) is { } a and not Literal and not Missing)
            .Select(s => (n.Id, s.Name, n.Arguments[s.Name])))];
}
