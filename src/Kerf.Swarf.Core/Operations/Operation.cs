using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// One of an operation's inputs (C11): its name, type and, for numbers, unit, default and range. The inspector, the
/// file and checking all read it; none keeps a list of its own.
/// </summary>
public sealed record Parameter(string Name, string DisplayName, ValueKind Kind)
{
    /// <summary>For a number: what it measures; null accepts any.</summary>
    public Dimension? Dimension { get; init; }

    /// <summary>The value a new node starts with; null if the user must give one.</summary>
    public Value? Default { get; init; }

    /// <summary>For a number: the smallest allowed; with <see cref="MinimumExclusive"/>, it must be more.</summary>
    public double? Minimum { get; init; }

    public bool MinimumExclusive { get; init; }

    public double? Maximum { get; init; }

    /// <summary>Whether a new node gives this parameter the node above (C7). At most one per operation.</summary>
    public bool TakesAbove { get; init; }

    /// <summary>Whether this yes-or-no is worked out (an if's condition, a Yes or no node's value), so the inspector
    /// gives it an expression's box, rather than a setting's tick box (docs/expressions.md, part 2).</summary>
    public bool Condition { get; init; }

    /// <summary>Whether an error may be given, rather than the node not running (C8: "is error" tests one).</summary>
    public bool AcceptsErrors { get; init; }

    /// <summary>For a choice: its options, in the order shown.</summary>
    public IReadOnlyList<string>? Choices { get; init; }

    public string Documentation { get; init; } = "";

    /// <summary>Whether it's used only for some of a choice's options: an extrusion's target only when it joins, cuts or
    /// intersects. Otherwise it isn't needed, shown, evaluated or exported.</summary>
    public UsedWhen? OnlyWhen { get; init; }

    /// <summary>For edges or faces: the selector a new node starts with (Kerf's steps), in place of the node above's top.
    /// A draft's faces start as the sides, which a draft tilts; the top can't be drafted about a plane it's parallel to.</summary>
    public string? DefaultSteps { get; init; }

    /// <summary>
    /// For a solid: a new node fills it with the solid its sketch came from, through a sketch placed on a face, as C22
    /// fills a target (a hole node's solid, from its points' sketch). Never a guess: if the sketch doesn't lead back to a
    /// solid, it's left for the maker.
    /// </summary>
    public bool FilledFromSketch { get; init; }

    /// <summary>Other kinds it takes as well as <see cref="Kind"/>: a selector's shape, a solid or a sketch (C20).</summary>
    public IReadOnlyList<ValueKind> AlsoAccepts { get; init; } = [];

    /// <summary>Whether a value of a kind can be given for it.</summary>
    public bool Accepts(ValueKind kind) => Kind == ValueKind.Any ? kind != ValueKind.Error : kind == Kind || AlsoAccepts.Contains(kind);

    /// <summary>Why a value doesn't suit this parameter, or null if it does.</summary>
    public string? Check(Value value)
    {
        if (AcceptsErrors && value is ErrorValue)
        {
            return null;
        }

        if (Kind == ValueKind.Any)
        {
            return value is ErrorValue ? $"{DisplayName} can't be an error." : null;
        }

        if (value.Kind != Kind && !AlsoAccepts.Contains(value.Kind))
        {
            var wanted = string.Join(" or ", AlsoAccepts.Prepend(Kind).Select(Describe));
            return $"{DisplayName} needs {wanted}, not {Describe(value.Kind)}.";
        }

        switch (value)
        {
            case NumberValue n:
                if (Dimension is { } d && n.Dimension != d)
                {
                    return $"{DisplayName} needs {Describe(d)}, not {Describe(n.Dimension)}.";
                }

                if (Minimum is { } min && (MinimumExclusive ? n.Number <= min : n.Number < min))
                {
                    return $"{DisplayName} must be {(MinimumExclusive ? "more than" : "at least")} {NumberValue.Format(min)}; it is {n.Summary}.";
                }

                if (Maximum is { } max && n.Number > max)
                {
                    return $"{DisplayName} must be at most {NumberValue.Format(max)}; it is {n.Summary}.";
                }

                if (!double.IsFinite(n.Number))
                {
                    return $"{DisplayName} must be a finite number.";
                }

                break;
            case ChoiceValue c when Choices is not null && !Choices.Contains(c.Choice):
                return $"{DisplayName} must be one of {string.Join(", ", Choices)}; it is \"{c.Choice}\".";
        }

        return null;
    }

    public static string Describe(ValueKind kind) => kind switch
    {
        ValueKind.Part => "a solid",
        ValueKind.Vector => "an offset",
        ValueKind.Sketch => "a sketch",
        ValueKind.Outline => "an outline",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Error => "an error",
        ValueKind.List => "a list",
        ValueKind.Object => "a group",
        ValueKind.Any => "a value",
        _ => "a " + kind.ToString().ToLowerInvariant(),
    };

