using Kerf.Modeling;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Every surface outside a node keeps and says Kerf's warnings (warnings PR B): the export, Check fit, the print checks,
/// the assistants' describe and check, and the command line. A volume's warning is kept with its figure (Volumes), raised
/// here by a rule for a size no other test uses, as Kerf raises one into whatever is open where the measure runs; a Move
/// after the box says nothing of it (its figure is the box's, kept), so only the surfaces can say it. What a box or a turn
/// would raise (nothing today, in Kerf) is raised by <see cref="KerfSeam.Raising"/> in each taking.
/// </summary>
public sealed class SurfaceWarningsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-surface-warnings-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    // A code Swarf's table doesn't know, so it is said plainly, with Kerf's code and words.
    private static Diagnostic Warning(string words) => Diagnostic.Warning(new DiagnosticCode("measurement.surface-test"), words);

    // A box of a size no other test makes, whose volume's measure warns as Kerf would, and the box's node.
    private static Node WarnedBox(string name, double length, string words)
    {
        // On this flow and those it starts (the evaluation, the tools), so no other test's solids are touched.
        Volumes.WarnsWhen.Value = (shape => shape.Shape.Bounds() is var b && !b.IsEmpty && Math.Abs(b.Size.X - length) < 1e-9 && Math.Abs(b.Size.Y - 3.17) < 1e-9,
                                   [Warning(words)]);

        return Op("part.box", name, ("length", Mm(length)), ("width", Mm(3.17)), ("height", Mm(2.9)));
    }

    // The box moved: the graph's result, whose figure is the box's own, kept, so the Move says nothing of its warning.
    private static Graph Moved(Node box) => Graph.Of(box, Op("op.move", "moved", ("shape", new NodeReference(box.Id)), ("by", Literals.Vector(5, 0, 0))));

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    private static int Times(string text, string words) => text.Split(words).Length - 1;

    [Fact]
    public async Task The_move_says_nothing_of_the_boxs_warning_and_an_export_of_it_says_it_once()
    {
        const string words = "The surfaces' box measure warned (export).";
        var box = WarnedBox("box", 31.71, words);
        var state = await Worked(Moved(box));
        var move = state.Graph.Nodes[^1];
        Assert.Contains(state.ResultOf(box.Id)!.Warnings, w => w.Detail == words); // the box's node measured it: its own
        Assert.Empty(state.ResultOf(move.Id)!.Warnings); // the Move only read it (PR A)

        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf })
        {
            var file = Exports.Write(state, format, cancellationToken: Token);
            Assert.Single(file.Warnings, w => w.Detail == words);
        }
    }

    [Fact]
    public async Task What_a_box_or_a_turn_would_raise_in_an_export_is_said_with_the_file()
    {
        var state = await Worked(Graph.Of(Op("part.box", "plain", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)))));
        using (KerfSeam.Raising(Warning("Raised as a box would (export).")))
        {
            var file = Exports.Write(state, ShapeFormat.Stl, cancellationToken: Token);
            var said = Assert.Single(file.Warnings, w => w.Detail == "Raised as a box would (export).");
            Assert.Equal("measurement.surface-test", said.Code);
            Assert.StartsWith("Kerf warns about this export.", said.Message, StringComparison.Ordinal);
            var step = Exports.Write(state, ShapeFormat.Step, cancellationToken: Token);
            Assert.Single(step.Warnings, w => w.Detail == "Raised as a box would (export).");
        }
    }

    [Fact]
    public async Task Check_fit_says_an_overlaps_volume_warning_and_what_else_Kerf_raised_once_each()
    {
        const string words = "The surfaces' box measure warned (fit).";
        var a = WarnedBox("a", 31.72, words);
        var b = WarnedBox("b", 31.72, words);
        var list = Op(Flow.List, "parts").WithBlocks(Block.Of("items", [a, Op("op.move", "b_at", ("shape", new NodeReference(b.Id)), ("by", Literals.Vector(5, 0, 0)))]));
        var state = await Worked(Graph.Of(b, list));
        using (KerfSeam.Raising(Warning("Raised as a box would (fit).")))
        {
            var report = FitChecks.Run(state, 0.2, cancellationToken: Token);
            var text = FitChecks.Text(report, id => id.Value);
            Assert.Contains(report.Pairs, p => p.Kind == FitKind.Overlap);
            // Said apart from what wasn't checked, as Kerf warned in the check, naming where each arose, and counted.
            Assert.DoesNotContain(report.Unchecked, u => u.Said.Contains(words, StringComparison.Ordinal) || u.Said.Contains("Raised as a box would", StringComparison.Ordinal));
            var volume = Assert.Single(report.KerfWarned, n => n.Detail == words);
            Assert.Contains(volume.Where, p => p.Description == "a and b_at"); // the pair whose overlap read the figures
            var raised = Assert.Single(report.KerfWarned, n => n.Detail == "Raised as a box would (fit).");
            Assert.Equal("measurement.surface-test", raised.Code);
            // The seam raises one warning in every step taken: one raise, said once, naming each body and pair it arose in.
            Assert.Equal(1, raised.Count);
            Assert.Equal(["a", "b_at", "a and b_at"], raised.Where.Select(p => p.Description));
            Assert.Equal(1, Times(text, words));
            Assert.Contains($"Kerf warned in the check ({report.KerfWarned.Count})", report.Counted, StringComparison.Ordinal);
            Assert.Contains("WARNING Kerf warned in the check: ", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_print_checks_and_the_way_up_say_what_Kerf_raised_once()
    {
        var state = await Worked(Graph.Of(Op("part.box", "block", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)))));
        using (KerfSeam.Raising(Warning("Raised as a turn would (print).")))
        {
            var report = PrintChecks.Run(state, Printer.Default, cancellationToken: Token);
            Assert.DoesNotContain(report.Unchecked, u => u.Contains("Raised as a turn would (print).", StringComparison.Ordinal));
            Assert.Single(report.KerfWarned, n => n.Detail == "Raised as a turn would (print).");
            Assert.EndsWith("Kerf warned in the checks (1)", report.Counted, StringComparison.Ordinal);
            Assert.Equal(1, Times(PrintChecks.Text(report, id => id.Value), "Raised as a turn would (print)."));
            Assert.Empty(report.Orientation.Warnings); // said by the checks' own taking, not again by the way up

            // Worked out alone, the way up says it itself.
            var (node, shape) = PrintFace.Printed(state)!.Value;
            Assert.Single(PrintFace.Of(state, node, shape).Warnings, n => n.Detail == "Raised as a turn would (print).");
        }
    }

    [Fact]
    public async Task Describe_and_check_say_a_figures_warning_the_node_did_not()
    {
        const string words = "The surfaces' box measure warned (assistant).";
        var box = WarnedBox("box", 31.73, words);
        var workspace = new FileWorkspace(Moved(box));
        var tools = new AssistantTools(workspace);
        var described = await tools.Describe("moved", Token);
        Assert.Equal(1, Times(described, words));
        Assert.Contains("(Kerf warned)", described, StringComparison.Ordinal);
        Assert.Contains("WARNING Kerf warns about this measurement of its result. (measurement.surface-test)", described, StringComparison.Ordinal);

        // Describing the box, whose node said it already: said once, as the node's.
        Assert.Equal(1, Times(await tools.Describe("box", Token), words));

        var check = await tools.Check(Token);
        Assert.Contains("Kerf warns about this volume of the graph's result.", check, StringComparison.Ordinal);
        // The box's node's own warning, and the graph's result's figure: two places, each once.
        Assert.Equal(2, Times(check, words));
    }

    [Fact]
    public async Task The_command_line_prints_an_exports_warnings()
    {
        const string words = "The surfaces' box measure warned (command line).";
        var path = Path.Combine(_folder, "moved.swarf");
        await File.WriteAllTextAsync(path, GraphFile.Write(Moved(WarnedBox("box", 31.74, words))), Token);
        var said = await Program.Run(["export", path, "stl", "--out", Path.Combine(_folder, "moved.stl")], Path.Combine(_folder, "data"));
        Assert.Equal(1, Times(said, words));
        Assert.Contains("WARNING", said, StringComparison.Ordinal);
    }
}
