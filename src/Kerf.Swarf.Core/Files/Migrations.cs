using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Files;

/// <summary>
/// Brings rows written by an older version of an operation up to its current version (C11, C13), as a file is read,
/// so the evaluator only ever sees current rows. Each upgrade keeps the row's meaning exactly; one that couldn't would
/// be an error in the file, not a quiet change.
/// </summary>
public static class Migrations
{
    public static Row Upgrade(Row row)
    {
        var (version, arguments) = Upgrade(row.Operation, row.Version, row.Arguments);
        return row with { Version = version, Arguments = arguments };
    }

    private static (int Version, ISchematiqDictionary<string, Argument> Arguments) Upgrade(string operation, int version, ISchematiqDictionary<string, Argument> arguments)
    {
        // Inline calls first, wherever they are.
        foreach (var (name, argument) in arguments.ToList())
        {
            if (argument is Call c)
            {
                var (v, a) = Upgrade(c.Operation, c.Version, c.Arguments);
                arguments = arguments.SetItem(name, c with { Version = v, Arguments = a });
            }
        }

        if (operation is "select.edges" or "select.faces" && version == 1)
        {
            return (BuiltIn.SelectorVersion, SelectorFrom1(operation, arguments));
        }

        return (version, arguments);
    }

    /// <summary>Selectors 1 → 2: the four choices (type, parallel to, group along, group to take) become Kerf's steps.</summary>
    private static ISchematiqDictionary<string, Argument> SelectorFrom1(string operation, ISchematiqDictionary<string, Argument> arguments)
    {
        string Choice(string name, string fallback)
        {
            if (!arguments.TryGetValue(name, out var a))
            {
                return fallback;
            }

            return a is Literal { Value: ChoiceValue c }
                ? c.Choice
                : throw new SheetFileException($"A version 1 {operation} has a \"{name}\" that isn't a choice; it can't be upgraded.");
        }

        var type = Choice("type", "any");
        var parallel = Choice("parallel", "none");
        var group = Choice("group", "none");
        var pick = Choice("pick", "last");
        var steps = "";
        if (type != "any")
        {
            steps += type switch
            {
                "line" => ".Where(GeomType.Line)",
                "circle" => ".Where(GeomType.Circle)",
                "plane" => ".Where(GeomType.Plane)",
                "cylinder" => ".Where(GeomType.Cylinder)",
                _ => throw new SheetFileException($"A version 1 {operation} has the type \"{type}\", which it never had."),
            };
        }

        if (parallel != "none")
        {
            steps += $".ParallelTo(Axis.{Axis(parallel, operation)})";
        }

        if (group != "none")
        {
            steps += $".GroupBy(Axis.{Axis(group, operation)}).{(pick == "first" ? "First" : "Last")}()";
        }

        var upgraded = SchematiqDictionary.Empty<string, Argument>().SetItem("steps", new Literal(new TextValue(steps)));
        return arguments.TryGetValue("shape", out var shape) ? upgraded.SetItem("shape", shape) : upgraded;
    }

    private static string Axis(string name, string operation) =>
        name is "X" or "Y" or "Z" ? name : throw new SheetFileException($"A version 1 {operation} has the axis \"{name}\", which isn't X, Y or Z.");
}
