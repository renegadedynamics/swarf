using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The operations the graph as a program needs (roadmap step 9, C8): vectors, lists and groups (built functionally, as
/// loops build them), and testing for an error. Arithmetic, comparisons and logic are
/// expressions (BuiltIn.Expressions), written in any number or condition. Each exports as plain C#; lists and groups as System.Collections.Immutable's.
/// </summary>
public static partial class BuiltIn
{
    private static IEnumerable<Operation> Program() =>
    [
        // Union all and Cut all are Join and Cut with a list for their tool (D12 of docs/format-4.md).
        Vector(), IsError(), ListPush(), ListCount(),
    ];

    // ----- Numbers

    private static Operation Vector() => new()
    {
        Id = "value.vector", DisplayName = "Vector", Category = "Values", Icon = "move-3d", NameStem = "vector",
        Documentation = "A vector made of three lengths, which can come from other nodes: a loop's copies placed by its variable, say.",
        Parameters =
        [
            Length0("x", "X") with { Documentation = "The distance along X." },
            Length0("y", "Y") with { Documentation = "The distance along Y." },
            Length0("z", "Z") with { Documentation = "The distance along Z." },
        ],
        Output = ValueKind.Vector,
        Chain = Chain.None,
        Evaluate = i => new VectorValue(i.Number("x"), i.Number("y"), i.Number("z")),
        Export = e => $"new Vector3D({e["x"]}, {e["y"]}, {e["z"]})",
    };

    private static Parameter Length0(string name, string display) =>
        new(name, display, ValueKind.Number) { Dimension = Dimension.Length, Default = new NumberValue(0, Dimension.Length) };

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

    // ----- Logic

    // Errors are values (C10), so an if can test one and try something else (C8).
    private static Operation IsError() => new()
    {
        Id = "value.is-error", DisplayName = "Is error", Category = "Logic", Icon = "circle-alert", NameStem = "failed",
        Documentation = "True if the value failed: an if can then try something else.",
        Parameters =
        [
            new Parameter("value", "Value", ValueKind.Any)
            {
                Documentation = "The node to test: true if it failed.",
                AcceptsErrors = true,
            },
        ],
        Output = ValueKind.Boolean,
        Chain = Chain.Leads("value", carriesOn: null),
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
                KeepsItems = true,
                Documentation = "The list to add to: in a loop that builds one, the loop itself, for its running list.",
            },
            new Parameter("item", "Item", ValueKind.Any) { Documentation = "The value added at the end of the list." },
        ],
        Output = ValueKind.List,
        Chain = Chain.Leads("list", carriesOn: "list"),
        // The same list with one more, so with what it was made without.
        Evaluate = i =>
        {
            var list = (ListValue)i["list"];
            return new ListValue(list.Items.Push(i["item"])) { LeftOut = list.LeftOut };
        },
        Export = e => e.LeftOut("list") is null ? $"{e["list"]}.Add({e["item"]})" : $"Lists.Push({e["list"]}, {e["item"]})",
    };

    private static Operation ListCount() => new()
    {
        Id = "list.count", DisplayName = "Count", Category = "Lists", Icon = "hash", NameStem = "count",
        Documentation = "How many items a list has.",
        Parameters = [new Parameter("list", "List", ValueKind.List) { KeepsItems = true, Documentation = "The list whose items are counted." }],
        Output = ValueKind.Number,
        Chain = Chain.Leads("list", carriesOn: null),
        Evaluate = i => new NumberValue(((ListValue)i["list"]).Items.Count, Dimension.None),
        Export = e => $"(double){e["list"]}.Count",
    };
}
