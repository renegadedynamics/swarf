using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// What expressions are made of (docs/expressions.md): arithmetic and functions, each an operation only ever called
/// inline, in a tree of calls in an argument (as inline selectors are), so the evaluator, the dependencies, moves, the
/// file and the C# export treat an expression as they treat any call. Units are checked as Calculate checks them: a
/// length and a length add to a length, a length times a plain number is a length, a length over a length is plain.
/// A bare number (written without a unit) beside a length or an angle in + or − takes its unit (decision 4).
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The category of the operations expressions are made of: never offered as nodes.</summary>
    public const string ExpressionCategory = "Expressions";

    private static IEnumerable<Operation> Expressions() =>
    [
        Binary("math.add", "+", "+"), Binary("math.subtract", "−", "-"), Binary("math.multiply", "×", "*"), Binary("math.divide", "÷", "/"),
        Unary("math.negate", "negate", x => -x, "-{0}", keepsUnit: true),
        Pair("math.min", "min", Math.Min), Pair("math.max", "max", Math.Max),
        Unary("math.abs", "abs", Math.Abs, "Math.Abs({0})", keepsUnit: true),
        Unary("math.round", "round", x => Math.Round(x, MidpointRounding.AwayFromZero), "Math.Round({0}, MidpointRounding.AwayFromZero)", keepsUnit: true),
        Unary("math.floor", "floor", Math.Floor, "Math.Floor({0})", keepsUnit: true),
        Unary("math.ceil", "ceil", Math.Ceiling, "Math.Ceiling({0})", keepsUnit: true),
        Unary("math.sqrt", "sqrt", Math.Sqrt, "Math.Sqrt({0})", keepsUnit: false, takes: Dimension.None),
        Unary("math.sin", "sin", x => Math.Sin(x * Math.PI / 180), "Math.Sin({0} * Math.PI / 180)", keepsUnit: false, takes: Dimension.Angle),
        Unary("math.cos", "cos", x => Math.Cos(x * Math.PI / 180), "Math.Cos({0} * Math.PI / 180)", keepsUnit: false, takes: Dimension.Angle),
        Unary("math.tan", "tan", x => Math.Tan(x * Math.PI / 180), "Math.Tan({0} * Math.PI / 180)", keepsUnit: false, takes: Dimension.Angle),
        Unary("math.asin", "asin", x => Math.Asin(x) * 180 / Math.PI, "(Math.Asin({0}) * 180 / Math.PI)", keepsUnit: false, takes: Dimension.None, gives: Dimension.Angle),
        Unary("math.acos", "acos", x => Math.Acos(x) * 180 / Math.PI, "(Math.Acos({0}) * 180 / Math.PI)", keepsUnit: false, takes: Dimension.None, gives: Dimension.Angle),
        Unary("math.atan", "atan", x => Math.Atan(x) * 180 / Math.PI, "(Math.Atan({0}) * 180 / Math.PI)", keepsUnit: false, takes: Dimension.None, gives: Dimension.Angle),
        Atan2(), Pi(),
        Compare("math.less", "<", "<", (a, b) => a < b), Compare("math.at-most", "≤", "<=", (a, b) => a <= b || Near(a, b)),
        Compare("math.equal", "=", "==", Near), Compare("math.not-equal", "≠", "!=", (a, b) => !Near(a, b)),
        Compare("math.at-least", "≥", ">=", (a, b) => a >= b || Near(a, b)), Compare("math.greater", ">", ">", (a, b) => a > b),
        Both("math.and", "and", "&&", (a, b) => a && b), Both("math.or", "or", "||", (a, b) => a || b),
        Inline("math.not", "not", "Part of an expression: not x, true if x is false.", [new Parameter("a", "a", ValueKind.Boolean) { Documentation = "A yes or no." }],
            i => new BooleanValue(!((BooleanValue)i["a"]).Boolean), e => $"!{e["a"]}", ValueKind.Boolean),
    ];

    // Equal to within a billionth of their size: a sum's last bits shouldn't make 0.1 + 0.2 unequal to 0.3, or a length
    // worked out two ways differ (wrong must be loud: an equality that quietly fails is worse).
    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    // A comparison of two numbers of the same unit (a bare number beside a length or angle taking its unit, as in + and −).
    private static Operation Compare(string id, string symbol, string csharp, Func<double, double, bool> apply) => Inline(id, symbol,
        $"Part of an expression: A {symbol} B, true or false, of the same unit.", [Operand("a"), Operand("b"), Bare()],
        i =>
        {
            var (a, b) = ((NumberValue)i["a"], (NumberValue)i["b"]);
            var bare = i.Text("bare");
            (a, b) = (bare.Contains('a') && a.Dimension == Dimension.None ? a with { Dimension = b.Dimension } : a,
                      bare.Contains('b') && b.Dimension == Dimension.None ? b with { Dimension = a.Dimension } : b);
            return a.Dimension != b.Dimension
                ? new ErrorValue("swarf.units", $"Can't compare {Kind(a.Dimension)} with {Kind(b.Dimension)}: their units differ.")
                : new BooleanValue(apply(a.Number, b.Number));
        },
        // Equality to the same tolerance in C#.
        e => symbol is "=" or "≠"
            ? $"({(symbol == "≠" ? "!" : "")}(Math.Abs({e["a"]} - {e["b"]}) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs({e["a"]}), Math.Abs({e["b"]})))))"
            : symbol is "≤" or "≥"
                ? $"({e["a"]} {csharp} {e["b"]} || Math.Abs({e["a"]} - {e["b"]}) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs({e["a"]}), Math.Abs({e["b"]}))))"
                : $"({e["a"]} {csharp} {e["b"]})",
        ValueKind.Boolean);

    private static Operation Both(string id, string word, string csharp, Func<bool, bool, bool> apply) => Inline(id, word,
        $"Part of an expression: A {word} B, of two yes-or-nos.",
        [new Parameter("a", "a", ValueKind.Boolean) { Documentation = "A yes or no." }, new Parameter("b", "b", ValueKind.Boolean) { Documentation = "A yes or no." }],
        i => new BooleanValue(apply(((BooleanValue)i["a"]).Boolean, ((BooleanValue)i["b"]).Boolean)),
        e => $"({e["a"]} {csharp} {e["b"]})", ValueKind.Boolean);

    private static Operation Inline(string id, string name, string doc, IReadOnlyList<Parameter> parameters, Func<Inputs, Value> evaluate, Func<ExportInputs, string> export,
        ValueKind output = ValueKind.Number) => new()
    {
        Id = id, DisplayName = name, Category = ExpressionCategory, Icon = "calculator", NameStem = "value", Documentation = doc,
        Parameters = parameters, Output = output, Evaluate = evaluate, Export = export,
    };

    private static Parameter Operand(string name) => new(name, name, ValueKind.Number) { Documentation = "A number." };

    // Which operands were written as bare numbers ("a", "b", "ab", or nothing): set by the parser, so a bare number
    // beside a length in + or − is millimetres, while a plain number from a node isn't quietly made one.
    private static Parameter Bare() => new("bare", "Bare", ValueKind.Text) { Default = new TextValue(""), Documentation = "Which operands were written without a unit." };

    private static Operation Binary(string id, string symbol, string csharp) => Inline(id, symbol,
        $"Part of an expression: A {symbol} B, keeping their units.", [Operand("a"), Operand("b"), Bare()],
        i =>
        {
            var (a, b) = ((NumberValue)i["a"], (NumberValue)i["b"]);
            if (symbol is "+" or "−")
            {
                var bare = i.Text("bare");
                (a, b) = (bare.Contains('a') && a.Dimension == Dimension.None ? a with { Dimension = b.Dimension } : a,
                          bare.Contains('b') && b.Dimension == Dimension.None ? b with { Dimension = a.Dimension } : b);
            }

            return Arithmetic(a, symbol, b);
        },
        e => $"({e["a"]} {csharp} {e["b"]})");

    private static Operation Unary(string id, string name, Func<double, double> apply, string csharp, bool keepsUnit, Dimension takes = Dimension.None, Dimension gives = Dimension.None) =>
        Inline(id, name, $"Part of an expression: {name}(x).", [Operand("a")],
            i =>
            {
                var a = (NumberValue)i["a"];
                if (!keepsUnit && a.Dimension != takes)
                {
                    return new ErrorValue("swarf.units", $"{name} takes {Kind(takes)}, not {Kind(a.Dimension)}.");
                }

                var x = apply(a.Number);
                return double.IsFinite(x)
                    ? new NumberValue(x, keepsUnit ? a.Dimension : gives)
                    : new ErrorValue("swarf.not-finite", $"{name} of {a.Summary} isn't a number{(name is "sqrt" or "asin" or "acos" ? " (it's outside what it can take)" : "")}.");
            },
            e => string.Format(System.Globalization.CultureInfo.InvariantCulture, csharp, e["a"]));

    private static Operation Pair(string id, string name, Func<double, double, double> apply) => Inline(id, name,
        $"Part of an expression: {name}(a, b), of the same unit.", [Operand("a"), Operand("b")],
        i =>
        {
            var (a, b) = ((NumberValue)i["a"], (NumberValue)i["b"]);
            return a.Dimension != b.Dimension
                ? new ErrorValue("swarf.units", $"{name} takes two of the same kind, not {Kind(a.Dimension)} and {Kind(b.Dimension)}.")
                : new NumberValue(apply(a.Number, b.Number), a.Dimension);
        },
        e => $"Math.{char.ToUpperInvariant(name[0])}{name[1..]}({e["a"]}, {e["b"]})");

    private static Operation Atan2() => Inline("math.atan2", "atan2", "Part of an expression: atan2(y, x), the angle to the point (x, y).", [Operand("a"), Operand("b")],
        i =>
        {
            var (y, x) = ((NumberValue)i["a"], (NumberValue)i["b"]);
            return y.Dimension != x.Dimension
                ? new ErrorValue("swarf.units", $"atan2 takes two of the same kind, not {Kind(y.Dimension)} and {Kind(x.Dimension)}.")
                : new NumberValue(Math.Atan2(y.Number, x.Number) * 180 / Math.PI, Dimension.Angle);
        },
        e => $"(Math.Atan2({e["a"]}, {e["b"]}) * 180 / Math.PI)");

    private static Operation Pi() => Inline("math.pi", "pi", "Part of an expression: π.", [], _ => new NumberValue(Math.PI, Dimension.None), _ => "Math.PI");

    private static string Kind(Dimension d) => d switch { Dimension.Length => "a length", Dimension.Angle => "an angle", _ => "a plain number" };
}
