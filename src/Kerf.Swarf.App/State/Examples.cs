using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.State;

/// <summary>Example sheets, to open from the palette and to test and take screenshots with.</summary>
public static class Examples
{
    /// <summary>A bracket: a plate with rounded corners, a boss with a bore, a slot, and the boss's top edges rounded.</summary>
    public static Sheet Bracket()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string c) => new(new ChoiceValue(c));
        static Row Row(string operation, params (string, Argument)[] arguments) => Core.Sheets.Row.Create(operation, 1, arguments);
        static Call Edges(params (string, Argument)[] arguments) => new("select.edges", 1, Core.Sheets.Row.Args([("shape", Above.Instance), .. arguments]));
        var up = Above.Instance;

        var plate = Row("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8))).WithName("plate");
        var corners = Row("op.fillet", ("shape", up), ("edges", Edges(("parallel", Choice("Z")))), ("radius", Mm(6)));
        var boss = Row("part.cylinder", ("radius", Mm(13)), ("height", Mm(14))).WithName("boss");
        var raised = Row("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, 0, 7))));
        var body = Row("op.union", ("shape", new RowReference(corners.Id)), ("tool", new RowReference(raised.Id)));
        var bore = Row("part.cylinder", ("radius", Mm(7)), ("height", Mm(60))).WithName("bore");
        var bored = Row("op.cut", ("shape", new RowReference(body.Id)), ("tool", new RowReference(bore.Id)));
        var rounded = Row("op.fillet", ("shape", up), ("edges", Edges(("group", Choice("Z")), ("pick", Choice("last")))), ("radius", Mm(1.5)));
        var slot = Row("part.box", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20))).WithName("slot");
        var placed = Row("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, -18, 0))));
        var bracket = Row("op.cut", ("shape", new RowReference(rounded.Id)), ("tool", new RowReference(placed.Id))).WithName("bracket");
        return Sheet.Of(plate, corners, boss, raised, body, bore, bored, rounded, slot, placed, bracket);
    }
}
