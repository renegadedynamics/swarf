using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Kerf.Exchange;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assembly in every file Swarf writes (step 16 of docs/kerf-features.md), each read back by Kerf's own reader or as the format lays it out: its parts by
/// name, in their places and colours where the format holds them, and said where it doesn't; the solids it was made from never written beside it.</summary>
public sealed class AssemblyExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Node Tray = Assembled.Box("tray", 40, 30, 20), Pin = Assembled.Box("hinge pin", 2, 2, 10), Second = Assembled.Box("second", 3, 3, 3);
    private static readonly Node Away = Assembled.N("op.move", ("shape", Assembled.Ref(Second)), ("by", Literals.Vector(20, 0, 0))).WithName("away");
    private static readonly Node Pair = Assembled.N("op.join", ("tool", Assembled.Ref(Away)), ("target", Assembled.Ref(Pin))).WithName("pair");

    // A tray, two pins alike, a pin of its own colour, turned, and a part of two solids.
    private static Graph Model(out Node assembly, params Node[] more)
    {
        assembly = Assembled.Assembly("box", [
            Assembled.Part("base", Tray), Assembled.Part("pin 1", Pin, Assembled.At(30, 0, 0)), Assembled.Part("pin 2", Pin, Assembled.At(-30, 0, 0)),
            Assembled.Part("red pin", Pin, [Assembled.At(0, 40, 0), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Assembled.Deg(90)), .. Assembled.Coloured("#ff0000")]),
            Assembled.Part("twins", Pair, Assembled.At(0, -40, 0)), .. more,
        ]);
        return Graph.Of(Tray, Pin, Second, Away, Pair, assembly);
    }

    private static ShapeFile Write(AppState s, ShapeFormat format) => Exports.Write(s, format, cancellationToken: Token);

    private static Assembly Read(ShapeFile step) => Assert.IsType<Assembly>(Importers.ImportStep(new MemoryStream(step.Data), cancellationToken: Token).Value, exactMatch: false);

    private static (double, double, double) Middle(ModelShape shape)
    {
        var c = Boxes.Of(shape).Box.Center;
        return (Math.Round(c.X, 3), Math.Round(c.Y, 3), Math.Round(c.Z, 3));
    }

    [Fact]
    public async Task A_STEP_keeps_every_part_by_name_in_its_place_and_colour_and_writes_a_shape_once()
    {
        var s = await Assembled.Evaluated(Model(out var assembly));
        var file = Write(s, ShapeFormat.Step);
        var back = Read(file);
        Assert.Equal("box", back.Label);
        Assert.Equal(["base", "hinge pin", "hinge pin", "red pin", "twins"], back.Children.Select(c => c.Label));
        var value = (AssemblyValue)s.ResultOf(assembly.Id)!;
        Assert.Equal(value.Parts.Select(p => Middle(p.Placed.Shown)), back.Children.Select(Middle));
        Assert.Equal(value.Parts.Take(4).Select(p => p.Colour), back.Children.Take(4).Select(c => Hex(c.Color)));
        Assert.Equal([value.Parts[4].Colour, value.Parts[4].Colour], ((Assembly)back.Children[4]).Children.Select(c => Hex(c.Color))); // the two solids of one part
        Assert.Equal(["twins, body 1 of 2", "twins, body 2 of 2"], ((Assembly)back.Children[4]).Children.Select(c => c.Label));

        // The pins alike are one solid, used twice: tray, hinge pin, red pin and two in the pair.
        var text = Encoding.ASCII.GetString(file.Data);
        Assert.Equal(5, Regex.Count(text, "MANIFOLD_SOLID_BREP"));
        Assert.Contains(ShapeExport.StepMark, text);
        var said = Assert.Single(file.Warnings, w => w.Code == AssemblyExport.StepNames);
        Assert.StartsWith("pin 1 and pin 2 are both written as hinge pin", said.Message);
        Assert.Equal(file.Data, Write(s, ShapeFormat.Step).Data); // the same file every time
    }

    private static string Hex(Kerf.Color? colour) =>
        colour is { } c ? $"#{(int)Math.Round(c.R * 255):x2}{(int)Math.Round(c.G * 255):x2}{(int)Math.Round(c.B * 255):x2}" : "none";

    [Fact]
    public async Task Two_things_that_would_share_a_name_in_a_STEP_are_given_two_and_it_is_said()
    {
        // A part called as its assembly is, a part called as another's shape is, and pins of one shape in two colours.
        var s = await Assembled.Evaluated(Graph.Of(Tray, Pin, Assembled.Assembly("box",
            Assembled.Part("box", Tray), Assembled.Part("a", Pin), Assembled.Part("b", Pin, Assembled.At(9, 0, 0)),
            Assembled.Part("c", Pin, [Assembled.At(18, 0, 0), .. Assembled.Coloured("#ff0000")]), Assembled.Part("d", Pin, [Assembled.At(27, 0, 0), .. Assembled.Coloured("#ff0000")]))));
        var file = Write(s, ShapeFormat.Step);
        var back = Read(file);
        Assert.Equal(["box 2", "hinge pin", "hinge pin", "hinge pin 2", "hinge pin 2"], back.Children.Select(c => c.Label));
        var said = string.Join("\n", file.Warnings.Where(w => w.Code == AssemblyExport.StepNames).Select(w => w.Message));
        Assert.Contains("box is written as box 2", said);
        Assert.Contains("c and d are written as hinge pin 2", said);
        Assert.Contains("a and b are both written as hinge pin", said);
    }

    [Fact]
    public async Task Every_name_in_a_STEP_is_one_things_only_a_parts_bodies_too()
    {
        // A part of two solids, whose bodies are named after it, and others called as those bodies are but for capitals, before it and after. (Two parts can't be: C36.)
        var other = Assembled.Box("other", 5, 5, 5);
        foreach (var first in new[] { false, true })
        {
            var (twins, clash) = (Assembled.Part("pair", Pair), Assembled.Part("PAIR, body 1 of 2", Tray, Assembled.At(0, 90, 0)));
            var s = await Assembled.Evaluated(Graph.Of(Tray, other, Pin, Second, Away, Pair, Assembled.Assembly("box",
                [.. first ? new[] { clash, twins } : [twins, clash], Assembled.Part("other", other, Assembled.At(0, 0, 90))])));
            var file = Write(s, ShapeFormat.Step);
            var back = Read(file);
            var names = back.Children.SelectMany(c => c is Assembly { Children: { Count: > 0 } inside } ? [c.Label, .. inside.Select(i => i.Label)] : new[] { c.Label }).ToList();
            Assert.Equal(5, names.Count);
            Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains(file.Warnings, w => w.Code == AssemblyExport.StepNames && w.Message.Contains("something else in the file has", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task What_a_STEP_says_of_many_parts_alike_names_a_few_and_counts_the_rest()
    {
        var pins = Enumerable.Range(1, 200).Select(i => Assembled.Part($"pin {i}", Pin, Assembled.At(4 * i, 0, 0))).ToArray();
        var said = Assert.Single(Write(await Assembled.Evaluated(Graph.Of(Pin, Assembled.Assembly("box", pins))), ShapeFormat.Step).Warnings, w => w.Code == AssemblyExport.StepNames);
        Assert.StartsWith("pin 1, pin 2, pin 3 and 197 more are all written as hinge pin", said.Message);

        // Many shapes, each placed twice.
        var shapes = Enumerable.Range(1, 9).Select(i => Assembled.Box($"plate {i}", 5 + i, 5, 5)).ToArray();
        var parts = shapes.SelectMany((n, i) => new[] { Assembled.Part($"a{i}", n, Assembled.At(0, 20 * i, 0)), Assembled.Part($"b{i}", n, Assembled.At(40, 20 * i, 0)) });
        said = Assert.Single(Write(await Assembled.Evaluated(Graph.Of([.. shapes, Assembled.Assembly("box", [.. parts])])), ShapeFormat.Step).Warnings, w => w.Code == AssemblyExport.StepNames);
        Assert.Contains("written as plate 3; and 6 more shapes likewise", said.Message);
        Assert.True(said.Message.Length < 300, said.Message);
    }

    [Fact]
    public async Task A_3MF_has_an_object_for_each_part_and_a_glTF_a_node_named_and_coloured_as_the_view_shows_them()
    {
        var s = await Assembled.Evaluated(Model(out _));
        var file = Write(s, ShapeFormat.ThreeMf);
        using var zip = new ZipArchive(new MemoryStream(file.Data));
        var model = XDocument.Load(zip.Entries.Single(e => e.FullName.EndsWith(".model", StringComparison.Ordinal)).Open());
        XNamespace core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
        var objects = model.Descendants(core + "object").ToDictionary(o => (string)o.Attribute("id")!);
        var built = model.Descendants(core + "item").Select(i => objects[(string)i.Attribute("objectid")!]).ToList();
        Assert.Equal(["base", "pin 1", "pin 2", "red pin", "twins"], built.Select(o => (string?)o.Attribute("name")));
        Assert.Equal(2, built[4].Descendants(core + "component").Count());
        Assert.Contains("FF0000", model.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal([Exports.AssemblyNotChecked], file.Remarks);

        var node = Gltf.Read(new MemoryStream(Write(s, ShapeFormat.Gltf).Data), cancellationToken: Token).Value;
        while (node.Children.Count() == 1)
        {
            node = node.Children.Single();
        }

        Assert.Equal(["base", "pin 1", "pin 2", "red pin", "twins"], node.Children.Select(c => c.Name));
        Assert.Equal(2, node.Children[4].Children.Count());
        Assert.Equal("#ff0000", Hex(node.Children[3].Color));
        Assert.Equal(PartColours.Of(1), Hex(node.Children[1].Color));
    }

    [Fact]
    public async Task An_STL_and_a_BREP_hold_the_parts_in_place_once_and_say_their_names_are_lost()
    {
        var s = await Assembled.Evaluated(Model(out var assembly));
        var volume = 40 * 30 * 20 + 3 * 40 + 40 + 27.0;
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.Brep })
        {
            var file = Write(s, format);
            Assert.Contains("names and which is which are lost", Assert.Single(file.Warnings, w => w.Code == AssemblyExport.PartsLost).Message);
            Assert.Equal(assembly.Id, file.Node);
            if (format == ShapeFormat.Brep)
            {
                var back = Kerf.Exchange.Brep.Read(new MemoryStream(file.Data), cancellationToken: Token).Value;
                Assert.Equal(volume, back.Solids().Sum(x => x.Volume), 3); // the solids it was made from aren't in it besides
            }
            else
            {
                Assert.Equal(6 * 12, file.Triangles);
            }
        }
    }

    [Fact]
    public async Task What_is_hidden_is_left_out_and_said_and_with_everything_hidden_nothing_is_written()
    {
        var s = await Assembled.Evaluated(Model(out var assembly));
        s = s with { Selected = assembly.Id };
        var bodies = Bodies.Of(s, Shown.For(s)).Bodies;
        var less = Bodies.Show(Bodies.Show(s, bodies.Single(b => b.Name == "pin 1"), shown: false), bodies.Single(b => b.Name == "twins, body 2 of 2"), shown: false);
        foreach (var node in new NodeId?[] { assembly.Id, null })
        {
            var file = Exports.Write(less with { Selected = node }, ShapeFormat.Step, cancellationToken: Token);
            var back = Read(file);
            Assert.Equal(["base", "pin 2", "red pin", "twins"], back.Children.Select(c => c.Label)); // one pin left: by its own name
            Assert.Single(back.Children[3].Solids());
            Assert.Contains("pin 1 and twins, body 2 of 2 are hidden", string.Join(" ", file.Warnings.Select(w => w.Message)));
        }

        var none = bodies.Aggregate(s, (st, b) => Bodies.Show(st, b, shown: false));
        Assert.Equal("swarf.export-all-hidden", Assert.Throws<ShapeExportException>(() => Write(none, ShapeFormat.Stl)).Code);
        Assert.Equal(6, Exports.Write(none, ShapeFormat.Stl, withHidden: true, cancellationToken: Token).Bodies);
    }

    [Theory]
    [InlineData("", "is of one shape")]
    [InlineData("small", "is of one shape")]
    [InlineData("big", "is on a body hidden in the view, so it isn't in the file")]
    public async Task An_assembly_that_isnt_turned_says_so_of_the_face_only_where_it_is_shown(string hide, string said)
    {
        var (big, small) = (Assembled.Box("block", 30, 20, 10), Assembled.Box("chip", 4, 3, 2));
        var together = Assembled.Assembly("both", Assembled.Part("big", big, Assembled.Grounded), Assembled.Part("small", small, Assembled.At(0, 0, 10)));
        var s = await Assembled.Evaluated(Graph.Of([big]), big.Id);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var put = PrintFace.PutOnBed(s, printed, Enumerable.Range(0, 6).Single(i => printed.Faces()[i].NormalAt().Y < -0.99));
        Assert.Null(put.Refusal);
        s = await Assembled.Evaluated(Graph.Of([big, small, together]) with { Settings = put.Graph.Settings }, together.Id);
        if (hide.Length > 0)
        {
            s = Bodies.Show(s, Bodies.Of(s, Shown.For(s)).Bodies.Single(b => b.Name == hide), shown: false);
        }

        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);

        Assert.Contains(said, Assert.Single(file.Warnings, w => w.Code == "swarf.export-not-turned").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_outline_a_part_selected_an_empty_assembly_and_a_list_with_one_are_refused_and_a_group_is_its_assembly()
    {
        var s = await Assembled.Evaluated(Model(out var assembly));
        ShapeExportException Refused(AppState of, ShapeFormat format) => Assert.Throws<ShapeExportException>(() => Write(of, format));
        Assert.Contains("is an assembly", Refused(s with { Selected = assembly.Id }, ShapeFormat.Svg).Message);
        var part = Refused(s with { Selected = assembly.Blocks[0].Nodes[1].Id }, ShapeFormat.Stl);
        Assert.Contains("is a part of an assembly", part.Message);
        Assert.Contains("the part's shape to have it alone", part.Try);

        var empty = Assembled.Assembly("nothing");
        var none = await Assembled.Evaluated(Graph.Of(Tray, empty), empty.Id);
        Assert.Contains("no parts", Refused(none, ShapeFormat.Step).Message);

        var list = Assembled.N(Flow.List).WithName("all").WithBlocks(Block.Of("items", assembly, Assembled.Box("beside", 1, 1, 1)));
        var listed = await Assembled.Evaluated(Graph.Of(Tray, Pin, Second, Away, Pair, list));
        foreach (var format in new[] { ShapeFormat.Step, ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Gltf, ShapeFormat.Brep })
        {
            Assert.Equal(Exports.AssemblyInList, Refused(listed, format).Code);
        }

        var group = Assembled.N(Flow.Group).WithName("design").WithBlocks(Block.Of("nodes", assembly));
        var grouped = await Assembled.Evaluated(Graph.Of(Tray, Pin, Second, Away, Pair, group));
        Assert.Equal(["base", "hinge pin", "hinge pin", "red pin", "twins"],
                     Read(Write(grouped, ShapeFormat.Step)).Children.Select(c => c.Label));
    }

    [Fact]
    public async Task Print_checks_refuse_it_Check_fit_takes_its_parts_and_Measure_adds_them_up()
    {
        var graph = Graph.Of(Tray, Pin, Assembled.Assembly("box", Assembled.Part("base", Tray), Assembled.Part("pin 1", Pin, Assembled.At(0, 0, 15)), Assembled.Part("pin 2", Pin, Assembled.At(50, 0, 0))));
        var s = await Assembled.Evaluated(graph);
        var refused = Assert.Throws<PrintCheckException>(() => PrintChecks.Run(s, Printer.Default, cancellationToken: Token));
        Assert.Equal("swarf.print-assembly", refused.Code);
        Assert.Contains("Select a part's shape", refused.Message);
        Assert.Null(PrintFace.Printed(s));

        var fit = FitChecks.Run(s, 0.2, cancellationToken: Token);
        Assert.Equal(["base", "pin 1", "pin 2"], fit.Bodies.Select(b => b.Name));
        Assert.Equal((0, 1), Assert.Single(fit.Pairs, p => p.Kind == FitKind.Overlap) is var over ? (over.A, over.B) : default);

        var size = Measuring.Overall(Shown.For(s)!.Shape, s.Graph.Settings, "it");
        Assert.Contains(size.Readings, r => r.Label == "Volume" && r.Note?.Contains("added up", StringComparison.Ordinal) == true);
        Assert.Contains("24080", string.Join(" ", size.Readings.SelectMany(r => r.Figures).Select(f => f.Text)).Replace(" ", "").Replace(",", ""));
    }
}
