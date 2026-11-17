using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The operations the graph as a program needs (roadmap step 9, C8): arithmetic and comparison on numbers with units,
/// logic, lists and objects (built functionally, as loops build them), testing for an error, and Booleans of a whole
/// list. Each exports as plain C#; lists and objects as System.Collections.Immutable's.
/// </summary>
public static partial class BuiltIn
{
    // Properties, not fields: All (in BuiltIn.cs) is built while the class's statics are set, and the order of static
    // fields across a partial class's files isn't defined; a field here could still be null then.
    private static string[] Operators => ["+", "−", "×", "÷"];
    private static string[] Comparisons => ["<", "≤", "=", "≠", "≥", ">"];

    private static IEnumerable<Operation> Program() =>
    [
        Vector(), Calculate(), Compare(), Not(), Logic("logic.and", "And", "&&", (a, b) => a && b), Logic("logic.or", "Or", "||", (a, b) => a || b),
        IsError(), ListPush(), ListCount(),
        AllOf("op.union-all", "Union all", "squares-unite", "Joins every solid in a list to the shape.", (a, b) => a.Add(b), "Add"),
        AllOf("op.cut-all", "Cut all", "squares-subtract", "Cuts every solid in a list from the shape.", (a, b) => a.Subtract(b), "Subtract"),
    ];

    private static Parameter AnyNumber(string name, string display) => new(name, display, ValueKind.Number) { Default = new NumberValue(0, Dimension.None) };

    // ----- Numbers

    private static Operation Vector() => new()
    {
        Id = "value.vector", DisplayName = "Offset", Category = "Values", Icon = "move-3d", NameStem = "offset",
        Documentation = "An offset made of three lengths, which can come from other nodes: a loop's copies placed by its variable, say.",
        Parameters =
        [
            Length0("x", "X") with { Documentation = "The distance along X." },
            Length0("y", "Y") with { Documentation = "The distance along Y." },
            Length0("z", "Z") with { Documentation = "The distance along Z." },
        ],
        Output = ValueKind.Vector,
        Evaluate = i => new VectorValue(i.Number("x"), i.Number("y"), i.Number("z")),
        Export = e => $"new Vector3D({e["x"]}, {e["y"]}, {e["z"]})",
    };

    private static Parameter Length0(string name, string display) =>
        new(name, display, ValueKind.Number) { Dimension = Dimension.Length, Default = new NumberValue(0, Dimension.Length) };

    private static Operation Calculate() => new()
    {
        Id = "math.calculate", DisplayName = "Calculate", Category = "Values", Icon = "calculator", NameStem = "value",
        Documentation = "Adds, subtracts, multiplies or divides two numbers, keeping their units: a length and a length add to a length, " +
                        "a length times a plain number is a length, a length divided by a length is a plain number.",
        Parameters =
        [
            AnyNumber("a", "A") with { Documentation = "The first number." },
            ChoiceOf("operator", "Operator", Operators, "+") with { Documentation = "Add, subtract, multiply or divide." },
            AnyNumber("b", "B") with { Documentation = "The second number." },
        ],
        Output = ValueKind.Number,
        Evaluate = i => Arithmetic((NumberValue)i["a"], i.Choice("operator"), (NumberValue)i["b"]),
        Export = e => $"({e["a"]} {e["operator"] switch { "−" => "-", "×" => "*", "÷" => "/", var o => o }} {e["b"]})",
    };

    private static Value Arithmetic(NumberValue a, string op, NumberValue b)
    {
        static string Unit(Dimension d) => d switch { Dimension.Length => "a length", Dimension.Angle => "an angle", _ => "a plain number" };
        Dimension? dimension = op switch
        {
            "+" or "−" => a.Dimension == b.Dimension ? a.Dimension : null,
            "×" => a.Dimension == Dimension.None ? b.Dimension : b.Dimension == Dimension.None ? a.Dimension : null,
            _ => b.Dimension == Dimension.None ? a.Dimension : a.Dimension == b.Dimension ? Dimension.None : null,
        };
        if (dimension is not { } d)
        {
            var verb = op switch { "+" => "add", "−" => "subtract", "×" => "multiply", _ => "divide" };
            return new ErrorValue("swarf.units", $"Can't {verb} {Unit(a.Dimension)} and {Unit(b.Dimension)}: the result would have no unit Swarf knows.");
        }

        if (op == "÷" && b.Number == 0)
        {
            return new ErrorValue("swarf.divide-by-zero", "Can't divide by zero.");
        }

        var x = op switch { "+" => a.Number + b.Number, "−" => a.Number - b.Number, "×" => a.Number * b.Number, _ => a.Number / b.Number };
        return double.IsFinite(x) ? new NumberValue(x, d) : new ErrorValue("swarf.not-finite", "The result is too large to be a number.");
    }

    private static Operation Compare() => new()
    {
        Id = "math.compare", DisplayName = "Compare", Category = "Logic", Icon = "equal", NameStem = "test",
        Documentation = "Compares two numbers of the same unit: true or false, for an if or a loop's condition.",
        Parameters =
        [
            AnyNumber("a", "A") with { Documentation = "The first number." },
            ChoiceOf("comparison", "Comparison", Comparisons, "<") with { Documentation = "How the first number is compared with the second." },
            AnyNumber("b", "B") with { Documentation = "The second number, in the same kind of unit as the first." },
        ],
        Output = ValueKind.Boolean,
        Evaluate = i =>
        {
            var (a, b) = ((NumberValue)i["a"], (NumberValue)i["b"]);
            if (a.Dimension != b.Dimension)
            {
                return new ErrorValue("swarf.units", $"Can't compare {a.Summary} with {b.Summary}: their units differ.");
            }

            return new BooleanValue(i.Choice("comparison") switch
            {
                "<" => a.Number < b.Number,
                "≤" => a.Number <= b.Number,
                "=" => a.Number == b.Number,
                "≠" => a.Number != b.Number,
                "≥" => a.Number >= b.Number,
                _ => a.Number > b.Number,
            });
        },
        Export = e => $"({e["a"]} {e["comparison"] switch { "≤" => "<=", "=" => "==", "≠" => "!=", "≥" => ">=", var c => c }} {e["b"]})",
    };