    public static string Describe(Dimension dimension) => dimension switch
    {
        Values.Dimension.Length => "a length",
        Values.Dimension.Angle => "an angle",
        _ => "a plain number",
    };
}

/// <summary>A parameter used only when another, a choice, has one of these options.</summary>
public sealed record UsedWhen(string Choice, IReadOnlyList<string> Options);

/// <summary>
/// An operation (C11): a stable id and version, how it is shown, its typed parameters, how it evaluates and how it
/// is written as C#. Everything that lists operations (the toolbox, the inspector, files, export, help) reads these.
/// </summary>
public sealed class Operation
{
    /// <summary>The stable id, such as <c>part.box</c>; never reused for something else.</summary>
    public required string Id { get; init; }

    /// <summary>Raised when the meaning of the parameters changes, so older files can be migrated (C11, C13).</summary>
    public int Version { get; init; } = 1;

    public required string DisplayName { get; init; }

    public required string Category { get; init; }

    /// <summary>The icon's name in the app's icon set (Lucide, C16).</summary>
    public string Icon { get; init; } = "";

    public string Documentation { get; init; } = "";

    /// <summary>The start of names made for its nodes, as in <c>box1</c> (C7), and of C# identifiers (C9).</summary>
    public required string NameStem { get; init; }

    public required IReadOnlyList<Parameter> Parameters { get; init; }

    public required ValueKind Output { get; init; }

    /// <summary>
    /// Works out the result from checked inputs. Pure: the same inputs give the same result (C12). Kerf's failures
    /// come back as <see cref="ErrorValue"/>s, through <see cref="Results"/>; an exception is caught by the evaluator.
    /// </summary>
    public required Func<Inputs, Value> Evaluate { get; init; }

    /// <summary>The operation as a C# expression over its inputs' expressions (C9).</summary>
    public required Func<ExportInputs, string> Export { get; init; }

    public Parameter? Parameter(string name) => Parameters.FirstOrDefault(p => p.Name == name);

    /// <summary>Whether a node with these arguments uses a parameter (see <see cref="Operations.Parameter.OnlyWhen"/>).</summary>
    public bool Uses(Parameter parameter, IReadOnlyDictionary<string, Argument> arguments)
    {
        if (parameter.OnlyWhen is not { } when)
        {
            return true;
        }

        var choice = arguments.GetValueOrDefault(when.Choice) is Literal { Value: ChoiceValue given }
            ? given.Choice
            : (Parameter(when.Choice)?.Default as ChoiceValue)?.Choice;
        return choice is not null && when.Options.Contains(choice);
    }

    public override string ToString() => $"{Id} v{Version}";
}

/// <summary>An operation's checked inputs, by parameter name, with typed access.</summary>
public sealed class Inputs(IReadOnlyDictionary<string, Value> values)
{
    public Value this[string name] => values.TryGetValue(name, out var v) ? v : throw new KeyNotFoundException($"No input {name}.");

    public double Number(string name) => ((NumberValue)this[name]).Number;
    public string Text(string name) => ((TextValue)this[name]).Text;
    public string Choice(string name) => ((ChoiceValue)this[name]).Choice;
    public Part Part(string name) => ((PartValue)this[name]).Part;
    public Sketch Sketch(string name) => ((SketchValue)this[name]).Sketch;

    /// <summary>A solid or a sketch, for what works on either (selectors).</summary>
    public ModelShape Shape(string name) => this[name] switch
    {
        PartValue p => p.Part,
        SketchValue s => s.Sketch,
        var v => throw new InvalidCastException($"{name} is {v.Kind}, not a shape."),
    };
    public OutlineValue Outline(string name) => (OutlineValue)this[name];
    public VectorValue Vector(string name) => (VectorValue)this[name];
    public EdgesValue Edges(string name) => (EdgesValue)this[name];
    public FacesValue Faces(string name) => (FacesValue)this[name];
}

/// <summary>An operation's inputs as C# expressions, by parameter name, for export (C9).</summary>
public sealed class ExportInputs(IReadOnlyDictionary<string, string> expressions, IReadOnlyDictionary<string, Value>? literals = null)
{
    public string this[string name] => expressions.TryGetValue(name, out var e) ? e : throw new KeyNotFoundException($"No input {name}.");

    /// <summary>An input given as a literal (or its default), as a value rather than C#; null if it comes from a node.</summary>
    public Value? Literal(string name) => literals?.GetValueOrDefault(name);
}

/// <summary>Turns Kerf's results into values, and literals into C#.</summary>
public static class Results
{
    public static Value From(Result<Part> result) =>
        result.TryGetValue(out var part) ? new PartValue(part) : ErrorValue.From(result.Error!);

    /// <summary>A number as a C# double literal that reads back to the same double.</summary>
    public static string CSharp(double x)
    {
        var s = x.ToString("R", CultureInfo.InvariantCulture);
        return s.Contains('.') || s.Contains('E') ? s : s + ".0";
    }
}
