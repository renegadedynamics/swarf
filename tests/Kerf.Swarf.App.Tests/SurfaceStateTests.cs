using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A surface in the app's state (step 13 of docs/kerf-features.md): shown as one, measured with no volume, exported where a file
/// can hold it and left out by name where it can't, and never printed or fitted as a solid of nothing.
/// </summary>
public sealed class SurfaceStateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    // A sheet 10 by 20 mm standing on XZ, a 10 mm box, and a list of the two; the assistants' tools make it, so they are held too.
    private static async Task<(AssistantTools Tools, FileWorkspace Work)> Made(bool list = false)
    {
        var work = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(work);
        await tools.Add("value.list", name: "through", cancellationToken: Token);
        foreach (var z in new[] { "0", "20" })
        {
            await tools.Add("curve.line", Args(("start", $"(30, 0, {z})"), ("end", $"(40, 0, {z})")), into: "through.items", cancellationToken: Token);
        }

        if (list)
        {
            await tools.Add("value.list", name: "both", cancellationToken: Token);
            await tools.Add("Box", Args(("length", "10 mm"), ("width", "10 mm"), ("height", "10 mm")), name: "block", into: "both.items", cancellationToken: Token);
        }

        await tools.Add("op.surface-loft", Args(("sections", "@through")), name: "skin", into: list ? "both.items" : null, cancellationToken: Token);
        await work.Settle(Token);
        return (tools, work);
    }

    private static string Of(Measurement m, string name) => m.Readings.Single(r => r.Label == name).Figures[0].Text;

    [Fact]
    public async Task It_is_shown_and_described_as_a_surface_and_measured_with_no_volume()
    {
        var (tools, work) = await Made();
        var shown = Shown.For(work.State)!;
        Assert.True(SurfaceValue.IsSurface(shown.Shape));
        Assert.Contains("is a surface, not a solid", shown.Note!.Template, StringComparison.Ordinal);
        var said = await tools.Describe("skin", Token);
        Assert.Contains("a surface, not a solid (no volume, no thickness), area 200 mm² of one side", said, StringComparison.Ordinal);
        Assert.Contains("open boundary 60 mm long", said, StringComparison.Ordinal);

        var measured = Measuring.Overall(shown.Shape, Settings.Default, "skin");
        Assert.Equal("none", Of(measured, "Volume"));
        Assert.Equal("200 mm²", Of(measured, "Area"));
        Assert.Equal("4", Of(measured, "Edges"));
        Assert.Equal("60 mm", Of(measured, "Open boundary"));

        // Beside a solid, the volume is said to be the solid's alone.
        var both = (await Made(list: true)).Work.State;
        var together = Measuring.Overall(Shown.For(both)!.Shape, Settings.Default, "both");
        Assert.Equal("1000 mm³", Of(together, "Volume"));
        Assert.Contains("of the solids alone", together.Readings.Single(r => r.Label == "Volume").Note, StringComparison.Ordinal);
    }

    // Step 14, as the skill tells an assistant to write it.
    [Fact]
    public async Task An_assistant_patches_a_can_encloses_it_and_is_told_how_close_it_came()
    {
        var work = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(work);
        await tools.Add("Cylinder", Args(("diameter", "20 mm"), ("height", "20 mm")), name: "can", cancellationToken: Token);
        await tools.Add("value.list", name: "round", cancellationToken: Token);
        await tools.Add("op.patch", Args(("edges", "edges(@can: .GroupBy(Axis.Z).Last())"), ("points", "[(0 mm, 0 mm, 25 mm)]")), name: "dome", into: "round.items", cancellationToken: Token);
        await tools.Add("select.faces", Args(("select", "faces(@can: .GroupBy(Axis.Z)[1])")), into: "round.items", cancellationToken: Token);
        await tools.Add("select.faces", Args(("select", "faces(@can: .GroupBy(Axis.Z).First())")), into: "round.items", cancellationToken: Token);
        var added = await tools.Add("op.enclose", Args(("faces", "@round")), name: "solid", cancellationToken: Token);
        Assert.Contains("No errors or warnings", added, StringComparison.Ordinal);
        await work.Settle(Token);
        var said = await tools.Describe("dome", Token);
        Assert.Contains("Shape: curved, rising about 5 mm past its edges.", said, StringComparison.Ordinal);
        Assert.Contains("Off its points: less than 0.0001 mm.", said, StringComparison.Ordinal);
        Assert.Contains("6872.2", await tools.Describe("solid", Token), StringComparison.Ordinal);
    }

    // Hiding is the view's: a patch of a hidden can's rim is the same, and follows the can when it is changed while hidden.
    [Fact]
    public async Task A_patch_of_a_hidden_body_is_made_and_follows_it()
    {
        var work = new FileWorkspace(Graph.Empty);
        var tools = new AssistantTools(work);
        await tools.Add("Cylinder", Args(("diameter", "20 mm"), ("height", "20 mm")), name: "can", cancellationToken: Token);
        await work.Settle(Token);
        var body = Bodies.Of(work.State, Shown.For(work.State)).Bodies.Single();
        work.Apply(s => Bodies.Show(s, body, shown: false));
        await tools.Add("op.patch", Args(("edges", "edges(@can: .GroupBy(Axis.Z).Last())")), name: "lid", cancellationToken: Token);
        await work.Settle(Token);
        double Top() => ((SurfaceValue)work.State.ResultOf(work.State.Graph.Nodes[^1].Id)!).Shown.Bounds().Value.Maximum.Z;
        Assert.Equal(20, Top(), 6);
        await tools.Set("can", Args(("height", "30 mm")), Token);
        await work.Settle(Token);
        Assert.Equal(30, Top(), 6);
    }

    [Theory]
    [InlineData(ShapeFormat.Step)]
    [InlineData(ShapeFormat.Brep)]
    public async Task An_exact_file_holds_it_alone_and_beside_a_solid(ShapeFormat format)
    {
        (int Solids, double Area) Read(byte[] data)
        {
            using var stream = new MemoryStream(data);
            var read = format == ShapeFormat.Step ? Importers.ImportStep(stream, cancellationToken: Token) : Importers.ImportBrep(stream);
            Assert.True(read.IsSuccess, read.Error?.Message);
            return (read.Value.Solids().Count, read.Value.Faces().Sum(f => f.Area));
        }

        var alone = Read(Exports.Write((await Made()).Work.State, format, cancellationToken: Token).Data);
        Assert.Equal((0, 200), (alone.Solids, Math.Round(alone.Area, 6)));
        var file = Exports.Write((await Made(list: true)).Work.State, format, cancellationToken: Token);
        var both = Read(file.Data);
        Assert.Equal((1, 800), (both.Solids, Math.Round(both.Area, 6)));
        Assert.DoesNotContain(file.Warnings.Concat(file.Noted), w => w.Code == "swarf.export-surface-left-out");
    }

    [Theory]
    [InlineData(ShapeFormat.Stl)]
    [InlineData(ShapeFormat.ThreeMf)]
    [InlineData(ShapeFormat.Gltf)]
    public async Task A_mesh_file_refuses_it_alone_and_leaves_it_out_by_name_beside_a_solid(ShapeFormat format)
    {
        var state = (await Made()).Work.State;
        var skin = state.Graph.Nodes.Single(n => n.Name == "skin").Id;
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(state with { Selected = skin }, format, cancellationToken: Token));
        Assert.Equal(ShapeExport.SurfaceNotWritten, refused.Code);
        Assert.Contains("surface", refused.Message, StringComparison.Ordinal);

        var file = Exports.Write((await Made(list: true)).Work.State, format, cancellationToken: Token);
        var left = Assert.Single(file.Warnings.Concat(file.Noted), w => w.Code == "swarf.export-surface-left-out");
        Assert.Contains("skin", left.Message, StringComparison.Ordinal);
        if (format == ShapeFormat.Stl)
        {
            Assert.Equal(12u, BitConverter.ToUInt32(file.Data, 80)); // the box's triangles alone
        }
    }

    [Fact]
    public async Task The_print_checks_check_the_solids_beside_it_and_Check_fit_leaves_it_out_by_name()
    {
        // Alone it is refused, as there is no solid.
        var alone = (await Made()).Work.State;
        var refused = Assert.Throws<ShapeExportException>(() => PrintChecks.Run(alone, Printer.Default, alone.Graph.Nodes[^1].Id, cancellationToken: Token));
        Assert.Contains("a surface", refused.Message, StringComparison.Ordinal);

        // Beside a box, the box is checked just as it is on its own, and the surface is said not to be.
        var state = (await Made(list: true)).Work.State;
        var both = state.Graph.Nodes[^1].Id;
        var block = Tree.AllNodes(state.Graph).Single(n => n.Name == "block").Id;
        var beside = PrintChecks.Run(state, Printer.Default, both, cancellationToken: Token);
        var own = PrintChecks.Run(state, Printer.Default, block, cancellationToken: Token);
        Assert.Equal(own.Findings.Select(f => f.ToString()), beside.Findings.Select(f => f.ToString()));
        Assert.Contains(beside.Unchecked, u => u.StartsWith("skin, a surface, isn't checked", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(own.Unchecked, u => u.Contains("surface, isn't", StringComparison.Ordinal));

        // Hidden, it is said no more; and with the box hidden there is nothing to check, though the surface is shown.
        AppState Hide(string name) => Bodies.Show(state, Assert.Single(Bodies.Of(state, Shown.For(state)).Bodies, b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)), shown: false);
        Assert.DoesNotContain(PrintChecks.Run(Hide("skin"), Printer.Default, both, cancellationToken: Token).Unchecked, u => u.Contains("a surface, isn't", StringComparison.Ordinal));
        var hidden = Assert.Throws<ShapeExportException>(() => PrintChecks.Run(Hide("block"), Printer.Default, both, cancellationToken: Token));
        Assert.StartsWith("Every solid of", hidden.Message, StringComparison.Ordinal);

        // With a sketch and a curve in the list too, the box is still checked, and each of them is named.
        var (more, held) = await Made(list: true);
        await more.Add("curve.helix", name: "coil", into: "both.items", cancellationToken: Token);
        await held.Settle(Token);
        var mixed = PrintChecks.Run(held.State, Printer.Default, held.State.Graph.Nodes.Single(n => n.Name == "both").Id, cancellationToken: Token);
        Assert.Equal(own.Findings.Select(f => f.ToString()), mixed.Findings.Select(f => f.ToString()));
        Assert.Contains(mixed.Unchecked, u => u.Contains("coil, a curve, isn't checked", StringComparison.OrdinalIgnoreCase));

        // Two boxes and a surface through the gap between them.
        var (tools, work) = await Made(list: true);
        await tools.Add("Box", Args(("length", "10 mm"), ("width", "10 mm"), ("height", "10 mm")), name: "another", into: "both.items", cancellationToken: Token);
        await work.Settle(Token);
        var report = FitChecks.Run(work.State, 0.2, work.State.Graph.Nodes.Single(n => n.Name == "both").Id, cancellationToken: Token);
        var said = Assert.Single(report.Unchecked, w => w.Code == "swarf.fit-left-out");
        Assert.Contains("skin", said.Said, StringComparison.Ordinal);
        Assert.Contains("surface", said.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refusals_and_thickenings_reach_the_assistants_and_a_picture_draws_it()
    {
        var (tools, work) = await Made();
        await tools.Add("Box", name: "block", cancellationToken: Token);
        var cut = await tools.Add("op.cut", Args(("target", "@block"), ("tool", "@skin")), name: "cut", cancellationToken: Token);
        Assert.Contains("can't take", cut, StringComparison.Ordinal);
        Assert.Contains("a surface", cut, StringComparison.Ordinal);
        await tools.Add("op.thicken", Args(("faces", "@skin"), ("thickness", "2 mm"), ("direction", "Each side")), name: "wall", cancellationToken: Token);
        await work.Settle(Token);
        Assert.Equal(800, Assert.IsType<PartValue>(work.State.ResultOf(work.State.Graph.Nodes.Single(n => n.Name == "wall").Id)).Part.Volume, 6);
        Assert.NotNull(await tools.Picture("skin", cancellationToken: Token));
        Assert.Contains("only", tools.Operations("surface loft"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_it_makes_is_offered_where_a_surface_is_taken_and_its_row_reads_as_a_lofts_does()
    {
        var (tools, work) = await Made();
        await tools.Set("skin", Args(("between", "Straight")), Token);
        Assert.Contains("straight", await tools.Show(Token), StringComparison.Ordinal);
        var registry = Registry.Default;
        Assert.True(registry.Find("op.thicken")!.Parameter("faces")!.Accepts(ValueKind.Surface));
        Assert.True(registry.Find("op.split")!.Parameter("plane")!.Accepts(ValueKind.Surface));
        Assert.False(registry.Find("op.cut")!.Parameter("tool")!.Accepts(ValueKind.Surface));
    }

    // A surface is placed as a solid is: a new Mirror gives the mirrored surface with nothing to join, its plane drawn; the
    // triad stands on one; and what is thickened after it is said to go to the side the picture says.
    [Fact]
    public async Task A_new_Mirror_of_a_surface_is_a_surface_and_the_triad_moves_one()
    {
        var (tools, work) = await Made();
        var skin = work.State.Graph.Nodes.Single(n => n.Name == "skin").Id;
        var moving = Commands.Select(work.State, skin);
        Assert.Contains(Handles.For(moving, Registry.Default, moving: true), h => h.Adds == Handles.MoveOperation);

        var added = Commands.AddNode(moving, Registry.Default, "op.mirror");
        var mirror = added.Graph.Find(added.Selected!.Value)!.Node;
        Assert.Equal(new NodeReference(skin), mirror.Arguments["shape"]);
        Assert.Equal("new", Assert.IsType<ChoiceValue>(Assert.IsType<Literal>(mirror.Arguments["result"]).Value).Choice);
        Assert.False(mirror.Arguments.ContainsKey("target"));
        Assert.Equal(ValueKind.Surface, Gives.Of(added.Graph, Registry.Default, mirror));

        await tools.Add("op.mirror", Args(("shape", "@skin"), ("plane", "YZ")), name: "other", cancellationToken: Token);
        await work.Settle(Token);
        var other = work.State.Graph.Nodes.Single(n => n.Name == "other").Id;
        Assert.IsType<SurfaceValue>(work.State.ResultOf(other));
        Assert.NotNull(Guides.For(work.State, other));

        // The sheet stands on XZ: Out is one way along Y, for both, and Thicken goes the way the picture's words say.
        var said = (await tools.Picture("other", cancellationToken: Token)).Note!;
        var up = said.Contains("faces (0, 1, 0)", StringComparison.Ordinal);
        Assert.True(up || said.Contains("faces (0, -1, 0)", StringComparison.Ordinal), said);
        await tools.Add("op.thicken", Args(("faces", "@other"), ("thickness", "2 mm"), ("direction", "Out")), name: "wall", cancellationToken: Token);
        await work.Settle(Token);
        var box = Assert.IsType<PartValue>(work.State.ResultOf(work.State.Graph.Nodes.Single(n => n.Name == "wall").Id)).Part.Bounds().Value;
        Assert.Equal(up ? (0.0, 2.0) : (-2.0, 0.0), (Math.Round(box.Minimum.Y, 4), Math.Round(box.Maximum.Y, 4)));
        Assert.Equal((-40.0, -30.0), (Math.Round(box.Minimum.X, 4), Math.Round(box.Maximum.X, 4)));
    }
}