    // ----- Logic

    private static Operation Not() => new()
    {
        Id = "logic.not", DisplayName = "Not", Category = "Logic", Icon = "toggle-left", NameStem = "test",
        Documentation = "True if the value is false, and false if it is true.",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Boolean) { Documentation = "The true or false value to turn round.", TakesAbove = true },
        ],
        Output = ValueKind.Boolean,
        Evaluate = i => new BooleanValue(!((BooleanValue)i["value"]).Boolean),
        Export = e => $"!{e["value"]}",
    };

    private static Operation Logic(string id, string name, string op, Func<bool, bool, bool> apply) => new()
    {
        Id = id, DisplayName = name, Category = "Logic", Icon = "toggle-right", NameStem = "test",
        Documentation = $"{name} of two true-or-false values.",
        Parameters =
        [
            new Parameter("a", "A", ValueKind.Boolean) { TakesAbove = true, Documentation = "The first true or false value." },
            new Parameter("b", "B", ValueKind.Boolean) { Default = new BooleanValue(true), Documentation = "The second true or false value." },
        ],
        Output = ValueKind.Boolean,
        Evaluate = i => new BooleanValue(apply(((BooleanValue)i["a"]).Boolean, ((BooleanValue)i["b"]).Boolean)),
        Export = e => $"({e["a"]} {op} {e["b"]})",
    };

    private static Operation IsError() => new()
    {
        Id = "value.is-error", DisplayName = "Is error", Category = "Logic", Icon = "circle-alert", NameStem = "failed",
        Documentation = "True if the value failed: an if can then try something else (C8, C10).",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Any)
            {
                Documentation = "The node to test: true if it failed.",
                TakesAbove = true,
                AcceptsErrors = true,
            },
        ],
        Output = ValueKind.Boolean,
        Evaluate = i => new BooleanValue(i["value"] is ErrorValue),
        Export = e => $"{e["value"]}.Failed", // the exporter wraps the tested node in an Attempt
    };

    // ----- Lists (C8): a list node's block makes one; push gives a new list with one more item (a loop's running list)

    private static Operation ListPush() => new()
    {
        Id = "list.push", DisplayName = "Push", Category = "Lists", Icon = "list-plus", NameStem = "list",
        Documentation = "The list with a value added at the end (a new list; the old one is unchanged).",
        Parameters =
        [
            new Parameter("list", "List", ValueKind.List)
            {
                Documentation = "The list to add to: the node above, unless another is chosen.",
                TakesAbove = true,
            },
            new Parameter("item", "Item", ValueKind.Any) { Documentation = "The value added at the end of the list." },
        ],
        Output = ValueKind.List,
        Evaluate = i => new ListValue(((ListValue)i["list"]).Items.Push(i["item"])),
        Export = e => $"{e["list"]}.Add({e["item"]})",
    };

    private static Operation ListCount() => new()
    {
        Id = "list.count", DisplayName = "Count", Category = "Lists", Icon = "hash", NameStem = "count",
        Documentation = "How many items a list has.",
        Parameters = [new Parameter("list", "List", ValueKind.List) { Documentation = "The list whose items are counted.", TakesAbove = true }],
        Output = ValueKind.Number,
        Evaluate = i => new NumberValue(((ListValue)i["list"]).Items.Count, Dimension.None),
        Export = e => $"(double){e["list"]}.Count",
    };

    // ----- Booleans of a whole list

    private static Operation AllOf(string id, string display, string icon, string documentation, Func<Part, Part, Result<Part>> apply, string method) => new()
    {
        Id = id, DisplayName = display, Category = "Booleans", Icon = icon, NameStem = display.Split(' ')[0].ToLowerInvariant(), Documentation = documentation,
        Parameters =
        [
            Solid("shape", "Shape", above: true) with
            {
                Documentation = method == "Add" ? "The solid the list's solids are joined to." : "The solid the list's solids are cut from.",
            },
            new Parameter("tools", "Tools", ValueKind.List)
            {
                Documentation = method == "Add" ? "A list of solids, each joined to the shape." : "A list of solids, each cut from the shape.",
            },
        ],
        Output = ValueKind.Part,
        Evaluate = i =>
        {
            var part = i.Part("shape");
            var items = ((ListValue)i["tools"]).Items;
            for (var n = 0; n < items.Count; n++)
            {
                if (items[n] is not PartValue tool)
                {
                    return new ErrorValue("swarf.wrong-argument", $"Tools must all be solids; item {n} is {items[n].Summary}.");
                }

                var result = Results.From(apply(part, tool.Part));
                if (result is not PartValue next)
                {
                    return result;
                }

                part = next.Part;
            }

            return new PartValue(part);
        },
        Export = e => $"{e["tools"]}.Cast<Part>().Aggregate({e["shape"]}, (a, b) => a.{method}(b).Value)",
    };
}
