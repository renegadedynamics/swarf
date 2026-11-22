using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The print checks as a maker and an assistant meet them: which way up the part prints, kept in the document; the export
/// turning the part so and saying it; the command line's <c>print-check</c> and the assistants' <c>print_check</c> saying
/// the same findings with the same figures; an export of a part with findings saying so, once; a mesh said, not checked.
/// </summary>
public sealed class PrintCheckTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-print-").FullName;

    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    // A block 20 × 20 × 10 with a shelf 10 × 20 × 2 at its top sticking out 10 mm: one overhang of 200 mm².
    private async Task<string> Ledge()
    {
        var graph = File("ledge.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=20 mm", "width=20 mm", "height=10 mm", "--name", "block"], Data);
        await Program.Run(["add", graph, "Box", "length=10 mm", "width=20 mm", "height=2 mm", "--name", "shelf"], Data);
        await Program.Run(["add", graph, "op.move", "shape=@shelf", "by=(15 mm, 0 mm, 8 mm)", "--name", "out"], Data);
        await Program.Run(["add", graph, "op.join", "target=@block", "tool=@out", "--name", "ledge"], Data);
        return graph;
    }

    [Fact]
    public void Which_way_up_is_kept_in_the_document_and_as_drawn_says_nothing()
    {
        var plain = GraphFile.Write(Examples.Bracket());
        Assert.DoesNotContain("\"print\"", plain);
        Assert.Equal(PrintSettings.AsDrawn, GraphFile.Read(plain).Settings.Print);

        var turned = Examples.Bracket() with
        {
            Settings = Core.Values.Settings.Default with { Print = new PrintSettings { Down = (0, -1, 0), TurnExports = false } },
        };
        var text = GraphFile.Write(turned);
        Assert.Contains("\"print\":{\"down\":[0,-1,0],\"turn-exports\":false}", text.Replace(" ", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal));
        var back = GraphFile.Read(text).Settings.Print;
        Assert.Equal((0.0, -1.0, 0.0), back.Down);
        Assert.False(back.TurnExports);
    }

    [Theory]
    [InlineData("\"print\": {\"down\": [0, 0, 0], \"turn-exports\": true}", "a direction")]
    [InlineData("\"print\": {\"down\": [0, -1, 0]}", "turn-exports")]
    [InlineData("\"print\": {\"down\": [0, -1, 0], \"turn-exports\": true, \"nozzle\": 0.4}", "unknown field \"nozzle\"")]
    public void A_print_orientation_that_does_not_read_is_refused_saying_why(string print, string said)
    {
        var text = GraphFile.Write(Examples.Bracket());
        var at = text.IndexOf("\"settings\": {", StringComparison.Ordinal) + "\"settings\": {".Length;
        var broken = text[..at] + print + ", " + text[at..];
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(broken));
        Assert.Contains(said, refused.Message);
    }

    [Fact]
    public async Task An_export_turns_the_part_the_way_up_it_prints_and_says_so()
    {
        var graph = File("box.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=20 mm", "width=10 mm", "height=5 mm"], Data);
        var asDrawn = await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token)));
        var drawn = Exports.Write(asDrawn, ShapeFormat.Stl, cancellationToken: Token);
        Assert.DoesNotContain(drawn.Warnings, w => w.Code == "swarf.export-turned-for-print");
        Assert.Equal(5, Height(drawn.Data), 3);

        var said = await Program.Run(["print-check", graph, "down=-Y"], Data);
        Assert.Contains("turned so the side facing −Y in the model is on the bed", said);
        Assert.Contains("20 × 5 × 10 mm", said);
        var turnedState = await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token)));
        var turned = Exports.Write(turnedState, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Single(turned.Warnings, w => w.Code == "swarf.export-turned-for-print");
        Assert.Equal(10, Height(turned.Data), 3);

        // Exports as drawn again, the orientation kept for the checks: the same bytes as before it was turned.
        await Program.Run(["print-check", graph, "turn-exports=no"], Data);
        var kept = Exports.Write(await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token))), ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(drawn.Data, kept.Data);
    }

    [Fact]
    public async Task A_turned_part_is_the_same_bytes_from_the_app_the_command_line_and_an_assistant()
    {
        var path = File("turned.swarf");
        var turned = Examples.Bracket() with
        {
            Settings = Core.Values.Settings.Default with { Print = new PrintSettings { Down = (0, -1, 0) } },
        };
        await System.IO.File.WriteAllTextAsync(path, GraphFile.Write(turned), Token);
        var app = await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)));
        foreach (var format in new[] { "stl", "3mf", "step" })
        {
            var expected = Exports.Write(app, AssistantTools.Format(format)!.Value, cancellationToken: Token, printer: Printer.Default);
            Assert.Single(expected.Warnings, w => w.Code == "swarf.export-turned-for-print");
            var said = await Program.Run(["export", path, format, "--out", File($"cli.{format}")], Data);
            Assert.Contains("swarf.export-turned-for-print", said);
            var tool = File($"tool.{format}");
            await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export(format, tool, cancellationToken: Token);
            Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(File($"cli.{format}"), Token));
            Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(tool, Token));
        }
    }

    // A binary STL's height: its points' greatest z less their least.
    private static double Height(byte[] stl)
    {
        var count = BitConverter.ToInt32(stl, 80);
        var (low, high) = (double.MaxValue, double.MinValue);
        for (var t = 0; t < count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                var z = BitConverter.ToSingle(stl, 84 + 50 * t + 12 + 12 * k + 8);
                (low, high) = (Math.Min(low, z), Math.Max(high, z));
            }
        }

        return high - low;
    }

    [Fact]
    public async Task The_command_line_and_an_assistant_say_the_same_findings_and_figures()
    {
        var graph = await Ledge();
        var said = await Program.Run(["print-check", graph], Data);
        Assert.Contains("WARNING An overhang of 200 mm², up to 90° from vertical: steeper than 45°, so likely to need supports.", said);
        Assert.Contains("(swarf.print-overhang)", said);
        Assert.Contains("Found 1 overhang.", said);
        Assert.Contains(PrintChecks.NotCovered, said);
        Assert.DoesNotContain("thin wall", said);

        var workspace = new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token))) { };
        var replied = await new AssistantTools(workspace).PrintCheck(cancellationToken: Token);
        // The command line reads the desktop's preferences in its data folder (none here); the tool on this workspace has
        // none: both are checked against Swarf's figures, so both say the same.
        Assert.Equal(said, replied);
    }

    [Fact]
    public async Task An_export_of_a_part_with_findings_says_so_once_and_one_without_says_nothing()
    {
        var ledge = await Worked(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(await Ledge(), Token)));
        var file = Exports.Write(ledge, ShapeFormat.ThreeMf, cancellationToken: Token, printer: Printer.Default);
        var note = Assert.Single(file.Warnings, w => w.Code == "swarf.export-print-findings");
        Assert.Contains("found 1 overhang", note.Message);
        // A warning, never a refusal, and the file the same as without the checks.
        Assert.Equal(Exports.Write(ledge, ShapeFormat.ThreeMf, cancellationToken: Token).Data, file.Data);

        var bracket = await Worked(Examples.Bracket());
        Assert.DoesNotContain(Exports.Write(bracket, ShapeFormat.ThreeMf, cancellationToken: Token, printer: Printer.Default).Warnings,
                              w => w.Code.StartsWith("swarf.export-print", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_bracket_has_nothing_to_look_at_and_says_what_was_left_out()
    {
        var report = PrintChecks.Run(await Worked(Examples.Bracket()), Printer.Default, cancellationToken: Token);
        Assert.Empty(report.Warnings);
        Assert.True(report.Finished);
        Assert.Equal("nothing to look at", report.Counted);
        Assert.Contains(report.LeftOut, l => l.Contains("rests on the bed", StringComparison.Ordinal));
        Assert.Equal(80, report.Size.X, 2);
        Assert.Equal(50, report.Size.Y, 2);
        Assert.Equal(18, report.Size.Z, 2);
    }

    [Fact]
    public async Task A_part_too_big_for_the_bed_says_by_how_much_the_way_up_it_prints()
    {
        var graph = File("long.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=300 mm", "width=20 mm", "height=10 mm"], Data);
        var said = await Program.Run(["print-check", graph], Data);
        Assert.Contains("Too big for the bed (Prusa MK4 or MK4S, 250 × 210 × 220 mm): 300 mm long (the bed is 250 mm)", said);
        // Stood on its end, it is too tall instead.
        var stood = await Program.Run(["print-check", graph, "down=-X"], Data);
        Assert.Contains("300 mm tall (it prints up to 220 mm)", stood);
    }

    [Fact]
    public async Task A_mesh_is_said_not_checked()
    {
        var box = File("box.swarf");
        await Program.Run(["new", box], Data);
        await Program.Run(["add", box, "Box", "length=10 mm", "width=10 mm", "height=10 mm"], Data);
        await Program.Run(["export", box, "stl", "--out", File("box.stl")], Data);
        var graph = File("mesh.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["import", graph, File("box.stl")], Data);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["print-check", graph], Data));
        Assert.Contains("(swarf.print-mesh)", refused.Message);
        Assert.Contains("Mesh to solid", refused.Message);
    }

    [Fact]
    public async Task Put_on_the_bed_takes_a_flat_faces_outward_normal_and_refuses_a_curved_one()
    {
        var s = await Worked(Examples.Bracket());
        var part = (Kerf.Modeling.Part)((PartValue)s.ResultOf(GraphResult.Of(s)!.Id)!).Part;
        var faces = part.Faces();
        var side = faces.First(f => f.IsPlanar is not null && Math.Abs(f.NormalAt().Y + 1) < 1e-9);
        var put = Commands.PutOnBed(s, side);
        Assert.Equal((0.0, -1.0, 0.0), put.Graph.Settings.Print.Down);
        Assert.NotSame(s.Graph, put.Graph); // an edit, undone as any is
        var curved = faces.First(f => f.IsPlanar is null);
        Assert.NotNull(Commands.PutOnBed(s, curved).Refusal);
    }

    /// <summary>Times of the checks on the kept bracket, a plate of 100 holes and a hollow part, for the report: written
    /// to the file <c>SWARF_PRINT_TIMES</c> names, and nothing checked by them.</summary>
    [Fact]
    public async Task Times_for_the_report()
    {
        if (Environment.GetEnvironmentVariable("SWARF_PRINT_TIMES") is not { Length: > 0 } output)
        {
            return;
        }

        var lines = new List<string>();
        void Time(string name, Func<PrintFound> run)
        {
            var clock = Stopwatch.StartNew();
            var found = run();
            lines.Add($"{name}: {clock.ElapsedMilliseconds} ms, {found.Samples.Measured:N0} points, {found.Regions.Count} regions");
        }

        var bracket = await Worked(Examples.Bracket());
        var shape = (Kerf.Modeling.Part)((PartValue)bracket.ResultOf(GraphResult.Of(bracket)!.Id)!).Part;
        Time("bracket", () => PrintGeometry.Check([new PrintItem(shape, [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        Kerf.Topology.Shape plate = Kerf.Topology.Solid.MakeBox(110, 110, 5);
        var holes = Enumerable.Range(0, 100).Select(i => (Kerf.Topology.Shape)Kerf.Topology.Solid.MakeCylinder(1.5, 5,
            new Kerf.Modeling.Plane(new Kerf.Geometry.Point3D(10 + 10 * (i % 10), 10 + 10 * (i / 10), 0)))).ToList();
        plate -= holes;
        Time("100-hole plate", () => PrintGeometry.Check([new PrintItem(new Kerf.Modeling.Part(plate), [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        Kerf.Topology.Shape hollow = Kerf.Topology.Solid.MakeBox(60, 40, 30) - Kerf.Topology.Solid.MakeBox(56, 36, 28).Moved(new Kerf.Modeling.Location(new Kerf.Geometry.Vector3D(2, 2, 2)));
        Time("open box, walls 2 mm", () => PrintGeometry.Check([new PrintItem(new Kerf.Modeling.Part(hollow), [0])], -System.Numerics.Vector3.UnitZ, PrintLimits.Default, cancellationToken: Token));
        await System.IO.File.WriteAllLinesAsync(output, lines, Token);
    }
}
