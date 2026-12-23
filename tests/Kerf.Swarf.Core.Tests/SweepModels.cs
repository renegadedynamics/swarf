using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The export sweep's own models, beside the kept files (<see cref="ExportSweepTests"/>): what the kept files don't reach
/// and an exporter's slip would pass by there (the review of 22 November 2026): a list taken by place with every item on,
/// so its items reversed or one dropped shows; and a function called with an input left out, so its default is the
/// method's, and with it given.
/// </summary>
internal static class SweepModels
{
    private static PathReference At(Argument root, int place) => new(root, SchematiqList.Create<PathStep>(new IndexStep(place)));

    public static IEnumerable<(string Label, Graph Graph)> All()
    {
        // Unequal solids, each taken by its place: the first cut by the second and by a pin moved off centre, and the pin as it was joined.
        var slab = Box(30, 30, 10);
        var post = Box(10, 10, 40);
        var pinBox = Box(4, 4, 40);
        var pin = Node("op.move", ("shape", Up), ("by", Vector(10, 0, 0)));
        var parts = Node("value.list").Named("parts").WithBlocks(Block.Of("items", slab, post, pinBox, pin));
        var first = Node("op.cut", ("target", At(Ref(parts), 0)), ("tool", At(Ref(parts), 1)));
        var second = Node("op.cut", ("target", Up), ("tool", At(Ref(parts), 3)));
        var third = Node("op.join", ("target", Up), ("tool", At(Ref(parts), 2)));
        yield return ("sweep/a list taken by place", Linked(parts, first, second, third));

        // A function whose input has a default: called with it left out, the method's default; and with it given.
        var plate = Node("part.box", ("length", new Input("length")), ("width", Mm(10)), ("height", Mm(5)));
        var function = new Function("fn.plate", "Plate",
            SchematiqList.Create(new FunctionInput("length", ValueKind.Number, Dimension.Length, Mm(30))), Body(plate));
        var left = Graphs.Node.Create("fn.plate", 1);
        yield return ("sweep/a function's default, left out", Linked(left) with { Functions = SchematiqList.Create(function) });
        var given = Graphs.Node.Create("fn.plate", 1, ("length", Mm(45)));
        yield return ("sweep/a function's default, given", Linked(given) with { Functions = SchematiqList.Create(function) });
    }
}
