using Kerf.Exchange;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Imports (D19 of docs/format-4.md; the roadmap's phase 3 "Import"): STEP as solids, STL as a mesh with its health, SVG
/// and DXF as sketches, each checked against figures worked independently: a solid of known size exported by Kerf and read
/// back, a box's triangles written out by hand, a drawing's points worked out by hand.
/// </summary>
public sealed class ImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A graph of one import node with its file in the document, worked out by the evaluator that caches nothing.</summary>
    internal static async Task<Value> Imported(string operation, string name, byte[] bytes, params (string Name, Argument Argument)[] more)
    {
        var node = Graphs.Node.Create(operation, 1, [("file", new Literal(ImportFiles.Embedded(name, bytes))), .. more]);
        var graph = Graph.Of(node);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        return results[node.Id];
    }

    [Fact]
    public async Task A_corner_too_far_out_is_given_in_the_files_unit_and_not_called_millimetres()
    {
        var text = "solid far\nfacet normal 0 0 1\nouter loop\nvertex 1e30 0 0\nvertex 1 0 0\nvertex 0 1 0\nendloop\nendfacet\nendsolid far\n";
        var error = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportMeshId, "far.stl", System.Text.Encoding.ASCII.GetBytes(text), ("unit", Choice("in"))));
        Assert.Equal("swarf.import-stl-not-finite", error.Code);
        var shown = Assert.IsType<ErrorValue>(InWords.In(error, NumberUnit.Inch));
        Assert.NotNull(shown.Detail);
        Assert.DoesNotContain(InWords.InMillimetres, shown.Detail, StringComparison.Ordinal); // the file's corners are in inches
    }

    private static byte[] Step(IShape shape, LengthUnit unit = LengthUnit.Millimeter)
    {
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(shape, stream, StepWriteOptions.Default with { FileUnit = unit, Timestamp = "2026-11-22T00:00:00" }).IsSuccess);
        return stream.ToArray();
    }

    // ----- STEP

    [Fact]
    public async Task A_STEP_of_a_box_written_by_Kerf_reads_back_with_the_same_volume_faces_and_box()
    {
        var box = global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape;
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "box.step", Step(box)));
        Assert.Equal(6000, value.Part.Volume, 6);
        Assert.Equal(6, value.Part.Faces().Count);
        Assert.Equal(12, value.Part.Edges().Count);
        var bounds = ((Shape)value.Part).Bounds().Value;
        Assert.Equal(10, bounds.Maximum.X - bounds.Minimum.X, 6);
        Assert.Equal(20, bounds.Maximum.Y - bounds.Minimum.Y, 6);
        Assert.Equal(30, bounds.Maximum.Z - bounds.Minimum.Z, 6);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-step-no-unit");
        Assert.Contains("box.step, in millimetres", value.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_STEP_in_inches_comes_in_at_its_true_size_in_millimetres_and_says_so()
    {
        // Kerf's writer converts a shape's millimetres to the unit it is told (from 0.10.0-offline.2, request 40; 0.9.0
        // labelled the millimetres as inches), so a 10 × 20 × 30 mm box written "in inches" holds inches, and read back
        // is 10 × 20 × 30 mm, never 25.4 times wrong either way.
        var bytes = Step(global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape, LengthUnit.Inch);
        Assert.Contains("'INCH'", Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "box.step", bytes));
        Assert.Equal(6000, value.Part.Volume, 3);
        Assert.Equal(30, ((Shape)value.Part).Bounds().Value.Maximum.Z - ((Shape)value.Part).Bounds().Value.Minimum.Z, 6);
        Assert.Contains("in inches, converted to mm", value.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_STEP_that_declares_no_unit_is_read_as_millimetres_and_warns()
    {
        var text = Encoding.ASCII.GetString(Step(global::Kerf.Construction.Primitives.Box(1, 2, 3).Value.Shape));
        var plain = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "box.step", Encoding.ASCII.GetBytes(text)));
        Assert.DoesNotContain(plain.Warnings, w => w.Code is "swarf.import-step-no-unit" or "swarf.import-step-units");
        Assert.Contains("box.step, in millimetres", plain.Summary, StringComparison.Ordinal);

        // Every context's length unit taken out of its list (the file then says no unit, as a careless writer's doesn't).
        var stripped = Regex.Replace(text, @"GLOBAL_UNIT_ASSIGNED_CONTEXT\s*\(\s*\(([^)]*)\)", m =>
            "GLOBAL_UNIT_ASSIGNED_CONTEXT((" + string.Join(",", m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries).Where(r => !LengthUnits(text).Contains(r))) + ")");
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "box.step", Encoding.ASCII.GetBytes(stripped)));
        var said = Assert.Single(value.Warnings, w => w.Code == "swarf.import-step-no-unit");
        Assert.StartsWith("box.step doesn't say what unit", said.Message, StringComparison.Ordinal);
        Assert.Equal(6, value.Part.Volume, 6);
        Assert.Contains("its unit not said", value.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_STEP_whose_unit_is_converted_but_unnamed_is_said_as_converted_never_as_millimetres_to_scale()
    {
        // CONVERSION_BASED_UNIT('', the inch's factor): Kerf converts by the factor, but warns of no unit (it drops an
        // empty name). "Scale it by 25.4" would make the part 25.4 times too large: it is said as converted, as it is.
        var text = Encoding.ASCII.GetString(Step(global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape, LengthUnit.Inch));
        var unnamed = Regex.Replace(text, @"CONVERSION_BASED_UNIT\s*\(\s*'INCH'", "CONVERSION_BASED_UNIT(''");
        Assert.NotEqual(text, unnamed);
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "box.step", Encoding.ASCII.GetBytes(unnamed)));
        Assert.Equal(6000, value.Part.Volume, 3);
        Assert.Contains("in a unit converted from another, converted to mm", value.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-step-no-unit");
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-step-unit-unnamed");
        Assert.DoesNotContain(value.Warnings, w => (w.Try ?? "").Contains("25.4", StringComparison.Ordinal) || w.Message.Contains("read as millimetres", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unnamed_unit_never_hides_a_part_with_no_unit_at_all()
    {
        // Two parts in inches, 'INCH' renamed '' everywhere: every context's length unit is the unnamed one, so the
        // unnamed notice alone. Then, in turn, each context's length unit taken out as well: that context's part is read
        // as millimetres (25.4 times too small, beside the rest), so the no-unit warning is given, naming it, with the
        // unnamed notice beside it (the review's pair-in-strip-1-unnamed.step).
        var assembly = new Assembly([new Part(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape, "left"), new Part(global::Kerf.Construction.Primitives.Cylinder(1, 2).Value.Shape.Moved(Placement.Translation(new Vector3D(5, 0, 0))), "right")], "both");
        var text = Regex.Replace(Encoding.ASCII.GetString(Step(assembly, LengthUnit.Inch)), @"CONVERSION_BASED_UNIT\s*\(\s*'INCH'", "CONVERSION_BASED_UNIT(''");
        var all = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "pair.step", Encoding.ASCII.GetBytes(text)));
        Assert.Single(all.Warnings, w => w.Code == "swarf.import-step-unit-unnamed");
        Assert.DoesNotContain(all.Warnings, w => w.Code == "swarf.import-step-no-unit");

        // The length units, an inch's record beginning CONVERSION_BASED_UNIT, not LENGTH_UNIT.
        HashSet<string> lengths = [.. Regex.Matches(text, @"#(\d+)\s*=\s*\([^;]*LENGTH_UNIT\s*\(").Select(m => "#" + m.Groups[1].Value)];
        Assert.NotEmpty(lengths);
        var lists = Regex.Matches(text, @"GLOBAL_UNIT_ASSIGNED_CONTEXT\s*\(\s*\(([^)]*)\)").ToList();
        Assert.True(lists.Count >= 3, $"{lists.Count} contexts");
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var list in lists)
        {
            var kept = string.Join(",", list.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries).Where(r => !lengths.Contains(r)));
            Assert.NotEqual(list.Groups[1].Value.Split(',').Length, kept.Split(',').Length);
            var group = list.Groups[1];
            var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "pair.step", Encoding.ASCII.GetBytes(text.Remove(group.Index, group.Length).Insert(group.Index, kept))));
            var missing = Assert.Single(value.Warnings, w => w.Code == "swarf.import-step-no-unit");
            Assert.Contains("read as millimetres", missing.Message, StringComparison.Ordinal);
            Assert.Contains(value.Warnings, w => w.Code == "swarf.import-step-unit-unnamed");
            named.UnionWith(new[] { "left", "right", "both" }.Where(n => missing.Detail?.Contains($"'{n}'", StringComparison.Ordinal) == true));
        }

        Assert.Equal(["both", "left", "right"], named.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_STEP_assembly_within_an_assembly_places_its_parts_by_every_assembly_above_them()
    {
        // A box in an inner assembly moved (10, 0, 5), itself in one moved (1, 2, 3); and a box at the top, unmoved. The
        // inner box comes in at (11, 2, 8), as the exported program reads it (Kerf.Modeling's ImportStep, its solids
        // placed): Swarf read it at the origin before 0.10.0-offline.3, its assemblies' placements left out.
        Placement At(double x, double y, double z) => Placement.Translation(new Vector3D(x, y, z));
        var inner = Kerf.Exchange.ModelNode.Assembly([Kerf.Exchange.ModelNode.Part(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape, "deep")], "inner", At(10, 0, 5));
        var outer = Kerf.Exchange.ModelNode.Assembly([inner, Kerf.Exchange.ModelNode.Part(global::Kerf.Construction.Primitives.Box(2, 2, 2).Value.Shape, "top")], "outer", At(1, 2, 3));
        using var stream = new MemoryStream();
        Assert.True(Kerf.Exchange.Step.Write(outer, stream, cancellationToken: Token).IsSuccess);
        var bytes = stream.ToArray();
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "nested.step", bytes));
        var solids = value.Part.Solids();
        Assert.Equal(2, solids.Count);
        var deep = ((Shape)solids[value.BodyNames.ToList().IndexOf("deep")]).Bounds().Value;
        Assert.True(Near(new Point3D(11, 2, 8), deep.Minimum), $"{deep.Minimum}");
        var top = ((Shape)solids[value.BodyNames.ToList().IndexOf("top")]).Bounds().Value;
        Assert.True(Near(new Point3D(1, 2, 3), top.Minimum), $"{top.Minimum}");

        // The exported program's reading, the same solids where they are.
        var exported = ((Shape)Importers.ImportStep(new MemoryStream(bytes), cancellationToken: Token).Value).Solids().Select(s => ((Shape)s).Bounds().Value.Minimum).ToList();
        Assert.Equal(2, exported.Count);
        Assert.All(solids, s => Assert.Contains(exported, e => Near(e, ((Shape)s).Bounds().Value.Minimum)));
    }

    [Fact]
    public async Task A_STEP_part_placed_in_two_assemblies_comes_in_at_each_place()
    {
        // From Kerf 0.10.0-offline.21 (its decisions 7001 to 7008, Swarf's request 70) a STEP model holds one node for a
        // shared part, in every place it is placed: one object, reached by two paths. Swarf's walk places it by each path,
        // so it comes in twice, once where each assembly puts it, each named.
        Placement At(double x, double y, double z) => Placement.Translation(new Vector3D(x, y, z));
        var peg = Kerf.Exchange.ModelNode.Part(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape, "peg");
        var left = Kerf.Exchange.ModelNode.Assembly([peg], "left", At(0, 0, 0));
        var right = Kerf.Exchange.ModelNode.Assembly([peg], "right", At(10, 0, 0));
        var both = Kerf.Exchange.ModelNode.Assembly([left, right], "both", At(0, 0, 0));
        using var stream = new MemoryStream();
        Assert.True(Kerf.Exchange.Step.Write(both, stream, cancellationToken: Token).IsSuccess);
        var bytes = stream.ToArray();
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "shared.step", bytes));
        var solids = value.Part.Solids();
        Assert.Equal(2, solids.Count);
        Assert.Equal(["peg", "peg"], value.BodyNames);
        var corners = solids.Select(s => ((Shape)s).Bounds().Value.Minimum).ToList();
        Assert.Contains(corners, c => Near(new Point3D(0, 0, 0), c));
        Assert.Contains(corners, c => Near(new Point3D(10, 0, 0), c));
        Assert.Equal(2, Volumes.Of(value.Part).Value, 6);
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-step-flattened");
    }

    [Fact]
    public async Task A_STEP_file_past_Kerfs_limits_or_that_faults_Kerfs_reader_is_said_so_never_as_unreadable_alone()
    {
        // Kerf 0.10.0-offline.21 (its decisions 7001 to 7008) refuses a file past its read limits before building any of it,
        // and gives a fault of its reader's own as a failure (engine.fault) where it threw. No small file is known to make
        // the reader fault, so both are planted where Swarf reads Kerf's answer.
        var box = Step(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape);
        using (KerfSeam.Faults((site, _) => site == "step-read"
                   ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("exchange.limit-exceeded"), "The STEP data's model has 1111111 nodes … (ReadLimits.MaxNodes).")
                       .WithValue("count", 1111111).WithValue(Kerf.DiagnosticValue.Limit, 1000000)]
                   : null))
        {
            var past = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportStepId, "many.step", box));
            Assert.Equal("swarf.import-too-large", past.Code);
            Assert.Equal("many.step is past the limits Swarf reads a STEP file within.", past.Message);
            Assert.StartsWith("It may be a file made to fill memory.", past.Try, StringComparison.Ordinal);
            Assert.Contains("ReadLimits.MaxNodes", past.Detail, StringComparison.Ordinal);
            Assert.False(FaultCodes.Of(past));
        }

        using (KerfSeam.Faults((site, _) => site == "step-read"
                   ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(KerfFaults.Fault), "The STEP data couldn't be read: Kerf's reader met a fault of its own (a NullReferenceException), which is a bug in Kerf.")]
                   : null))
        {
            var fault = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportStepId, "damaged.step", box));
            Assert.Equal(KerfFaults.Fault, fault.Code);
            Assert.Equal("Kerf couldn't read damaged.step: its reader met a fault of its own, a bug in Kerf. The file may be damaged too.", fault.Message);
            Assert.EndsWith(Explain.Report, fault.Try, StringComparison.Ordinal);
            Assert.Contains("NullReferenceException", fault.Detail, StringComparison.Ordinal);
            // A bug in Kerf, so Report a problem… is offered.
            Assert.True(FaultCodes.Of(fault));
        }
    }

    private static bool Near(Point3D a, Point3D b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6 && Math.Abs(a.Z - b.Z) < 1e-6;

    // A STEP text's length units, by their entity numbers ("#12").
    private static HashSet<string> LengthUnits(string text) =>
        [.. Regex.Matches(text, @"#(\d+)\s*=\s*\(\s*LENGTH_UNIT\s*\(").Select(m => "#" + m.Groups[1].Value)];

    [Fact]
    public async Task An_assembly_whose_parts_are_in_different_units_or_one_in_none_says_so_naming_the_parts()
    {
        // Kerf's reader checks every part's context (Kerf 0.10.0, its decision 4704), as Swarf's own reading of the units
        // did: each part's unit made metres in its turn gives two units, said; and each part's unit taken out is said too,
        // which Swarf's own reading missed where another part declared one.
        var assembly = new Assembly([new Part(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape, "left"), new Part(global::Kerf.Construction.Primitives.Cylinder(1, 2).Value.Shape.Moved(Placement.Translation(new Vector3D(5, 0, 0))), "right")], "both");
        var text = Encoding.ASCII.GetString(Step(assembly));
        var millimetres = Regex.Matches(text, @"#(\d+)\s*=\s*\(\s*LENGTH_UNIT\s*\(\s*\)[^;]*SI_UNIT\s*\(\s*\.MILLI\.\s*,\s*\.METRE\.\s*\)").ToList();
        Assert.True(millimetres.Count >= 2, $"{millimetres.Count} length units");
        foreach (var unit in millimetres)
        {
            var metres = text.Remove(unit.Index, unit.Length).Insert(unit.Index, unit.Value.Replace(".MILLI.", "$", StringComparison.Ordinal));
            var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "pair.step", Encoding.ASCII.GetBytes(metres)));
            var mixed = Assert.Single(value.Warnings, w => w.Code == "swarf.import-step-units");
            Assert.Contains("(metres and millimetres)", mixed.Message, StringComparison.Ordinal);
            Assert.Contains("in metres and millimetres, converted to mm", value.Summary, StringComparison.Ordinal);
        }

        var lists = Regex.Matches(text, @"GLOBAL_UNIT_ASSIGNED_CONTEXT\s*\(\s*\(([^)]*)\)").ToList();
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var list in lists)
        {
            var kept = string.Join(",", list.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries).Where(r => !LengthUnits(text).Contains(r)));
            var group = list.Groups[1];
            var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "pair.step", Encoding.ASCII.GetBytes(text.Remove(group.Index, group.Length).Insert(group.Index, kept))));
            var missing = Assert.Single(value.Warnings, w => w.Code == "swarf.import-step-no-unit");
            Assert.StartsWith("Some parts of pair.step don't say what unit", missing.Message, StringComparison.Ordinal);
            // The parts are Kerf's to name, in its words, kept as the detail.
            named.UnionWith(new[] { "left", "right", "both" }.Where(n => missing.Detail?.Contains($"'{n}'", StringComparison.Ordinal) == true));
        }

        Assert.Equal(["both", "left", "right"], named.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Several_solids_are_bodies_named_as_the_file_names_them()
    {
        var assembly = new Assembly([new Part(global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape, "left"), new Part(global::Kerf.Construction.Primitives.Cylinder(1, 2).Value.Shape.Moved(Placement.Translation(new Vector3D(5, 0, 0))), "right")], "both");
        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "pair.step", Step(assembly)));
        Assert.Equal(2, value.Part.Solids().Count);
        Assert.Equal(["left", "right"], value.BodyNames);
        Assert.Equal(1 + (2 * Math.PI), value.Part.Volume, 5);
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-step-flattened");
        Assert.Contains("2 bodies", value.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_STEP_of_a_surface_alone_is_an_error_saying_what_it_holds()
    {
        var error = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportStepId, "sheet.step", Step(global::Kerf.Construction.ShapeFactory.FromSurface(new PlaneSurface(new Plane3D(new CoordinateSystem(Frame3D.XY))), (new Interval(-5 * 0.5, 5 * 0.5), new Interval(-5 * 0.5, 5 * 0.5)), checkResult: true).Value)));
        Assert.Equal("swarf.import-step-no-solid", error.Code);
        Assert.Contains("1 face that is part of no solid", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_edge_too_short_for_Kerf_to_tell_from_its_whole_circle_is_said_as_it_is_read()
    {
        // Kerf 0.10.0-offline.13 (its decision 12001): an edge on a periodic curve spanning less of its parameter than the
        // kernel resolves (1e-9) was read as the whole curve, unsaid, and is now kept as the file gives it, with the warning
        // construction.piece-too-short. Kerf's own file (its StepShortPieceTests): a sliver of a plane between an arc of a
        // circle of radius 1e5, 5e-10 radians long, and its chord; set here beside a box, as Swarf imports solids.
        static string R(double v) { var t = v.ToString("R", CultureInfo.InvariantCulture); return t.Contains('.', StringComparison.Ordinal) ? t : t.Contains('E', StringComparison.Ordinal) ? t.Replace("E", ".E", StringComparison.Ordinal) : t + "."; }
        static string Sliver(double angle) => string.Join('\n',
            $"#100001=CARTESIAN_POINT('',({R(1e5)},0.,0.));", $"#100002=CARTESIAN_POINT('',({R(1e5 * Math.Cos(angle))},{R(1e5 * Math.Sin(angle))},0.));",
            "#100011=VERTEX_POINT('',#100001);", "#100012=VERTEX_POINT('',#100002);",
            "#100020=DIRECTION('',(0.,0.,1.));", "#100021=DIRECTION('',(1.,0.,0.));", "#100019=DIRECTION('',(0.,-1.,0.));",
            "#100022=CARTESIAN_POINT('',(0.,0.,0.));", "#100025=AXIS2_PLACEMENT_3D('',#100022,#100020,#100021);",
            $"#100030=CIRCLE('',#100025,{R(1e5)});",
            "#100033=VECTOR('',#100019,1.);", "#100034=LINE('',#100002,#100033);", "#100036=PLANE('',#100025);",
            "#100040=EDGE_CURVE('',#100011,#100012,#100030,.T.);", "#100041=EDGE_CURVE('',#100012,#100011,#100034,.T.);",
            "#100050=ORIENTED_EDGE('',*,*,#100040,.T.);", "#100051=ORIENTED_EDGE('',*,*,#100041,.T.);",
            "#100060=EDGE_LOOP('',(#100050,#100051));", "#100062=FACE_OUTER_BOUND('',#100060,.T.);",
            "#100064=ADVANCED_FACE('',(#100062),#100036,.T.);", "#100065=OPEN_SHELL('',(#100064));", "#100066=SHELL_BASED_SURFACE_MODEL('',(#100065));",
            "#100070=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT(.MILLI.,.METRE.));", "#100071=(NAMED_UNIT(*)PLANE_ANGLE_UNIT()SI_UNIT($,.RADIAN.));",
            "#100072=(NAMED_UNIT(*)SI_UNIT($,.STERADIAN.)SOLID_ANGLE_UNIT());",
            "#100073=UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-07),#100070,'distance_accuracy_value','');",
            "#100074=(GEOMETRIC_REPRESENTATION_CONTEXT(3)GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#100073))GLOBAL_UNIT_ASSIGNED_CONTEXT((#100070,#100071,#100072))REPRESENTATION_CONTEXT('',''));",
            "#100075=MANIFOLD_SURFACE_SHAPE_REPRESENTATION('',(#100066),#100074);",
            "#100080=APPLICATION_CONTEXT('automotive design');", "#100081=PRODUCT_CONTEXT('',#100080,'mechanical');", "#100082=PRODUCT('sliver','sliver','',(#100081));",
            "#100083=PRODUCT_DEFINITION_FORMATION('','',#100082);", "#100084=PRODUCT_DEFINITION_CONTEXT('part definition',#100080,'design');",
            "#100085=PRODUCT_DEFINITION('','',#100083,#100084);", "#100086=PRODUCT_DEFINITION_SHAPE('','',#100085);", "#100087=SHAPE_DEFINITION_REPRESENTATION(#100086,#100075);",
            "");
        var box = Encoding.ASCII.GetString(Step(global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape));
        var end = box.LastIndexOf("ENDSEC;", StringComparison.Ordinal);
        byte[] With(double angle) => Encoding.ASCII.GetBytes(box.Insert(end, Sliver(angle)));

        var value = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "sliver.step", With(5e-10)));
        Assert.Equal(1000, value.Part.Volume, 6);
        var said = Assert.Single(value.Warnings, w => w.Code == "swarf.import-step-piece-too-short");
        Assert.Equal("Some edges of sliver.step are pieces of a circle or other closed curve too short for Kerf to tell from the whole curve. " +
                     "Kerf kept them as the file gives them; where one is on a solid imported, a cut, fillet or other operation that meets it may take it for the whole curve, or fail.", said.Message);
        Assert.StartsWith("Look over the result", said.Try, StringComparison.Ordinal);
        // Kerf's words count the edges and name them by the file's numbers.
        Assert.Contains("1 edge of the STEP data (#100040)", said.Detail, StringComparison.Ordinal);
        // The sliver, a face of no solid, is left out and said, as any is; Kerf's words name the edge by the file's number, not
        // by a shape, so the warning says "where one is on a solid imported", true here, where it isn't, and where it is.
        Assert.Contains(value.Warnings, w => w.Code == "swarf.import-step-left-out");

        // Ten times longer, it is resolved, and nothing is said of it.
        var longer = Assert.IsType<PartValue>(await Imported(BuiltIn.ImportStepId, "sliver.step", With(5e-9)));
        Assert.DoesNotContain(longer.Warnings, w => w.Code == "swarf.import-step-piece-too-short");
    }

    [Fact]
    public async Task A_drawings_arc_too_short_for_Kerf_to_resolve_is_read_as_its_chord_never_as_the_whole_circle()
    {
        // Kerf 0.10.0-offline.12 made an arc spanning less than 1e-9 of its angle the whole circle, unsaid: a DXF arc of
        // radius 2 from 10° to 10.00000000001° came in as an edge 4π long, a whole circle beside the square. Offline.13
        // refuses it (construction.piece-too-short, its decision 12001), which failed the whole drawing. It is its chord to
        // within r·θ²/8, so it is read as that: here 3.5e-13 long, shorter than a path closes by, dropped and said.
        const string tiny = "0\r\nARC\r\n10\r\n20\r\n20\r\n0\r\n40\r\n2\r\n50\r\n10\r\n51\r\n10.00000000001\r\n";
        var sketch = await Drawing("tiny.dxf", Dxf(4, Square + tiny));
        Assert.Equal(4, sketch.Sketch.Area, 9);
        Assert.Equal(8, sketch.Sketch.Edges().Sum(e => e.Length), 9);
        Assert.DoesNotContain(sketch.Sketch.Edges(), e => e.GeometryKind == GeometryKind.Circle);
        // Dropped, it is said once, as an arc of no size.
        Assert.Contains("1 circles and arcs of no size", Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message, StringComparison.Ordinal);

        // At a radius of 1e5 and 5e-10 radians (2.8647889757e-8°) the chord is 5e-5 long, and kept, a line.
        const string far = "0\r\nARC\r\n10\r\n0\r\n20\r\n0\r\n40\r\n100000\r\n50\r\n0\r\n51\r\n2.8647889757e-8\r\n";
        var chord = await Drawing("far.dxf", Dxf(4, Square + far));
        Assert.Equal(4, chord.Sketch.Area, 9);
        var line = Assert.Single(chord.Sketch.Edges(), e => e.Center().X > 1000);
        Assert.Equal(GeometryKind.Line, line.GeometryKind);
        Assert.Equal(5e-5, line.Length, 12);

        // Should a sketch or an import come to such a piece some other way, it is said as a curve drawn too short; any other
        // operation's, as an edge it made, never with advice to draw a line.
        var piece = ErrorValue.From(Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("construction.piece-too-short"), "Kerf's words."));
        var sketched = Explain.Error(Flow.Sketch, "Sketch", null, piece);
        Assert.Equal("A curve of the sketch is a piece of a circle or other closed curve too short for Kerf to tell from the whole curve, so Kerf refused it rather than make the whole curve.", sketched.Message);
        Assert.StartsWith("Find the tiny arc", sketched.Try, StringComparison.Ordinal);
        Assert.StartsWith("A curve of the import drawing is", Explain.Error(BuiltIn.ImportDrawingId, "Import drawing", null, piece).Message, StringComparison.Ordinal);
        var filleted = Explain.Error("op.fillet", "Fillet", null, piece);
        Assert.Equal("Making the fillet, Kerf came to a piece of a circle or other closed curve too short to tell from the whole curve, so it refused it rather than make the whole curve.", filleted.Message);
        Assert.Equal("Change a size of the fillet a little (0.01 mm will do), so that no edge it makes is that short a piece of a curve.", filleted.Try);
        Assert.DoesNotContain("line", filleted.Try, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.01, 9e-9)]
    [InlineData(0.01, 1e-8)]
    [InlineData(0.01, 1.1e-8)]
    [InlineData(1.0, 9e-9)]
    [InlineData(1.0, 1e-8)]
    [InlineData(1.0, 1.1e-8)]
    [InlineData(1000.0, 9e-9)]
    [InlineData(1000.0, 1e-8)]
    [InlineData(1000.0, 1.1e-8)]
    public async Task A_drawings_arc_either_side_of_the_chord_threshold_is_read_without_error(double radius, double span)
    {
        // Under 1e-8 rad an arc is read as its chord, as Kerf refuses one under 1e-9 and Swarf's degrees can carry a span
        // just over that just under it (the review's 3 of 957 spans, such as 3.14 to 3.140000001); over it, an arc. Never an
        // error, never a whole circle; a chord of no length is dropped and said as left out.
        var entity = FormattableString.Invariant($"0\r\nARC\r\n10\r\n500\r\n20\r\n0\r\n40\r\n{radius:R}\r\n50\r\n179.908747671078\r\n51\r\n{179.908747671078 + span * 180 / Math.PI:R}\r\n");
        var value = await Imported(BuiltIn.ImportDrawingId, "edge.dxf", Encoding.UTF8.GetBytes(Dxf(4, Square + entity)));
        var sketch = Assert.IsType<SketchValue>(value);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
            $"r {radius} span {span}: edges {string.Join(" ", sketch.Sketch.Edges().Select(e => $"{e.GeometryKind}:{e.Length:R}"))} | {string.Join(" | ", sketch.Warnings.Select(w => w.Code + ": " + w.Message))}"));
        Assert.Equal(4, sketch.Sketch.Area, 9);
        Assert.DoesNotContain(sketch.Sketch.Edges(), e => e.GeometryKind == GeometryKind.Circle && e.Length > 2 * Math.PI * radius * 0.5);
        // The arc's place: 3.14 rad round its centre at (500, 0), far from the square at the origin.
        var at = (X: 500 + radius * Math.Cos(3.14), Y: radius * Math.Sin(3.14));
        var arc = sketch.Sketch.Edges().Where(e => Math.Abs(e.Center().X - at.X) < 1e-3 && Math.Abs(e.Center().Y - at.Y) < 1e-3).ToList();
        if (span < 1e-8 * 0.99)
        {
            // Its chord: at a kilometre 9e-6 long, a line, the path nearly closed and said so; shorter than the 1e-6 a path
            // closes by, dropped and said as left out, never vanishing unsaid.
            Assert.DoesNotContain(arc, e => e.GeometryKind == GeometryKind.Circle);
            if (radius * span < DrawingSketch.Closes)
            {
                Assert.Contains("circles and arcs of no size", Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(radius * span, Assert.Single(arc, e => e.GeometryKind == GeometryKind.Line).Length, 9);
            }
        }
        else if (span > 1e-8 * 1.01 && radius * span > DrawingSketch.Closes)
        {
            Assert.Equal(radius * span, Assert.Single(arc, e => e.GeometryKind == GeometryKind.Circle).Length, 9);
        }

        // Whatever came of it, something is said unless the arc is in the sketch.
        Assert.True(arc.Count > 0 || sketch.Warnings.Count > 0, "the arc vanished unsaid");
    }

    [Fact]
    public async Task Data_that_isnt_STEP_is_an_error_in_Swarfs_words_with_Kerfs_as_the_detail()
    {
        var error = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportStepId, "nonsense.step", Encoding.ASCII.GetBytes("hello, this is not STEP")));
        Assert.Equal("swarf.import-step-unreadable", error.Code);
        Assert.StartsWith("nonsense.step isn't a STEP file", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_imported_solid_is_a_solid_like_any_other_cut_and_exported()
    {
        var file = new Literal(ImportFiles.Embedded("box.step", Step(global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape)));
        var imported = Graphs.Node.Create(BuiltIn.ImportStepId, 1, ("file", file));
        var tool = Graphs.Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(100)));
        var cut = Graphs.Node.Create("op.cut", 1, ("target", Ref(imported)), ("tool", Ref(tool)));
        var graph = Graph.Of(imported, tool, cut);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        var made = Assert.IsType<PartValue>(results[cut.Id]);
        Assert.True(made.Part.Volume < 6000);
        var stl = ShapeExport.Write(graph, results, ShapeFormat.Stl, cut.Id, Token);
        Assert.NotEmpty(stl.Data);
    }

    // ----- STL

    /// <summary>A box's 12 triangles as ASCII STL, wound to face out, with a choice of one taken out or flipped.</summary>
    internal static byte[] BoxStl(double x = 10, double y = 20, double z = 30, int? without = null, int? flipped = null, bool inside = false, string newline = "\r\n")
    {
        double[][] v = [[0, 0, 0], [x, 0, 0], [x, y, 0], [0, y, 0], [0, 0, z], [x, 0, z], [x, y, z], [0, y, z]];
        int[][] quads = [[0, 3, 2, 1], [4, 5, 6, 7], [0, 1, 5, 4], [2, 3, 7, 6], [1, 2, 6, 5], [3, 0, 4, 7]];
        var s = new StringBuilder("solid box" + newline);
        var n = 0;
        foreach (var q in quads)
        {
            foreach (var t in new[] { new[] { q[0], q[1], q[2] }, new[] { q[0], q[2], q[3] } })
            {
                var corners = (n == flipped) != inside ? new[] { t[0], t[2], t[1] } : t;
                if (n++ == without)
                {
                    continue;
                }

                s.Append("  facet normal 0 0 0").Append(newline).Append("    outer loop").Append(newline);
                foreach (var c in corners)
                {
                    s.Append(CultureInfo.InvariantCulture, $"      vertex {v[c][0]} {v[c][1]} {v[c][2]}").Append(newline);
                }

                s.Append("    endloop").Append(newline).Append("  endfacet").Append(newline);
            }
        }

        return Encoding.ASCII.GetBytes(s.Append("endsolid box").Append(newline).ToString());
    }

    [Fact]
    public async Task An_STL_of_a_box_is_a_mesh_of_12_triangles_closed_with_the_boxs_volume()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "box.stl", BoxStl()));
        var health = mesh.Health;
        Assert.Equal(12, health.Triangles);
        Assert.Equal(8, health.Nodes);
        Assert.True(health.Closed);
        Assert.False(health.InsideOut);
        Assert.Equal(0, health.Crossings);
        Assert.Equal(1, health.Pieces);
        Assert.Equal(6000, health.Volume!.Value, 6);
        Assert.Equal(new Vector3D(10, 20, 30), health.Size);
        Assert.True(health.Sound);
        Assert.Equal("mesh, 12 triangles, 10 × 20 × 30 mm, closed, 6,000 mm³", mesh.Summary);
        // STL says no unit: the assumption is said, with the size, so a 25.4 times mistake is plain.
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.mesh-unit-assumed" && w.Message.Contains("10 × 20 × 30 mm", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_STL_in_inches_comes_in_254_times_larger()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "box.stl", BoxStl(1, 2, 3), ("unit", Choice("in"))));
        Assert.Equal(new Vector3D(25.4, 50.8, 76.2).X, mesh.Health.Size.X, 4);
        Assert.Equal(76.2, mesh.Health.Size.Z, 4);
        Assert.Equal(6 * Math.Pow(25.4, 3), mesh.Health.Volume!.Value, 0);
        Assert.DoesNotContain(mesh.Warnings, w => w.Code == "swarf.mesh-unit-assumed");
    }

    [Fact]
    public async Task A_box_with_a_triangle_missing_has_a_hole_and_no_volume()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "holed.stl", BoxStl(without: 4)));
        Assert.Equal(11, mesh.Health.Triangles);
        Assert.False(mesh.Health.Closed);
        Assert.Equal(1, mesh.Health.Holes);
        Assert.Equal(3, mesh.Health.OpenEdges);
        Assert.Null(mesh.Health.Volume);
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.mesh-open");
        Assert.Contains("not closed: 1 hole (3 open edges)", mesh.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_box_with_a_triangle_flipped_is_said_to_be_wound_against_its_neighbours()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "flipped.stl", BoxStl(flipped: 7)));
        Assert.True(mesh.Health.Closed);
        Assert.Equal(3, mesh.Health.FlippedEdges);
        Assert.False(mesh.Health.Sound);
        // Kerf measures it with the triangle turned round, and that is said beside the figure (C28, 4 December 2026).
        Assert.Equal(6000, mesh.Health.Volume!.Value, 6);
        Assert.Equal("1 triangle turned round to face out", mesh.Health.VolumeTurned);
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.mesh-flipped");
    }

    [Fact]
    public async Task A_box_wound_inwards_is_inside_out()
    {
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "inside.stl", BoxStl(inside: true)));
        Assert.True(mesh.Health.InsideOut);
        Assert.Contains(mesh.Warnings, w => w.Code == "swarf.mesh-inside-out");
    }

    [Fact]
    public void Two_triangles_through_each_other_are_found_crossing()
    {
        // One triangle in the plane z = 0 and one standing through its middle, sharing no corner.
        var mesh = new Triangles([0, 0, 0, 10, 0, 0, 0, 10, 0, 2, 2, -1, 2, 2, 1, 3, 3, 0.5], [0, 1, 2, 3, 4, 5]);
        Assert.Equal(1, MeshHealth.Of(mesh, "mm", Token).Crossings);
        var apart = new Triangles([0, 0, 0, 10, 0, 0, 0, 10, 0, 2, 2, 1, 2, 2, 3, 3, 3, 2], [0, 1, 2, 3, 4, 5]);
        Assert.Equal(0, MeshHealth.Of(apart, "mm", Token).Crossings);
    }

    [Fact]
    public async Task A_binary_STL_claiming_four_billion_triangles_is_refused_before_it_is_read()
    {
        var bytes = new byte[84 + 50];
        BitConverter.GetBytes(uint.MaxValue).CopyTo(bytes, 80);
        var error = Assert.IsType<ErrorValue>(await Imported(BuiltIn.ImportMeshId, "liar.stl", bytes));
        Assert.True(error.Code is "swarf.import-too-large" or "swarf.import-stl-unreadable", error.Code);
    }

    [Fact]
    public async Task A_binary_STL_of_many_triangles_is_read_exactly()
    {
        // 10,800 triangles: Kerf 0.9.0 read none from this sound binary file, and Kerf 0.10.0-offline.2 does
        // (docs/kerf-requests.md 39). Swarf's own reader still reads it, until a lane of its own takes Kerf's.
        var bytes = ImportCostTests.Grid(30);
        Assert.True(Importers.ImportStl(new MemoryStream(bytes), cancellationToken: Token).IsSuccess);
        var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "grid.stl", bytes));
        Assert.Equal(10_800, mesh.Health.Triangles);
        Assert.True(mesh.Health.Sound);
        Assert.Equal(1_000_000, mesh.Health.Volume!.Value, 3);
    }

    [Fact]
    public async Task A_sound_mesh_is_made_a_solid_with_its_volume_and_a_faulty_one_is_refused_saying_why()
    {
        var file = new Literal(ImportFiles.Embedded("box.stl", BoxStl()));
        var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", file));
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(mesh, solid), Token);
        var part = Assert.IsType<PartValue>(results[solid.Id]);
        Assert.Equal(6000, part.Part.Volume, 6);
        Assert.Equal(6, part.Part.Faces().Count); // the twelve triangles' faces merged where they lie in one plane

        var holed = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("holed.stl", BoxStl(without: 0)))));
        var refused = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(holed)));
        var after = await new Evaluator { Caches = false }.Evaluate(Graph.Of(holed, refused), Token);
        var error = Assert.IsType<ErrorValue>(after[refused.Id]);
        // Kerf's check, in Swarf's words, naming the mesh and its file (C28, Kerf request 38).
        Assert.Equal("swarf.mesh-open", error.Code);
        Assert.Contains("The mesh (holed.stl) can't be made a solid: it isn't closed", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.Detail); // Kerf's own words, under Swarf's
    }

    [Fact]
    public async Task A_mesh_reads_the_same_in_a_culture_with_a_decimal_comma()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var mesh = Assert.IsType<MeshValue>(await Imported(BuiltIn.ImportMeshId, "box.stl", BoxStl(1.5, 2.25, 3)));
            Assert.Equal(1.5 * 2.25 * 3, mesh.Health.Volume!.Value, 6);
            Assert.Contains("1.5 × 2.25 × 3 mm", mesh.Summary, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // ----- SVG

    private static async Task<SketchValue> Drawing(string name, string text, params (string Name, Argument Argument)[] more) =>
        Assert.IsType<SketchValue>(await Imported(BuiltIn.ImportDrawingId, name, Encoding.UTF8.GetBytes(text), more));

    [Fact]
    public async Task An_SVG_rectangle_in_millimetres_is_a_face_of_its_size_with_Y_up()
    {
        var sketch = await Drawing("r.svg", """<svg xmlns="http://www.w3.org/2000/svg" width="100mm" height="50mm" viewBox="0 0 100 50"><rect x="10" y="5" width="30" height="20"/></svg>""");
        Assert.Equal(600, sketch.Sketch.Area, 9);
        var b = ((Shape)sketch.Sketch).Bounds().Value;
        // SVG's Y runs down: y 5 to 25 is −25 to −5 with Y up, as Swarf's own export writes it.
        Assert.Equal((10, -25, 40, -5), (Math.Round(b.Minimum.X, 9), Math.Round(b.Minimum.Y, 9), Math.Round(b.Maximum.X, 9), Math.Round(b.Maximum.Y, 9)));
    }

    [Fact]
    public async Task An_SVG_with_no_size_is_in_pixels_at_96_an_inch()
    {
        var sketch = await Drawing("px.svg", """<svg xmlns="http://www.w3.org/2000/svg"><rect width="96" height="96"/></svg>""");
        Assert.Equal(25.4 * 25.4, sketch.Sketch.Area, 9);
    }

    [Fact]
    public async Task Nested_transforms_and_every_path_command_land_where_a_hand_calculation_says()
    {
        // translate(10,0) then scale(2) about the group: a point (x, y) of the path is at (10 + 2x, 2y) in user units, which
        // are millimetres here, then Y negated. The path: a move, a line, a horizontal and a vertical line, relative too, a
        // cubic and a smooth cubic, a quadratic and a smooth quadratic, and an arc, closed.
        var svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="100mm" height="100mm" viewBox="0 0 100 100">
              <g transform="translate(10,0)">
                <g transform="scale(2)">
                  <path d="M0,0 L10,0 h5 v5 l-5,5 C10,12 8,14 6,14 S2,12 2,10 Q1,8 0,6 T0,2 A1 1 0 0 1 0,0 z"/>
                </g>
              </g>
            </svg>
            """;
        var drawing = SvgReader.Read(Encoding.UTF8.GetBytes(svg), Token);
        var path = Assert.Single(drawing.Paths);
        Assert.True(path.Closed);
        var starts = path.Pieces.Select(p => (Math.Round(p.Start.X, 9), Math.Round(p.Start.Y, 9))).ToList();
        Assert.Equal([(10, 0), (30, 0), (40, 0), (40, -10), (30, -20), (22, -28), (14, -20), (10, -12), (10, -4)], starts);
        Assert.IsType<LinePiece>(path.Pieces[0]);
        Assert.Equal(4, Assert.IsType<BezierPiece>(path.Pieces[4]).Points.Count);
        // S's first control point is the last one's reflection: (2·6 − 8, 2·14 − 14) = (4, 14), so (18, −28).
        Assert.Equal(new P2(18, -28), Assert.IsType<BezierPiece>(path.Pieces[5]).Points[1]);
        Assert.Equal(3, Assert.IsType<BezierPiece>(path.Pieces[6]).Points.Count);
        // T's control point is Q's reflected: (2·0 − 1, 2·6 − 8) = (−1, 4), so (8, −8).
        Assert.Equal(new P2(8, -8), Assert.IsType<BezierPiece>(path.Pieces[7]).Points[1]);
        var arc = Assert.IsType<ConicPiece>(path.Pieces[8]);
        Assert.Equal(2, arc.Major, 9); // a radius of 1, scaled by 2
        Assert.Equal(10, Math.Round(arc.End.X, 9));
        Assert.Equal(0, Math.Round(arc.End.Y, 9));
    }

    [Fact]
    public async Task An_SVG_of_outlines_has_a_circle_inside_a_rectangle_as_a_hole_by_the_even_odd_rule()
    {
        // Lines with no fill, as a laser file is drawn: what a cutter reads (C28).
        var sketch = await Drawing("plate.svg", """
            <svg xmlns="http://www.w3.org/2000/svg" width="40mm" height="20mm" viewBox="0 0 40 20">
              <g fill="none" stroke="black"><rect width="40" height="20"/><circle cx="10" cy="10" r="3"/><circle cx="10" cy="10" r="1"/></g>
            </svg>
            """);
        // The ring between the circles is a hole; the small circle inside it a face again.
        Assert.Equal(800 - (9 * Math.PI) + Math.PI, sketch.Sketch.Area, 6);
        Assert.Equal(2, sketch.Sketch.Faces().Count);
        Assert.Contains(sketch.Sketch.Edges(), e => e.GeometryKind == GeometryKind.Circle);
    }

    [Fact]
    public async Task What_an_SVG_holds_that_isnt_a_curve_is_left_out_and_said_by_kind_and_count()
    {
        var sketch = await Drawing("mixed.svg", """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="10mm" height="10mm" viewBox="0 0 10 10">
              <rect width="5" height="5"/>
              <text x="1" y="1">Hello</text><text x="1" y="2">again</text>
              <image xlink:href="file:///etc/passwd" width="1" height="1"/>
              <use xlink:href="other.svg#part"/>
              <rect width="1" height="1" style="display:none"/>
            </svg>
            """);
        var note = Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-left-out");
        Assert.Contains("2 text", note.Message, StringComparison.Ordinal);
        Assert.Contains("1 images", note.Message, StringComparison.Ordinal);
        Assert.Contains("1 copies of other shapes", note.Message, StringComparison.Ordinal);
        Assert.Contains("1 hidden shapes", note.Message, StringComparison.Ordinal);
        Assert.Equal(25, sketch.Sketch.Area, 9);
    }

    [Fact]
    public void An_SVG_with_entities_is_refused_and_none_is_ever_expanded_or_fetched()
    {
        // A billion laughs: refused, never expanded.
        var laughs = """
            <?xml version="1.0"?>
            <!DOCTYPE svg [<!ENTITY a "lol"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;">]>
            <svg xmlns="http://www.w3.org/2000/svg"><text>&c;</text></svg>
            """;
        Assert.Equal("swarf.import-svg-unreadable", Assert.Throws<ImportException>(() => SvgReader.Read(Encoding.UTF8.GetBytes(laughs), Token)).Code);
        // An external entity: never read.
        var external = """
            <?xml version="1.0"?>
            <!DOCTYPE svg [<!ENTITY x SYSTEM "file:///etc/passwd">]>
            <svg xmlns="http://www.w3.org/2000/svg"><text>&x;</text></svg>
            """;
        Assert.Equal("swarf.import-svg-unreadable", Assert.Throws<ImportException>(() => SvgReader.Read(Encoding.UTF8.GetBytes(external), Token)).Code);
        // A DOCTYPE alone, as Illustrator writes one, is passed over.
        var doctype = """
            <?xml version="1.0"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg xmlns="http://www.w3.org/2000/svg" width="1mm" height="1mm" viewBox="0 0 1 1"><rect width="1" height="1"/></svg>
            """;
        Assert.Single(SvgReader.Read(Encoding.UTF8.GetBytes(doctype), Token).Paths);
    }

    [Fact]
    public void An_SVG_in_UTF_16_with_a_byte_order_mark_and_CR_LF_reads_as_in_UTF_8()
    {
        var text = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"2mm\"\r\n height=\"2mm\" viewBox=\"0 0 2 2\">\r\n<rect width=\"2\" height=\"1\"/>\r\n</svg>\r\n";
        var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray();
        var piece = Assert.Single(SvgReader.Read(utf16, Token).Paths).Pieces[1];
        Assert.Equal(new P2(2, 0), piece.Start);
    }

    [Fact]
    public async Task A_path_whose_ends_nearly_meet_is_left_open_and_said_with_its_gap()
    {
        var sketch = await Drawing("gap.svg", """<svg xmlns="http://www.w3.org/2000/svg" width="10mm" height="10mm" viewBox="0 0 10 10"><path d="M0 0 L5 0 L5 5 L0 5 L0 0.01" fill="none" stroke="black"/></svg>""");
        Assert.Empty(sketch.Sketch.Faces());
        var note = Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-nearly-closed");
        Assert.Contains("a gap of 0.01 mm", note.Message, StringComparison.Ordinal);
    }

    /// <summary>A sketch Swarf's own SVG and DXF export writes, read back: the same outline, where it was.</summary>
    [Fact]
    public async Task What_Swarfs_own_SVG_and_DXF_export_wrote_reads_back_as_the_same_sketch()
    {
        var slot = Placement.At(new Point3D(7, -3, 0)) * (new SlotOverall(40, 10) - new Circle(2).Shape);
        var outline = Outlines.Of(slot, Frame3D.XY, "The slot", ExportSettings.Default);
        foreach (var (name, bytes) in new[] { ("slot.svg", Outlines.Svg(outline)), ("slot.dxf", Outlines.Dxf(outline, ExportSettings.Default, Token).Data) })
        {
            var back = Assert.IsType<SketchValue>(await Imported(BuiltIn.ImportDrawingId, name, bytes));
            Assert.Equal(slot.Area, back.Sketch.Area, 6);
            var (a, b) = (((Shape)slot).Bounds().Value, ((Shape)back.Sketch).Bounds().Value);
            Assert.Equal(a.Minimum.X, b.Minimum.X, 6);
            Assert.Equal(a.Minimum.Y, b.Minimum.Y, 6);
            Assert.Equal(a.Maximum.X, b.Maximum.X, 6);
            Assert.Equal(a.Maximum.Y, b.Maximum.Y, 6);
            Assert.Single(back.Sketch.Faces());
            Assert.Contains(back.Sketch.Edges(), e => e.GeometryKind == GeometryKind.Circle); // arcs and the circle kept as such
            Assert.DoesNotContain(back.Warnings, w => w.Code != "swarf.import-drawing-left-out");
        }
    }

    // ----- DXF

    private static string Dxf(int? insunits, string entities) =>
        "0\r\nSECTION\r\n2\r\nHEADER\r\n" + (insunits is { } u ? $"9\r\n$INSUNITS\r\n70\r\n{u}\r\n" : "") + "0\r\nENDSEC\r\n" +
        "0\r\nSECTION\r\n2\r\nENTITIES\r\n" + entities + "0\r\nENDSEC\r\n0\r\nEOF\r\n";

    private const string Square = "0\r\nLWPOLYLINE\r\n8\r\n0\r\n90\r\n4\r\n70\r\n1\r\n10\r\n0\r\n20\r\n0\r\n10\r\n2\r\n20\r\n0\r\n10\r\n2\r\n20\r\n2\r\n10\r\n0\r\n20\r\n2\r\n";

    [Fact]
    public async Task A_DXF_in_inches_comes_in_254_times_larger_than_the_same_in_millimetres()
    {
        var mm = await Drawing("mm.dxf", Dxf(4, Square));
        var inches = await Drawing("in.dxf", Dxf(1, Square));
        Assert.Equal(4, mm.Sketch.Area, 9);
        Assert.Equal(4 * 25.4 * 25.4, inches.Sketch.Area, 6);
        var none = await Drawing("none.dxf", Dxf(null, Square));
        Assert.Contains(none.Warnings, w => w.Code == "swarf.import-dxf-no-unit");
        var chosen = await Drawing("none.dxf", Dxf(null, Square), ("unit", Choice("in")));
        Assert.Equal(4 * 25.4 * 25.4, chosen.Sketch.Area, 6);
    }

    [Fact]
    public async Task A_DXF_polyline_with_bulges_is_lines_and_arcs()
    {
        // A slot: two lines and two half circles (a bulge of 1 is a half turn counter-clockwise).
        var slot = "0\r\nLWPOLYLINE\r\n90\r\n4\r\n70\r\n1\r\n10\r\n0\r\n20\r\n0\r\n10\r\n10\r\n20\r\n0\r\n42\r\n1\r\n10\r\n10\r\n20\r\n4\r\n10\r\n0\r\n20\r\n4\r\n42\r\n1\r\n";
        var sketch = await Drawing("slot.dxf", Dxf(4, slot));
        Assert.Equal(40 + (Math.PI * 4), sketch.Sketch.Area, 6);
        Assert.Equal(2, sketch.Sketch.Edges().Count(e => e.GeometryKind == GeometryKind.Circle));
    }

    [Fact]
    public async Task A_DXFs_circle_arc_ellipse_and_spline_are_their_own_kinds_and_its_text_is_left_out()
    {
        var entities =
            "0\r\nCIRCLE\r\n10\r\n0\r\n20\r\n0\r\n40\r\n5\r\n" +
            "0\r\nARC\r\n10\r\n20\r\n20\r\n0\r\n40\r\n2\r\n50\r\n0\r\n51\r\n90\r\n" +
            "0\r\nELLIPSE\r\n10\r\n40\r\n20\r\n0\r\n11\r\n6\r\n21\r\n0\r\n40\r\n0.5\r\n41\r\n0\r\n42\r\n6.283185307179586\r\n" +
            "0\r\nSPLINE\r\n70\r\n8\r\n71\r\n3\r\n72\r\n8\r\n73\r\n4\r\n40\r\n0\r\n40\r\n0\r\n40\r\n0\r\n40\r\n0\r\n40\r\n1\r\n40\r\n1\r\n40\r\n1\r\n40\r\n1\r\n" +
            "10\r\n60\r\n20\r\n0\r\n10\r\n61\r\n20\r\n1\r\n10\r\n62\r\n20\r\n1\r\n10\r\n63\r\n20\r\n0\r\n" +
            "0\r\nTEXT\r\n1\r\nHello\r\n0\r\nHATCH\r\n";
        var sketch = await Drawing("kinds.dxf", Dxf(4, entities));
        Assert.Equal((25 * Math.PI) + (Math.PI * 6 * 3), sketch.Sketch.Area, 6);
        Assert.Equal(2, sketch.Sketch.Faces().Count);
        Assert.Contains(sketch.Sketch.Edges(), e => e.GeometryKind == GeometryKind.Ellipse);
        Assert.Contains(sketch.Sketch.Edges(), e => e.GeometryKind == GeometryKind.BSpline);
        Assert.Equal(2, sketch.Sketch.Edges().Count(e => e.GeometryKind == GeometryKind.Circle));
        var left = Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-left-out");
        Assert.Contains("1 text", left.Message, StringComparison.Ordinal);
        Assert.Contains("1 hatches and fills", left.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_layer_switched_off_is_left_out_and_said()
    {
        var tables = "0\r\nSECTION\r\n2\r\nTABLES\r\n0\r\nTABLE\r\n2\r\nLAYER\r\n0\r\nLAYER\r\n2\r\nhidden\r\n70\r\n0\r\n62\r\n-7\r\n0\r\nENDTAB\r\n0\r\nENDSEC\r\n";
        var text = Dxf(4, Square + "0\r\nCIRCLE\r\n8\r\nhidden\r\n10\r\n0\r\n20\r\n0\r\n40\r\n5\r\n").Replace("0\r\nSECTION\r\n2\r\nENTITIES", tables + "0\r\nSECTION\r\n2\r\nENTITIES", StringComparison.Ordinal);
        var sketch = await Drawing("layers.dxf", text);
        Assert.Equal(4, sketch.Sketch.Area, 9);
        Assert.Contains("1 curves on layers switched off or frozen", Assert.Single(sketch.Warnings, w => w.Code == "swarf.import-drawing-left-out").Message, StringComparison.Ordinal);
    }

    // ----- The file argument

    [Fact]
    public void A_file_in_the_document_round_trips_as_text_lines_or_base64_and_a_changed_content_is_refused()
    {
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\">\r\n<rect width=\"1\" height=\"1\"/>\n</svg>"u8.ToArray();
        var binary = new byte[] { 0, 1, 2, 255, 10, 13 };
        foreach (var (name, bytes, form) in new[] { ("a.svg", svg, "\"text\""), ("b.stl", binary, "\"base64\"") })
        {
            var node = Graphs.Node.Create(ImportFiles.OperationFor(name)!, 1, ("file", new Literal(ImportFiles.Embedded(name, bytes))));
            var written = GraphFile.Write(Graph.Of(node));
            Assert.Contains(form, written, StringComparison.Ordinal);
            var file = Assert.IsType<FileValue>(Assert.IsType<Literal>(GraphFile.Read(written).Nodes[0].Arguments["file"]).Value);
            Assert.Equal(bytes, file.Embedded!.Value.ToArray());
            Assert.Equal(ImportFiles.Hash(bytes), file.Hash);
        }

        // Text kept as lines, each with its own ending, readable: the SVG is SVG in the document, not <svg.
        var text = GraphFile.Write(Graph.Of(Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded("a.svg", svg))))));
        Assert.Contains("\"<svg xmlns=\\\"http://www.w3.org/2000/svg\\\">\\r\\n\",", text, StringComparison.Ordinal);
        var edited = text.Replace("width=\\\"1\\\"", "width=\\\"2\\\"", StringComparison.Ordinal);
        Assert.Contains("its hash isn't the one it says", Assert.Throws<GraphFileException>(() => GraphFile.Read(edited)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_kept_by_path_is_read_from_beside_the_document_missing_is_the_nodes_error_and_changed_warns_until_taken()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-import-").FullName;
        try
        {
            var parts = Directory.CreateDirectory(Path.Combine(folder, "parts")).FullName;
            var full = Path.Combine(parts, "box.stl");
            await File.WriteAllBytesAsync(full, BoxStl(), Token);
            var file = ImportFiles.ByPath(full, folder);
            Assert.Equal("parts/box.stl", file.Path); // relative, forward slashes, on every system
            var node = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(file with { Read = null })));
            var graph = GraphFile.Read(GraphFile.Write(Graph.Of(node)));

            // Not read: said, never quietly empty.
            var unread = (await new Evaluator { Caches = false }.Evaluate(graph, Token))[node.Id];
            Assert.Equal("swarf.import-file-not-read", Assert.IsType<ErrorValue>(unread).Code);

            var loaded = ImportFiles.Load(graph, folder, Token);
            Assert.IsType<MeshValue>((await new Evaluator { Caches = false }.Evaluate(loaded, Token))[node.Id]);

            // Changed on disk: read as it is now, with a warning, until taken.
            await File.WriteAllBytesAsync(full, BoxStl(1, 1, 1), Token);
            var changed = ImportFiles.Load(graph, folder, Token);
            var now = Assert.IsType<MeshValue>((await new Evaluator { Caches = false }.Evaluate(changed, Token))[node.Id]);
            Assert.Equal(1, now.Health.Volume!.Value, 9);
            Assert.Equal("swarf.import-file-changed", now.Warnings[0].Code);
            var taken = ImportFiles.Retaken((FileValue)((Literal)changed.Nodes[0].Arguments["file"]).Value);
            Assert.False(taken.Changed);
            var retaken = changed.Replace(changed.Nodes[0].WithArgument("file", new Literal(taken)));
            Assert.DoesNotContain((await new Evaluator { Caches = false }.Evaluate(retaken, Token))[node.Id].Warnings, w => w.Code == "swarf.import-file-changed");

            // Missing: the node's error, saying where it looked.
            File.Delete(full);
            var missing = (await new Evaluator { Caches = false }.Evaluate(ImportFiles.Load(graph, folder, Token), Token))[node.Id];
            var error = Assert.IsType<ErrorValue>(missing);
            Assert.Equal("swarf.import-file-missing", error.Code);
            Assert.Contains(full, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Only_an_ordinary_file_of_a_kind_Swarf_imports_is_ever_read_at_a_path()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-import-").FullName;
        try
        {
            var secret = Path.Combine(folder, "id_rsa");
            File.WriteAllText(secret, "private");
            Assert.Null(ImportFiles.ReadAt(secret, Token).Bytes);
            Assert.Contains("isn't a kind of file Swarf imports", ImportFiles.ReadAt(secret, Token).Problem, StringComparison.Ordinal);
            var dir = Directory.CreateDirectory(Path.Combine(folder, "a.step")).FullName;
            Assert.Contains("is a folder", ImportFiles.ReadAt(dir, Token).Problem, StringComparison.Ordinal);
            var empty = Path.Combine(folder, "empty.stl");
            File.WriteAllBytes(empty, []);
            Assert.Null(ImportFiles.ReadAt(empty, Token).Bytes);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_file_kept_by_path_is_relative_to_the_document_where_it_can_be_and_absolute_where_the_document_has_no_folder()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var doc = Path.Combine(root, "work", "bracket");
        Assert.Equal("parts/motor.step", ImportFiles.Kept(Path.Combine(doc, "parts", "motor.step"), doc));
        Assert.Equal("../shared/motor.step", ImportFiles.Kept(Path.Combine(root, "work", "shared", "motor.step"), doc));
        Assert.Equal(Path.GetFullPath(Path.Combine(doc, "motor.step")).Replace('\\', '/'), ImportFiles.Kept(Path.Combine(doc, "motor.step"), null));
        Assert.Equal(Path.GetFullPath(Path.Combine(doc, "parts", "motor.step")), ImportFiles.Resolve("parts/motor.step", doc));
        Assert.Null(ImportFiles.Resolve("parts/motor.step", null));
    }

    [Fact]
    public async Task An_import_is_parsed_once_per_content_by_the_cache_and_the_uncached_evaluator_agrees()
    {
        var node = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("box.stl", BoxStl()))));
        var graph = Graph.Of(node);
        var evaluator = new Evaluator();
        var first = await evaluator.Evaluate(graph, Token);
        var computed = evaluator.Computations;
        // The same content, a new graph (as an undo gives): served from the cache.
        var again = await evaluator.Evaluate(graph with { Nodes = graph.Nodes }, Token);
        Assert.Equal(computed, evaluator.Computations);
        Assert.Same(first[node.Id], again[node.Id]);
        var oracle = Assert.IsType<MeshValue>((await new Evaluator { Caches = false }.Evaluate(graph, Token))[node.Id]);
        Assert.Equal(((MeshValue)first[node.Id]).Health, oracle.Health);
    }

    [Fact]
    public async Task A_graph_with_imports_exports_C_sharp_that_compiles_and_builds_the_same_shapes()
    {
        var step = Graphs.Node.Create(BuiltIn.ImportStepId, 1, ("file", new Literal(ImportFiles.Embedded("box.step", Step(global::Kerf.Construction.Primitives.Box(10, 20, 30).Value.Shape)))));
        var drawing = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded("plate.dxf", Encoding.ASCII.GetBytes(Dxf(4, Square))))));
        var mesh = Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("box.stl", BoxStl()))));
        var solid = Graphs.Node.Create(BuiltIn.MeshSolidId, 1, ("mesh", Ref(mesh)));
        var graph = Graph.Of(step, drawing, mesh, solid);
        var code = CSharpExport.Export(graph);
        Assert.Contains("ImportedStep(Convert.FromBase64String(", code, StringComparison.Ordinal);
        Assert.Contains("Kerf.Construction.ShapeFactory.Polygon(", code, StringComparison.Ordinal);
        var built = ExportTests.Run(code);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        Assert.Equal(((PartValue)results[solid.Id]).Part.Volume, ((Shape)(Part)built).Volume, 6);
    }
}
