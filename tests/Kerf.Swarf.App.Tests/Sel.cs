using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Selectors in the app's tests (D4 of docs/format-4.md): reading the one a node holds, and giving a graph built in a
/// test what the app gives every graph it makes, each selector's record of what it selected when made, so a test that
/// counts warnings counts only the ones it is about.
/// </summary>
internal static class Sel
{
    /// <summary>The selector written into one of a node's inputs (a selector node's own is <c>select</c>).</summary>
    public static Selector In(Node node, string parameter = "edges") => Assert.IsType<Selector>(node.Arguments[parameter]);

    /// <summary>The shape a node's selector selects of: the one reference a fillet's solid is.</summary>
    public static Argument Of(Node node, string parameter = "edges") => In(node, parameter).Of;

    /// <summary>The steps a node's selector has, as the tools write them (<c>unset</c> for no rule).</summary>
    public static string Steps(Node node, string parameter = "edges") => Selectors.Text(Graph.Empty, null, In(node, parameter).Steps);

    /// <summary>Edges of a shape, by steps written as the tools write them; nothing remembered unless filled.</summary>
    public static Selector Edges(Argument of, string steps) => Selectors.Make(Selects.Edges, SelectorSteps.Parse(steps), of);

    /// <summary>Faces of a shape, by steps written as the tools write them.</summary>
    public static Selector Faces(Argument of, string steps) => Selectors.Make(Selects.Faces, SelectorSteps.Parse(steps), of);

    /// <summary>An axis taken from an edge or a face written in, and which way it points, as a pick is held.</summary>
    public static Call Pointing(Selector from, string points) => AxisWays.Written(from.Selects == Selects.Edges, from, AxisWays.Way(points));

    /// <summary>What a rule selects of a box standing on the XY plane, centred over the origin (as a Box node makes one,
    /// D13), as a selector remembers it, element by element (D6): what a test expects a selector of such a box to
    /// remember.</summary>
    public static Expectation Remembered(double length, double width, double height, string steps, Selects of = Selects.Edges) =>
        Selectors.Picked(Placement.At(new Kerf.Geometry.Point3D(0, 0, height / 2)) * (Kerf.Modeling.Part)new Kerf.Modeling.Box(length, width, height), of, SelectorSteps.Parse(steps))
        ?? throw new InvalidOperationException($"{steps} selects nothing of the box.");

    /// <summary>A node just added (the selected one) given a rule at once, in the same edit, as a maker choosing one of
    /// those offered: D7 chooses none for the maker. The top ones by default.</summary>
    public static AppState Ruled(AppState s, string steps = ".GroupBy(Axis.Z).Last()")
    {
        var node = s.Graph[s.Selected!.Value];
        if (node.Arguments.Select(a => (a.Key, a.Value as Selector)).FirstOrDefault(a => a.Item2 is { Steps: null }) is not ({ } name, { } selector))
        {
            return s; // nothing unchosen: a node that takes no selection, or one made from picks
        }

        var ruled = node.WithArgument(name, Selectors.Make(selector.Selects, SelectorSteps.Parse(steps), selector.Of));
        return s with { Graph = s.Graph.Replace(ruled) };
    }

    /// <summary>A graph with every selector that remembers nothing paid what it selects from the graph's own
    /// evaluation, as the store fills the app's (D6): a fill, never "remembering", which is the maker's own act.</summary>
    public static Task<Graph> Filled(Graph graph, Evaluator? evaluator = null) =>
        Selectors.Filled(graph, evaluator ?? new Evaluator(), TestContext.Current.CancellationToken);
}
