using System.Text.RegularExpressions;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Errors and warnings as data (D17 of docs/format-4.md): a code, Swarf's message naming the operation and what it
/// concerns, what to try, where (Kerf's own shapes, numbered as the input solid numbers them), Kerf's words kept only as
/// the detail, and a "not run" naming the node whose failure is its cause. The standing set of hard cases is here, with
/// the failures makers hit most, each as Kerf 0.8.0 gives it.
/// </summary>
public sealed class ErrorsAsDataTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);

    private static Call Select(string selector, Node of, string steps) => Call(selector, ("shape", Ref(of)), ("steps", Steps(steps)));

    /// <summary>What every explained error must be: its code; Swarf's words naming the operation and what's given; Kerf's
    /// words, where there are any, only as the detail.</summary>
    private static ErrorValue Explained(Value value, string code, params string[] names)
    {
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(code, error.Code);
        Assert.NotEqual(Explain.General, error.Message);
        foreach (var name in names)
        {
            Assert.Contains(name, error.Message, StringComparison.Ordinal);
        }

        if (error.Detail is { } detail)
        {
            Assert.DoesNotContain(detail, error.Message, StringComparison.Ordinal);
        }

        Assert.NotNull(error.Try);
        return error;
    }

    // ----- The standing hard cases (D17)

    [Fact]
    public async Task A_fillet_of_half_a_faces_width_is_made_and_one_just_over_names_the_edges_too_large()
    {
        // The top face is 30 mm across: a 15 mm fillet on its long edges uses it all up, which Kerf makes.
        var box = Box(40, 30, 20);
        var half = Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, ".GroupBy(Axis.Z).Last()")), ("radius", Mm(15)));
        var made = Assert.IsType<PartValue>((await Run(box, half))[half.Id]);
        Assert.True(made.Part.IsValid);
        Assert.Empty(made.Warnings);

        // At 16 mm the two long edges can't take it: Kerf names them, and they are the box's own edges 9 and 11.
        var over = Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, ".GroupBy(Axis.Z).Last()")), ("radius", Mm(16)));
        var error = Explained((await Run(box, over))[over.Id], "modeling.fillet-failed", "fillet", "16 mm", "2 of its 4 edges", "edges 9 and 11");
        Assert.Equal([9, 11], error.Where.Select(p => p.Number!.Value));
        Assert.All(error.Where, p => Assert.Equal("edge", p.Kind));
        Assert.All(error.Where, p => Assert.NotNull(p.Shape));
        Assert.Equal("edge 9, a 40 mm line at (0, -15, 10)", error.Where[0].Description);
        Assert.Contains("the most that fits is 15", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Three_fillets_at_a_corner_the_third_fails_naming_its_edge()
    {
        // Each of the three edges at the box's top right corner rounded in its own node, largest first: the third, where
        // the first two's surfaces meet, is the one Kerf can't make. Kerf names no edge, so the edge given is the place.
        var box = Box(40, 30, 20);
        var first = Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(8)));
        var second = Node("op.fillet", ("shape", Ref(first)), ("edges", Select("select.edges", first, ".Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")), ("radius", Mm(6)));
        var third = Node("op.fillet", ("shape", Ref(second)), ("edges", Select("select.edges", second, ".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(4)));
        var results = await Run(box, first, second, third);
        Assert.True(Assert.IsType<PartValue>(results[second.Id]).Part.IsValid);
        var error = Explained(results[third.Id], "modeling.fillet-failed", "fillet", "4 mm", "edge");
        var edge = Assert.Single(error.Where);
        Assert.Equal("edge", edge.Kind);
        Assert.NotNull(edge.Number);
        Assert.NotNull(error.Detail);
        Assert.Equal(third.Id, error.Cause);
    }

    [Fact]
    public async Task A_shell_of_a_filleted_body_thicker_than_its_fillets_fails_saying_so()
    {
        var box = Box(40, 30, 20);
        var rounded = Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, "")), ("radius", Mm(3)));
        Node Shell(double thickness) => Node("op.shell", ("shape", Ref(rounded)), ("openings", Select("select.faces", rounded, ".GroupBy(Axis.Z).Last()")),
                                             ("thickness", Mm(thickness)), ("side", Choice("inside")));

        // Walls thinner than the fillets are made.
        var thin = Shell(2);
        Assert.True(Assert.IsType<PartValue>((await Run(box, rounded, thin))[thin.Id]).Part.IsValid);

        // Thicker, the rounded corners' inner walls pass their centres: Kerf finds the solid wrong.
        var thick = Shell(4);
        var error = Explained((await Run(box, rounded, thick))[thick.Id], "result.invalid", "shell", "4 mm");
        Assert.Contains("filleted", error.Try, StringComparison.Ordinal);
        Assert.Contains("volume is", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pattern_of_a_hundred_is_made_whole()
    {
        var pin = Node("part.cylinder", ("radius", Mm(1)), ("height", Mm(5)));
        var plate = Box(400, 10, 2);
        var copies = Node("op.pattern-line", ("shape", Ref(pin)), ("step", Vector(3, 0, 0)), ("count", Plain(100)));
        var holes = Node("op.pattern-line", ("shape", Ref(pin)), ("step", Vector(3, 0, 0)), ("count", Plain(100)), ("result", Choice("cut")), ("target", Ref(plate)));
        var results = await Run(pin, plate, copies, holes);
        var made = Assert.IsType<PartValue>(results[copies.Id]);
        Assert.Equal(100, made.Part.Solids().Count);
        Assert.Equal(100 * Math.PI * 5, made.Part.Volume, 4);
        Assert.Empty(made.Warnings);
        var cut = Assert.IsType<PartValue>(results[holes.Id]);
        Assert.True(cut.Part.IsValid);
        Assert.Empty(cut.Warnings);
    }

    // ----- The failures makers hit, as Kerf 0.8.0 gives them

    [Fact]
    public async Task A_chamfer_too_large_names_every_edge_Kerf_names()
    {
        var box = Box(40, 30, 20);
        var chamfer = Node("op.chamfer", ("shape", Ref(box)), ("edges", Select("select.edges", box, "")), ("length", Mm(20)));
        var error = Explained((await Run(box, chamfer))[chamfer.Id], "modeling.chamfer-failed", "chamfer", "20 mm", "all 12 of its edges");
        Assert.Equal(Enumerable.Range(0, 12), error.Where.Select(p => p.Number!.Value));
        Assert.Contains("too large", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shell_thicker_than_the_wall_says_the_thickness()
    {
        var box = Box(40, 30, 20);
        var shell = Node("op.shell", ("shape", Ref(box)), ("openings", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(16)), ("side", Choice("inside")));
        var error = Explained((await Run(box, shell))[shell.Id], "result.invalid", "The shell couldn't be made with walls 16 mm thick");
        Assert.Contains("volume is 24000 from 24000", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Solids_that_dont_touch_are_a_warning_with_a_code_and_what_to_try()
    {
        var box = Box(40, 30, 20);
        var pin = Node("part.cylinder", ("radius", Mm(1)), ("height", Mm(5)));
        var far = Node("op.move", ("shape", Ref(pin)), ("by", Vector(100, 0, 0)));
        var join = Node("op.join", ("target", Ref(box)), ("tool", Ref(far)));
        var warning = Assert.Single((await Run(box, pin, far, join))[join.Id].Warnings);
        Assert.Equal("swarf.join-apart", warning.Code);
        Assert.Equal("The tool doesn't touch the target: the result is 2 separate solids.", warning.Message);
        Assert.NotNull(warning.Try);
    }

    [Fact]
    public async Task A_draft_Kerf_refuses_names_the_face()
    {
        var box = Box(40, 30, 20);
        var draft = Node("op.draft", ("shape", Ref(box)), ("faces", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("angle", Deg(5)));
        var error = Explained((await Run(box, draft))[draft.Id], "modeling.draft-failed", "draft", "face 5", "5°");
        Assert.Equal("face 5, a flat face of 1200 mm² at (0, 0, 10)", Assert.Single(error.Where).Description);
    }

    [Fact]
    public async Task A_selector_Kerf_cant_reduce_names_the_step_and_keeps_Kerfs_words()
    {
        var box = Box(40, 30, 20);
        var select = Node("select.edges", ("shape", Ref(box)), ("steps", Steps(".GroupBy(ShapeKey.Radius).Last()")));
        var error = Explained((await Run(box, select))[select.Id], "swarf.bad-selector", ".GroupBy(ShapeKey.Radius).Last()", "edges");
        Assert.Equal("Shape could not be reduced to a circle", error.Detail);
        Assert.Contains("GeomType.Circle", error.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selector_that_selects_nothing_says_what_to_try()
    {
        var box = Box(40, 30, 20);
        var select = Node("select.edges", ("shape", Ref(box)), ("steps", Steps(".Where(GeomType.Circle)")));
        var error = Explained((await Run(box, select))[select.Id], "swarf.selects-nothing", "selects nothing");
        Assert.Null(error.Detail);
    }

    [Fact]
    public async Task A_sketch_with_freedom_left_is_a_warning_naming_whats_free()
    {
        var sketch = Sketch("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\nline c (10, 10) (0, 0)");
        var warning = Assert.Single((await Run(sketch))[sketch.Id].Warnings);
        Assert.Equal("swarf.sketch-free", warning.Code);
        Assert.StartsWith("Not fully constrained: 12 degrees of freedom left.", warning.Message, StringComparison.Ordinal);
        Assert.Equal(["a", "b", "c"], warning.Where.Select(p => p.Description));
        Assert.NotNull(warning.Try);
    }

    // ----- Causes

    [Fact]
    public async Task Every_not_run_names_the_root_failure_however_far_down()
    {
        var box = Box(40, 30, 20);
        var fillet = Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, "")), ("radius", Mm(20)));
        var moved = Node("op.move", ("shape", Ref(fillet)), ("by", Vector(1, 0, 0)));
        var turned = Node("op.rotate", ("shape", Ref(moved)), ("angle", Deg(90)));
        var results = await Run(box, fillet, moved, turned);
        Assert.Equal(fillet.Id, Assert.IsType<ErrorValue>(results[fillet.Id]).Cause);
        foreach (var after in new[] { moved, turned })
        {
            var notRun = Assert.IsType<ErrorValue>(results[after.Id]);
            Assert.True(notRun.IsNotRun);
            Assert.Equal(fillet.Id, notRun.Cause);
        }
    }

    // ----- Kerf's words are never the message

    [Fact]
    public async Task Kerfs_words_reach_the_maker_only_as_the_detail()
    {
        // Every failure above, and a few more, at once: wherever an error or warning has Kerf's words as its detail, the
        // message is Swarf's and doesn't contain them; and an error with one of Kerf's codes always keeps Kerf's words.
        var box = Box(40, 30, 20);
        var ball = Node("part.sphere", ("radius", Mm(5)));
        var nodes = new[]
        {
            box, ball,
            Node("op.fillet", ("shape", Ref(box)), ("edges", Select("select.edges", box, "")), ("radius", Mm(20))),
            Node("op.chamfer", ("shape", Ref(box)), ("edges", Select("select.edges", box, "")), ("length", Mm(20))),
            Node("op.shell", ("shape", Ref(box)), ("openings", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("thickness", Mm(16)), ("side", Choice("inside"))),
            Node("op.draft", ("shape", Ref(box)), ("faces", Select("select.faces", box, ".GroupBy(Axis.Z).Last()")), ("angle", Deg(5))),
            Node("op.draft", ("shape", Ref(ball)), ("faces", Select("select.faces", ball, "")), ("angle", Deg(5))),
            Node("select.edges", ("shape", Ref(box)), ("steps", Steps(".GroupBy(ShapeKey.Radius).Last()"))),
            Sketch("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\nline c (10, 10) (0, 0)\nangle a b = 80°\nperpendicular a b"),
        };
        var results = await Run(nodes);
        var said = 0;
        foreach (var value in results.Values)
        {
            if (value is ErrorValue e)
            {
                Assert.False(e.Message.StartsWith("Kerf couldn't do this", StringComparison.Ordinal), e.Message);
                if (!e.Code.StartsWith("swarf.", StringComparison.Ordinal))
                {
                    Assert.NotNull(e.Detail);
                }

                if (e.Detail is { } detail)
                {
                    Assert.DoesNotContain(detail, e.Message, StringComparison.Ordinal);
                    said++;
                }
            }

            foreach (var w in value.Warnings.Where(w => w.Detail is not null))
            {
                Assert.DoesNotContain(w.Detail!, w.Message, StringComparison.Ordinal);
            }
        }

        Assert.True(said >= 6, $"Only {said} of the failures kept Kerf's words.");
    }

    [Fact]
    public void A_code_the_table_doesnt_know_reads_plainly_with_Kerfs_words_as_the_detail()
    {
        var unknown = Explain.Error("op.revolve", "Revolve", null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode("engine.something-new"), "Kerf's words.")));
        Assert.Equal("Kerf couldn't build this revolution.", unknown.Message);
        Assert.Equal("Kerf's words.", unknown.Detail);
        Assert.Equal("engine.something-new", unknown.Code);
    }

    [Fact]
    public void Kerf_090s_new_codes_read_well_already()
    {
        static ErrorValue Said(string operation, string code) =>
            Explain.Error(operation, null, null, ErrorValue.From(Diagnostic.Error(new DiagnosticCode(code), "Kerf's words.")));

        Assert.Equal("There's nothing to make the extrusion from: what it was given has no faces.", Said("op.extrude-sketch", "modeling.no-faces").Message);
        Assert.Equal("The fillet was given a shape that mixes faces with loose points or curves.", Said("op.fillet", "modeling.mixed-dimensions").Message);
        Assert.Equal("The fillet's edges aren't this solid's own: they were selected from another copy of it.", Said("op.fillet", "modeling.foreign-selection").Message);
        var history = Explain.Notices("op.fillet", null, null, [Notice.From(Diagnostic.Warning(new DiagnosticCode("modeling.no-history"), "Kerf's words."))]);
        Assert.StartsWith("Swarf can't tell which operation made this shape", Assert.Single(history).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A tripwire for new paths: no source in Swarf puts the words of one of Kerf's diagnostics, a solver's issue or a
    /// caught exception into a message. They go in a <c>Detail</c>. A line that needs to is reworded, or (for a file's
    /// or the system's own errors, which aren't Kerf's) listed here with the reason.
    /// </summary>
    [Fact]
    public void No_source_puts_Kerfs_words_in_a_message()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var kerfWords = new Regex(@"\b(Error!?|issue|diagnostic|d|i|x)\.Message\b|Diagnostics[^;]*\.Message\b|Select\(\w+ => \w+\.Message\)");
        var problems = new List<string>();
        foreach (var project in new[] { "Kerf.Swarf.Core", "Kerf.Swarf.State" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src", project), "*.cs", SearchOption.AllDirectories))
            {
                if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                    path.EndsWith("Explain.cs", StringComparison.Ordinal) || path.EndsWith("Value.cs", StringComparison.Ordinal))
                {
                    continue; // where Kerf's words are made into the detail
                }

                var lines = File.ReadAllLines(path);
                for (var n = 0; n < lines.Length; n++)
                {
                    var line = lines[n];
                    // Kerf's words set as a detail (or a drawing's problem's detail, the last of its tuple); a message of
                    // Swarf's own wrapped with more of Swarf's words.
                    var kept = line.Contains("Detail = ", StringComparison.Ordinal) || line.Contains(", e.Message);", StringComparison.Ordinal) ||
                               line.Contains("with { Message = ", StringComparison.Ordinal);
                    var made = Regex.IsMatch(line, @"new (ErrorValue|Notice)\(") && line.Contains(".Message", StringComparison.Ordinal);
                    if (!kept && (kerfWords.IsMatch(line) || made))
                    {
                        problems.Add($"{Path.GetFileName(path)}:{n + 1}: {line.Trim()}");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, "Kerf's words in a message, not a detail:\n" + string.Join("\n", problems));
    }
}
