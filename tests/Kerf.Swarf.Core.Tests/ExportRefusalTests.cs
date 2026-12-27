using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Where the graph refuses, the exported code throws Swarf's own refusal with the graph's code and words (C9): the cases
/// the roadmap recorded, each said in full here, beside the sweep that checks every kept file by its code.
/// </summary>
public sealed class ExportRefusalTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Graph Kept(string file) => GraphFile.Read(File.ReadAllText(Path.Combine(ExportSweep.Root(), file)));

    // The graph's failure (its cause's, where it is "not run") and what the exported code threw.
    private static async Task<(ErrorValue Graph, Exception Code)> Both(Graph graph)
    {
        var failed = Assert.IsType<ErrorValue>(ExportSweep.Expected(graph, await new Evaluator().Evaluate(graph, Token)));
        var thrown = Assert.IsAssignableFrom<Exception>(ExportSweep.Build([CSharpExport.Export(graph)])[0]);
        return (failed, thrown);
    }

    private static void SameRefusal(ErrorValue graph, Exception code)
    {
        Assert.Equal("Refused", code.GetType().Name);
        Assert.Equal(graph.Code, ExportSweep.CodeOf(code));
        // A failure in a function's body is said by the graph "In Drill: …", where the call is; the code throws it in the
        // body, its words the node's own.
        var words = graph.Within is not null && graph.Message.IndexOf(": ", StringComparison.Ordinal) is var colon and > 0 && graph.Message.StartsWith("In ", StringComparison.Ordinal)
            ? graph.Message[(colon + 2)..]
            : graph.Message;
        Assert.Equal(words, code.GetType().GetProperty("Said")!.GetValue(code));
        Assert.Equal(graph.Try ?? "", code.GetType().GetProperty("Try")!.GetValue(code));
    }

    [Fact]
    public async Task An_intersection_that_leaves_nothing_is_refused_in_the_code_as_in_the_graph()
    {
        var (graph, code) = await Both(Kept("problems/empty-intersection.swarf"));
        Assert.Equal(Operations.BuiltIn.EmptyIntersection, graph.Code);
        SameRefusal(graph, code);
    }

    [Fact]
    public async Task An_intersection_with_every_tool_off_is_refused_in_the_code_as_in_the_graph()
    {
        // The cylinder suppressed, and both moves of it in the list of tools off with it, handing nothing on: the tool is
        // an empty list, which the graph refuses, never the whole target passed through (the reviewer's 100,000 mm³).
        var kept = Kept("forms/intersect-a-list-of-tools.swarf");
        var cylinder = kept.Nodes.Single(n => n.Operation == "part.cylinder");
        var (graph, code) = await Both(kept.Replace(cylinder with { Suppressed = true }));
        Assert.Equal(Operations.BuiltIn.EmptyIntersection, graph.Code);
        SameRefusal(graph, code);
    }

    [Theory]
    [InlineData("problems/hole-kind-not-an-option.swarf")]
    [InlineData("problems/hole-kind-not-a-choice.swarf")]
    public async Task A_choice_that_isnt_one_compiles_and_throws_the_graphs_error(string file)
    {
        // A key no option has, given to a function's choice; a number given where a choice goes: the code compiles, and
        // throws where the node fails, with its code and words.
        var (graph, code) = await Both(Kept(file));
        Assert.Equal("swarf.wrong-argument", graph.Code);
        SameRefusal(graph, code);
    }

    [Theory]
    [InlineData("problems/hole-kind-not-an-option.swarf")]
    [InlineData("problems/hole-kind-not-a-choice.swarf")]
    public async Task With_any_step_off_a_choice_that_isnt_one_still_compiles(string file)
    {
        var kept = Kept(file);
        foreach (var node in kept.EveryNode().Where(n => HandingOn.CanSuppress(kept, n.Id)))
        {
            var off = kept.Replace(node with { Suppressed = true });
            var expected = ExportSweep.Expected(off, await new Evaluator().Evaluate(off, Token));
            string program;
            try
            {
                program = CSharpExport.Export(off);
            }
            catch (ExportException e) when (expected is null && e.Code == ExportException.Nothing)
            {
                continue; // every node off: nothing to export, as the graph gives nothing
            }

            Assert.True(ExportSweep.Same(expected, ExportSweep.Build([program])[0], out var why), $"{node.Name ?? node.Operation} off: {why}");
        }
    }

    // A graph whose Build takes one parameter, "size", of the given value and dimension, used by the node made of it.
    private static Graph Driven(double size, Dimension dimension, Func<Node, Node[]> made)
    {
        var kind = dimension switch { Dimension.Length => "length", Dimension.Angle => "angle", _ => "number" };
        var parameter = Node("value.number", ("value", new Literal(new NumberValue(size, dimension))), ("kind", Choice(kind))).Named("size") with { IsParameter = true };
        return Linked([parameter, .. made(parameter)]);
    }

    [Theory]
    [InlineData(-5.0)]
    [InlineData(0.0)]
    [InlineData(double.NaN)]
    public async Task A_parameter_the_app_refuses_is_refused_where_the_code_runs_in_the_apps_words(double length)
    {
        // Build(size: -5) is where a maker needs the app's words, not Kerf's.
        var (graph, code) = await Both(Driven(length, Dimension.Length, p => [Node("part.box", ("length", Ref(p)), ("width", Mm(20)), ("height", Mm(10)))]));
        Assert.Equal("swarf.wrong-argument", graph.Code);
        SameRefusal(graph, code);
    }

    [Fact]
    public async Task A_fillet_radius_of_0_worked_out_is_refused_as_the_app_refuses_it()
    {
        var (graph, code) = await Both(Driven(0, Dimension.Length, p => [Box(30, 20, 10), Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Ref(p)))]));
        SameRefusal(graph, code);
    }

    [Theory]
    [InlineData(2.5, "swarf.whole-number")]
    [InlineData(0.0, "swarf.wrong-argument")]
    public async Task A_patterns_count_that_isnt_one_is_refused_never_rounded(double count, string refused)
    {
        // A count of 2.5 gave two copies in the code, in silence; the app refuses it.
        var (graph, code) = await Both(Driven(count, Dimension.None, p => [Box(10, 10, 10), Node("op.pattern-line", ("shape", Up), ("count", Ref(p)), ("spacing", Mm(20)))]));
        Assert.Equal(refused, graph.Code);
        SameRefusal(graph, code);
    }

    [Theory]
    [InlineData(1.0, "swarf.pattern-one")]
    [InlineData(3.0, "swarf.pattern-same")]
    public async Task A_patterns_warnings_are_kept_where_the_code_runs(double count, string warning)
    {
        // A step of 0 lands every copy on the solid; a count of 1 makes none: the app warns, and so does the code.
        var graph = Driven(count, Dimension.None, p => [Box(10, 10, 10), Node("op.pattern-line", ("shape", Up), ("count", Ref(p)), ("spacing", Mm(0)))]);
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.Contains(warning, ExportSweep.Warned(results));
        var kept = new List<IReadOnlyList<string>>();
        Assert.IsAssignableFrom<Kerf.Modeling.Part>(ExportSweep.Build([CSharpExport.Export(graph)], kept)[0]);
        Assert.Contains(warning, kept[0]);
    }

    [Fact]
    public async Task A_revolve_that_makes_no_volume_is_refused_in_the_code_too()
    {
        // The app says which plane the axis is square to; the code, which is given the axis worked out, says what came of it.
        var (graph, code) = await Both(Linked(Disc(5), Node("op.revolve", ("sketch", Up), ("axis", AxisOf("Z")), ("angle", Deg(360)))));
        Assert.Equal(Operations.BuiltIn.NoVolume, graph.Code);
        Assert.Equal("Refused", code.GetType().Name);
        Assert.Equal(graph.Code, ExportSweep.CodeOf(code));
        Assert.Equal("Revolve made a solid with no volume.", code.GetType().GetProperty("Said")!.GetValue(code));
    }

    /// <summary>
    /// The app's checks the exported code doesn't make yet, which it passes in silence or in Kerf's words (C9's list, by
    /// harm): each pinned as a known fault of 22 November 2026, so this fails once the code makes the check, and the case
    /// is taken off.
    /// </summary>
    [Theory]
    [InlineData("swarf.units", "a Number of lengths given an angle")]
    [InlineData("swarf.axis-crosses", "a sketch turned about an axis it crosses")]
    [InlineData("swarf.hole-size", "a counterbore whose head is narrower than its hole")]
    [InlineData("swarf.sketch-points", "a sketch with a point cut from a sketch")]
    [InlineData("swarf.sketch-open-curves", "a sketch with an open line cut from a sketch")]
    public async Task Known_fault_the_code_doesnt_make_the_apps_check(string refused, string which)
    {
        var graph = which switch
        {
            "a Number of lengths given an angle" => Linked(Node("value.number", ("value", Deg(30)), ("kind", Choice("length"))), Node("part.box", ("length", Up), ("width", Mm(10)), ("height", Mm(10)))),
            "a sketch turned about an axis it crosses" => Linked(Rect(20, 10), Node("op.revolve", ("sketch", Up), ("axis", AxisOf("Y")), ("angle", Deg(360)))),
            "a counterbore whose head is narrower than its hole" => Narrowed(Kept("holes/counterbored-custom.swarf")),
            "a sketch with a point cut from a sketch" => CutFromAPlate("\npoint p (1, 1)"),
            _ => CutFromAPlate("\nline l (20, 20) (25, 25)"),
        };
        var expected = ExportSweep.Expected(graph, await new Evaluator().Evaluate(graph, Token));
        Assert.Equal(refused, Assert.IsType<ErrorValue>(expected).Code);
        Assert.False(ExportSweep.Same(expected, ExportSweep.Build([CSharpExport.Export(graph)])[0], out var why),
            $"{which}: the code now refuses as the app does; take it off the known faults (C9, the roadmap).");
    }

    // The kept counterbore with its head made narrower than its hole, which the app refuses.
    private static Graph Narrowed(Graph kept)
    {
        var hole = kept.Nodes.Single(n => n.Operation == "op.hole");
        return kept.Replace(hole.WithArgument("head", Mm(4)));
    }

    // A square sketch, with more drawn in it, cut from a larger one.
    private static Graph CutFromAPlate(string more)
    {
        var plate = Rect(30, 20);
        var tool = Sketch(Sketching.Starters.Rectangle(10, 10) + more);
        return Linked(plate, tool, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(tool))));
    }
}
