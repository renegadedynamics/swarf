using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>Selectors in the app (C14): making them as arguments, and describing their steps in words.</summary>
public static class Selectors
{
    public static string OperationOf(SelectorOf of) => of == SelectorOf.Edges ? "select.edges" : "select.faces";

    public static SelectorOf? OfOperation(string operation) => operation switch
    {
        "select.edges" => SelectorOf.Edges,
        "select.faces" => SelectorOf.Faces,
        _ => null,
    };

    public static SelectorOf Of(ValueKind kind) => kind == ValueKind.Faces ? SelectorOf.Faces : SelectorOf.Edges;

    /// <summary>The top ones, grouped along Z, the last group: a maker's usual first choice, and easy to change.</summary>
    public static SelectorSteps Top { get; } = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");

    /// <summary>A selector as an inline argument, of a solid, with what it selected when made (none: "").</summary>
    public static Call Inline(SelectorOf of, SelectorSteps steps, Argument shape, string fingerprint = "") =>
        new(OperationOf(of), 1, Node.Args(
            ("shape", shape), ("steps", new Literal(new TextValue(steps.ToString()))), ("fingerprint", new Literal(new TextValue(fingerprint)))));

    /// <summary>A new inline selector for a node's edges or faces, as the inspector's "A selector" makes it: the top
    /// ones of the node before it, by reference (D1 of docs/format-4.md), with what they select now remembered (C14).
    /// With no node before it, it has no solid to select from yet, and says so.</summary>
    public static Call New(AppState s, NodeId node, ValueKind kind)
    {
        var of = Of(kind);
        if (Tree.Before(s.Graph, node) is not { } before)
        {
            return new Call(OperationOf(of), 1, Node.Args(("steps", new Literal(new TextValue(Top.ToString()))), ("fingerprint", new Literal(new TextValue("")))));
        }

        var shape = new NodeReference(before);
        var fingerprint = Shown.SolidOf(s, node, shape) is { } input ? FingerprintOf(input.Part, of, Top) : "";
        return Inline(of, Top, shape, fingerprint);
    }

    /// <summary>The fingerprint of what some steps select from a solid (C14), as the selector stores it; empty if the
    /// steps select nothing or can't be applied, so the selector's own error shows instead.</summary>
    public static string FingerprintOf(ModelShape part, SelectorOf of, SelectorSteps steps)
    {
        try
        {
            return of == SelectorOf.Edges ? Fingerprint.Of(steps.Edges(part)).ToString() : Fingerprint.Of(steps.Faces(part)).ToString();
        }
        catch (SelectorException)
        {
            return "";
        }
    }

    /// <summary>A selector's steps, or null if its text can't be read (the node then shows Swarf's error).</summary>
    public static SelectorSteps? StepsOf(IReadOnlyDictionary<string, Argument> arguments)
    {
        var text = arguments.TryGetValue("steps", out var a) && a is Literal { Value: TextValue t } ? t.Text : "";
        try
        {
            return SelectorSteps.Parse(text);
        }
        catch (SelectorException)
        {
            return null;
        }
    }

    /// <summary>Steps in words: "top edges", "edges › parallel to Z › the last group along X", "edges 3, 7 (by number)".</summary>
    public static string Describe(SelectorSteps? steps, SelectorOf of)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        if (steps is null)
        {
            return $"{what} (a selector Swarf can't read)";
        }

        if (steps.Numbers is { } numbers)
        {
            return $"{what} {string.Join(", ", numbers)} (by number)";
        }

        switch (steps.Steps)
        {
            case []:
                return $"all {what}";
            case [Selector.GroupByAxis { Index: -1 } g] when g.Axis.Equals(Axis.Z):
                return $"top {what}";
            case [Selector.GroupByAxis { Index: 0 } g] when g.Axis.Equals(Axis.Z):
                return $"bottom {what}";
        }

        return string.Join(" › ", new[] { what }.Concat(steps.Steps.Select(Describe)));
    }

    public static string Describe(Selector.Step step) => step switch
    {
        Selector.OfGeomType t => t.GeomType switch
        {
            GeomType.Line => "straight",
            GeomType.Circle => "circles",
            GeomType.Plane => "flat",
            _ => t.GeomType.ToString().ToLowerInvariant(),
        },
        Selector.ParallelTo p => $"parallel to {AxisName(p.Axis)}",
        Selector.GroupByAxis g => $"{Ordinal(g.Index)} along {AxisName(g.Axis)}",
        Selector.GroupByKey k => (k.Key, k.Index) switch
        {
            (ShapeKey.Length, 0) => "shortest",
            (ShapeKey.Length, -1) => "longest",
            (ShapeKey.Area, 0) => "smallest",
            (ShapeKey.Area, -1) => "largest",
            (ShapeKey.Radius, 0) => "smallest radius",
            (ShapeKey.Radius, -1) => "largest radius",
            _ => $"{Ordinal(k.Index)} by {k.Key.ToString().ToLowerInvariant()}",
        },
        _ => step.ToString(),
    };

    public static string AxisName(Axis axis) => axis.Equals(Axis.X) ? "X" : axis.Equals(Axis.Y) ? "Y" : axis.Equals(Axis.Z) ? "Z" : axis.ToString();

    /// <summary>A group index in words: 0 "the first", -1 "the last", 2 "the 3rd", -2 "the 2nd from last".</summary>
    public static string Ordinal(int index) => index switch
    {
        0 => "the first",
        -1 => "the last",
        > 0 => $"the {Nth(index + 1)}",
        _ => $"the {Nth(-index)} from last",
    };

    private static string Nth(int n) => n.ToString(CultureInfo.InvariantCulture) + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
