using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Short ways to write sheets in tests.</summary>
internal static class S
{
    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
    public static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
    public static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
    public static Literal Choice(string c) => new(new ChoiceValue(c));
    public static Literal Vector(double x, double y, double z) => new(new VectorValue(x, y, z));
    public static Above Up => Above.Instance;
    public static RowReference Ref(Row row) => new(row.Id);

    public static Row Row(string operation, params (string, Argument)[] arguments) => Sheets.Row.Create(operation, 1, arguments);

    public static Row Named(this Row row, string name) => row.WithName(name);

    public static Call Call(string operation, params (string, Argument)[] arguments) => new(operation, 1, Sheets.Row.Args(arguments));

    public static Row Box(double l, double w, double h) => Row("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h)));

    /// <summary>An inline selector of the shape above: edges or faces grouped along Z, the last group.</summary>
    public static Call TopOf(string selector, Argument shape) =>
        Call(selector, ("shape", shape), ("group", Choice("Z")), ("pick", Choice("last")));
}
