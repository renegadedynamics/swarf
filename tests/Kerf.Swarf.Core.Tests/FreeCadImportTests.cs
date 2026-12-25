using System.Text;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.FreeCadFixtures;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// FreeCAD documents imported as their final shapes (C28): what FreeCAD shows comes in, each solid a body named by its
/// Label; a Body's features, hidden tools and sketches don't; every fault is said by name; every bound holds. The documents
/// are written by hand in FreeCAD's layout (<see cref="FreeCadFixtures"/>): no FreeCAD-saved file was available.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(50, "Files made to be too large, read until they are refused: up to 50 s a case, 2 min 25 s in all on a loaded machine (25 December 2026).")]
public sealed class FreeCadImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Shape Box(double x, double y, double z, double at = 0) =>
        at == 0 ? global::Kerf.Construction.Primitives.Box(x, y, z).Value.Shape : global::Kerf.Construction.Primitives.Box(x, y, z).Value.Shape.Moved(Placement.Translation(new Vector3D(at, 0, 0)));

    private static async Task<Value> Imported(byte[] bytes, string name = "part.FCStd") =>
        await ImportTests.Imported(BuiltIn.ImportFreeCadId, name, bytes);

    private static async Task<PartValue> Part(byte[] bytes) => Assert.IsType<PartValue>(await Imported(bytes));

    private static async Task<ErrorValue> Error(byte[] bytes) => Assert.IsType<ErrorValue>(await Imported(bytes));

    private static Notice Warned(PartValue value, string code) => Assert.Single(value.Warnings, w => w.Code == code);

    private static string Link(string property, string target) =>
        $"<Property name=\"{property}\" type=\"App::PropertyLink\"><Link value=\"{target}\"/></Property>\n";

    private static string Expression(string path, string expression) =>
        $"<Property name=\"ExpressionEngine\" type=\"App::PropertyExpressionEngine\"><ExpressionEngine count=\"1\"><Expression path=\"{path}\" expression=\"{expression}\"/></ExpressionEngine></Property>\n";

    // A document's Document.xml as FreeCadFixtures writes it, changed by hand, with each object's shape beside it.
    private static byte[] Edited(IReadOnlyList<Fc> objects, Func<string, string> edit) =>
        Zip([("Document.xml", Encoding.UTF8.GetBytes(edit(Document(objects)))), .. objects.Where(o => o.Shape is not null).Select(o => ($"PartShape{o.Name}.brp", Brep(o.Shape.GetValueOrDefault())))]);

    // ----- What comes in

    [Fact]
    public async Task A_Part_workbench_box_comes_in_as_a_solid_named_by_its_label_in_millimetres()
    {
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Label = "Bracket", Shape = Box(10, 20, 30) }]));
        Assert.Equal(6000, value.Part.Volume, 6);
        Assert.Equal(["Bracket"], value.BodyNames);
        Assert.Empty(value.Warnings);
        Assert.Contains("part.FCStd, saved by FreeCAD 0.21.2R33771 (Git), in millimetres: 1 solid", value.Imported, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_file_is_mapped_by_its_extension_in_any_case()
    {
        Assert.Equal(BuiltIn.ImportFreeCadId, ImportFiles.OperationFor("part.FCStd"));
        Assert.Equal(BuiltIn.ImportFreeCadId, ImportFiles.OperationFor("PART.fcstd"));
        Assert.Contains("FreeCAD", ImportFiles.KindsSaid, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_PartDesign_Body_comes_in_as_its_Tip_and_its_features_dont()
    {
        // The Body stores its Tip's shape; the Pad and the sketch are its history, shown or not.
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Lid", Shape = Box(10, 10, 2), Group = ["Sketch", "Pad"], Extra = """
                                <Property name="Tip" type="App::PropertyLink">
                                    <Link value="Pad"/>
                                </Property>

                """ },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = global::Kerf.Construction.ShapeFactory.Polygon([new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0)], closed: true).Value, Shown = false },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 2), Shown = true, Extra = """
                                <Property name="Profile" type="App::PropertyLinkSub">
                                    <LinkSub value="Sketch" count="0"/>
                                </Property>

                """ },
        ]));
        Assert.Equal(["Lid"], value.BodyNames);
        Assert.Equal(200, value.Part.Volume, 6);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task Several_bodies_and_shapes_come_in_in_the_documents_order()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Base", Shape = Box(10, 10, 10) },
            new Fc("Body001", "PartDesign::Body") { Label = "Arm", Shape = Box(1, 1, 1, at: 20) },
            new Fc("Cylinder", "Part::Cylinder") { Label = "Pin", Shape = global::Kerf.Construction.Primitives.Cylinder(1, 2).Value.Shape.Moved(Placement.Translation(new Vector3D(40, 0, 0))) },
        ]));
        Assert.Equal(["Base", "Arm", "Pin"], value.BodyNames);
        Assert.Equal(1000 + 1 + (Math.PI * 2), value.Part.Volume, 4);
    }

    [Fact]
    public async Task A_shape_of_several_solids_is_a_body_each_numbered_after_its_label()
    {
        var two = Compound.Create([Box(1, 1, 1), Box(1, 1, 1, at: 5)]);
        var value = await Part(Fcstd([new Fc("Compound", "Part::Compound") { Label = "Pair", Shape = two }]));
        Assert.Equal(["Pair 1", "Pair 2"], value.BodyNames);
    }

    [Fact]
    public async Task A_shapes_own_placement_is_in_its_BREP_and_is_kept()
    {
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10, at: 100), Placement = [100, 0, 0, 0, 0, 0, 1] }]));
        var bounds = ((Shape)value.Part).Bounds().Value;
        Assert.Equal(100, bounds.Minimum.X, 6);
        Assert.Equal(110, bounds.Maximum.X, 6);
    }

    [Fact]
    public async Task An_App_Parts_placement_moves_and_turns_what_it_holds_and_nested_parts_compose()
    {
        // Outer moves 100 along X; inner turns 90° about Z (x, y, z, w = 0, 0, sin 45°, cos 45°): the box's 10 × 20 becomes
        // −20..0 × 0..10, then moved.
        var s = Math.Sqrt(0.5);
        var value = await Part(Fcstd(
        [
            new Fc("Part", "App::Part") { Group = ["Part001"], Placement = [100, 0, 0, 0, 0, 0, 1] },
            new Fc("Part001", "App::Part") { Group = ["Box"], Placement = [0, 0, 0, 0, 0, s, s] },
            new Fc("Box", "Part::Box") { Shape = Box(10, 20, 30) },
        ]));
        var bounds = ((Shape)value.Part).Bounds().Value;
        Assert.Equal(80, bounds.Minimum.X, 6);
        Assert.Equal(100, bounds.Maximum.X, 6);
        Assert.Equal(0, bounds.Minimum.Y, 6);
        Assert.Equal(10, bounds.Maximum.Y, 6);
        Assert.Equal(6000, value.Part.Volume, 6);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_plain_group_holds_without_placing_or_hiding()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Group", "App::DocumentObjectGroup") { Group = ["Box"], Shown = false },
            new Fc("Box", "Part::Box") { Shape = Box(1, 2, 3) },
        ]));
        Assert.Equal(["Box"], value.BodyNames);
        Assert.Empty(value.Warnings);
    }

    // ----- What is left out, and said

    [Fact]
    public async Task A_hidden_shape_nothing_uses_is_left_out_and_said_by_label_and_one_used_is_counted()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Label = "Tool", Shape = Box(1, 1, 1), Shown = false },
            new Fc("Cut", "Part::Cut") { Label = "Plate", Shape = Box(10, 10, 1), Extra = """
                                <Property name="Base" type="App::PropertyLink">
                                    <Link value="Box001"/>
                                </Property>
                                <Property name="Tool" type="App::PropertyLink">
                                    <Link value="Box"/>
                                </Property>

                """ },
            new Fc("Box001", "Part::Box") { Shape = Box(10, 10, 1), Shown = false },
            new Fc("Spare", "Part::Box") { Label = "Spare block", Shape = Box(3, 3, 3), Shown = false },
        ]));
        Assert.Equal(["Plate"], value.BodyNames);
        var hidden = Warned(value, "swarf.import-freecad-hidden");
        Assert.Contains("\"Spare block\" (Spare)", hidden.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Tool", hidden.Message, StringComparison.Ordinal);
        Assert.Contains("2 hidden shapes that others use (a tool, a profile, a step or a reference) left out", value.Imported, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_GuiDocument_the_objects_own_visibility_says_what_is_shown()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1), Visible = true },
            new Fc("Hidden", "Part::Box") { Shape = Box(1, 1, 1, at: 5), Visible = false },
        ], gui: false));
        Assert.Equal(["Box"], value.BodyNames);
        Assert.Contains("\"Hidden\"", Warned(value, "swarf.import-freecad-hidden").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hidden_App_Part_hides_what_it_holds()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Part", "App::Part") { Group = ["Inside"], Shown = false },
            new Fc("Inside", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Outside", "Part::Box") { Shape = Box(1, 1, 1, at: 5) },
        ]));
        Assert.Equal(["Outside"], value.BodyNames);
        Assert.Contains("\"Inside\"", Warned(value, "swarf.import-freecad-hidden").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_to_another_document_is_said_with_its_file_and_an_inner_link_with_its_target()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Label = "Base", Shape = Box(1, 1, 1) },
            new Fc("Link", "App::Link") { Label = "Motor", Extra = """
                                <Property name="LinkedObject" type="App::PropertyXLink">
                                    <XLink file="motor.FCStd" stamp="2026-01-01T00:00:00Z" name="Body"/>
                                </Property>

                """ },
            new Fc("Link001", "App::Link") { Label = "Base copy", Extra = """
                                <Property name="LinkedObject" type="App::PropertyXLink">
                                    <XLink name="Box"/>
                                </Property>

                """ },
        ]));
        Assert.Equal(["Base"], value.BodyNames);
        var external = Warned(value, "swarf.import-freecad-external-link");
        Assert.Contains("\"Motor\" (Link) to motor.FCStd", external.Message, StringComparison.Ordinal);
        var inner = Warned(value, "swarf.import-freecad-link");
        Assert.Contains("\"Base copy\" (Link001), a link to \"Base\" (Box)", inner.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shape_that_depends_on_another_document_is_imported_and_said()
    {
        var value = await Part(Fcstd([new Fc("Binder", "PartDesign::SubShapeBinder") { Shape = Box(1, 1, 1), Extra = """
                                <Property name="Support" type="App::PropertyXLinkSubList">
                                    <XLinkSubList count="1">
                                        <XLink file="frame.FCStd" stamp="" name="Body" count="0"/>
                                    </XLinkSubList>
                                </Property>

                """ }]));
        Assert.Single(value.BodyNames);
        Assert.Contains("frame.FCStd", Warned(value, "swarf.import-freecad-other-document").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_feature_never_recomputed_or_failed_is_imported_as_stored_and_said_and_one_with_no_shape_is_left_out()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Touched", "Part::Box") { Shape = Box(1, 1, 1), Touched = true },
            new Fc("Failed", "Part::Fillet") { Shape = Box(1, 1, 1, at: 5), Invalid = true, Error = "BRep_API: command not done" },
            new Fc("Empty", "Part::Box") { ShapeFile = "" },
            new Fc("Gone", "Part::Box") { ShapeFile = "PartShape99.brp" },
        ]));
        Assert.Equal(["Touched", "Failed"], value.BodyNames);
        Assert.Contains("\"Touched\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        var failed = Warned(value, "swarf.import-freecad-failed");
        Assert.Contains("\"Failed\"", failed.Message, StringComparison.Ordinal);
        Assert.Equal("BRep_API: command not done", failed.Detail);
        Assert.Contains("\"Empty\"", Warned(value, "swarf.import-freecad-no-shape").Message, StringComparison.Ordinal);
        Assert.Contains("\"Gone\"", Warned(value, "swarf.import-freecad-shape-unreadable").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_BREP_is_said_by_label_and_the_rest_come_in()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Good", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Bad", "Part::Box") { Label = "Broken", ShapeBytes = Encoding.ASCII.GetBytes("CASCADE Topology V1, (c) Matra-Datavision\nLocations 7\nnot a shape") },
        ]));
        Assert.Equal(["Good"], value.BodyNames);
        Assert.Contains("\"Broken\" (Bad)", Warned(value, "swarf.import-freecad-shape-unreadable").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_whose_every_shape_is_damaged_is_an_error_saying_which()
    {
        var error = await Error(Fcstd([new Fc("Bad", "Part::Box") { ShapeBytes = [1, 2, 3] }]));
        Assert.Equal("swarf.import-freecad-no-solid", error.Code);
        Assert.Contains("\"Bad\"", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_BREP_with_OCCTs_Draw_header_line_reads()
    {
        var withHeader = Encoding.ASCII.GetBytes("DBRep_DrawableShape\n\n").Concat(Brep(Box(2, 2, 2))).ToArray();
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { ShapeBytes = withHeader }]));
        Assert.Equal(8, value.Part.Volume, 6);
    }

    [Fact]
    public async Task What_isnt_a_solid_is_said_and_a_hidden_sketch_isnt()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Face", "Part::Plane") { Label = "Sheet", Shape = global::Kerf.Construction.ShapeFactory.FromWire(global::Kerf.Construction.ShapeFactory.Polygon([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0)], closed: true).Value, planarOnly: true, fix: true).Value },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = global::Kerf.Construction.ShapeFactory.Polygon([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0)], closed: true).Value, Shown = false },
            new Fc("Spreadsheet", "Spreadsheet::Sheet") { Label = "Sizes" },
            new Fc("Origin", "App::Origin"),
        ]));
        Assert.Equal(["Box"], value.BodyNames);
        Assert.Contains("\"Sheet\" (Face)", Warned(value, "swarf.import-freecad-not-solid").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-hidden");
        var left = Warned(value, "swarf.import-freecad-left-out");
        Assert.Contains("\"Sizes\" (Spreadsheet) (Spreadsheet::Sheet)", left.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Origin", left.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_colour_the_maker_chose_is_said_left_out_by_label_and_FreeCADs_default_grey_isnt()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Red", "Part::Box") { Shape = Box(1, 1, 1), Colour = 0xFF000000 },
            new Fc("Grey", "Part::Box") { Shape = Box(1, 1, 1, at: 5), Colour = 0xCCCCCC00 },
        ]));
        var colours = Warned(value, "swarf.import-freecad-colours");
        Assert.Contains("\"Red\"", colours.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Grey", colours.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_label_Swarf_cant_keep_as_a_name_is_changed_and_said()
    {
        // A line's end, which XML holds and a body's name can't.
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Label = "top\u2028plate", Shape = Box(1, 1, 1) }]));
        Assert.Equal(["top plate"], value.BodyNames);
        Assert.Contains(value.Warnings, w => w.Message.Contains("top plate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Body_in_a_placed_App_Part_is_placed_by_it()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Part", "App::Part") { Group = ["Body"], Placement = [0, 0, 50, 0, 0, 0, 1] },
            new Fc("Body", "PartDesign::Body") { Label = "Lid", Shape = Box(10, 10, 2), Group = ["Pad"] },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 2) },
        ]));
        Assert.Equal(["Lid"], value.BodyNames);
        Assert.Equal(50, ((Shape)value.Part).Bounds().Value.Minimum.Z, 6);
    }

    [Fact]
    public async Task A_binary_BREP_reads_as_the_text_one_does()
    {
        using var stream = new MemoryStream();
        Kerf.Exchange.Brep.Write(Box(2, 3, 4), stream, new Kerf.Exchange.BrepWriteOptions { Binary = true });
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { ShapeBytes = stream.ToArray(), ShapeFile = "PartShapeBox.bin" }],
                                     more: ("PartShapeBox.bin", stream.ToArray())));
        Assert.Equal(24, value.Part.Volume, 6);
    }

    [Fact]
    public async Task An_empty_stored_shape_is_said_as_no_shape()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Body", "PartDesign::Body") { Label = "Empty body", Shape = Compound.Create([]) },
        ]));
        Assert.Contains("\"Empty body\" (Body)", Warned(value, "swarf.import-freecad-no-shape").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_placement_that_isnt_numbers_leaves_what_it_holds_out_rather_than_misplaced()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Part", "App::Part") { Group = ["Inside"], Placement = [0, 0, 0, 0, 0, 0, 0] },
            new Fc("Inside", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Outside", "Part::Box") { Shape = Box(1, 1, 1, at: 5) },
        ]));
        Assert.Equal(["Outside"], value.BodyNames);
        Assert.Contains("\"Inside\"", Warned(value, "swarf.import-freecad-placement").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hidden_Body_a_shown_link_uses_is_counted_and_the_link_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Shape = Box(1, 1, 1), Shown = false },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1, at: 5) },
            new Fc("Link", "App::Link") { Extra = """
                                <Property name="LinkedObject" type="App::PropertyXLink">
                                    <XLink name="Body"/>
                                </Property>

                """ },
        ]));
        Assert.Equal(["Box"], value.BodyNames);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-hidden");
        Warned(value, "swarf.import-freecad-link");
    }

    [Fact]
    public async Task Two_entries_of_one_name_are_refused()
    {
        var error = await Error(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], more: ("PartShapeBox.brp", Brep(Box(2, 2, 2)))));
        Assert.Equal("swarf.import-freecad-unreadable", error.Code);
    }

    // ----- Versions

    [Fact]
    public async Task A_newer_schema_is_refused_rather_than_read_wrongly()
    {
        var error = await Error(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: "SchemaVersion=\"5\" ProgramVersion=\"2.0\" FileVersion=\"1\""));
        Assert.Equal("swarf.import-freecad-newer", error.Code);
        Assert.Contains("2.0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_newer_file_version_or_an_older_schema_is_read_and_warned()
    {
        var newer = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: "SchemaVersion=\"4\" ProgramVersion=\"1.1\" FileVersion=\"2\""));
        Warned(newer, "swarf.import-freecad-newer");
        var older = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: "SchemaVersion=\"3\" ProgramVersion=\"0.13\""));
        Warned(older, "swarf.import-freecad-older");
    }

    // ----- Someone else's data

    [Fact]
    public async Task Not_a_zip_no_Document_xml_bad_XML_and_a_DTD_are_refused()
    {
        Assert.Equal("swarf.import-freecad-unreadable", (await Error(Encoding.ASCII.GetBytes("hello"))).Code);
        Assert.Equal("swarf.import-freecad-unreadable", (await Error(Zip([("GuiDocument.xml", Encoding.UTF8.GetBytes("<GuiDocument/>"))]))).Code);
        Assert.Equal("swarf.import-freecad-unreadable", (await Error(Zip([("Document.xml", Encoding.UTF8.GetBytes("<Document><Objects>"))]))).Code);
        var dtd = "<?xml version='1.0'?><!DOCTYPE d [<!ENTITY a \"aaaa\">]><Document SchemaVersion=\"4\">&a;</Document>";
        Assert.Equal("swarf.import-freecad-unreadable", (await Error(Zip([("Document.xml", Encoding.UTF8.GetBytes(dtd))]))).Code);
    }

    [Fact]
    public async Task A_name_that_would_leave_the_archive_is_refused()
    {
        foreach (var name in new[] { "../evil.brp", "/etc/passwd", "a\\b.brp", "C:/x.brp", "a/./b.brp" })
        {
            var error = await Error(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], more: (name, [1])));
            Assert.Equal("swarf.import-freecad-unsafe-path", error.Code);
        }

        // Named only by Document.xml, never by the zip: not read, said.
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Out", "Part::Box") { ShapeFile = "../PartShapeBox.brp" }]));
        Assert.Contains("\"Out\"", Warned(value, "swarf.import-freecad-shape-unreadable").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zip_bomb_stops_at_its_bound_counting_what_decompresses()
    {
        // 8 MB of zeros, a few kilobytes compressed, as a shape: refused at a 1 MB bound, not decompressed past it.
        var bomb = Fcstd([new Fc("Box", "Part::Box") { ShapeBytes = new byte[8 * 1024 * 1024] }]);
        Assert.True(bomb.Length < 100_000);
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(bomb, "bomb.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxShapeBytes = 1024 * 1024 }));
        Assert.Equal("swarf.import-too-large", refused.Code);
        Assert.Contains("PartShapeBox.brp", refused.Said, StringComparison.Ordinal);
        var total = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(bomb, "bomb.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxTotalBytes = 1024 * 1024 }));
        Assert.Equal("swarf.import-too-large", total.Code);
        var xml = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(bomb, "bomb.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxXmlBytes = 100 }));
        Assert.Equal("swarf.import-too-large", xml.Code);
    }

    [Fact]
    public void Too_many_entries_objects_or_too_deep_XML_are_refused()
    {
        var many = Zip(Enumerable.Range(0, 30).Select(i => ($"f{i}", new byte[] { 1 })));
        Assert.Equal("swarf.import-too-large", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(many, "m.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxEntries = 10 })).Code);
        var objects = Fcstd(Enumerable.Range(0, 30).Select(i => new Fc($"Box{i}", "Part::Box") { Shape = Box(1, 1, 1) }).ToList());
        Assert.Equal("swarf.import-too-large", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(objects, "o.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxObjects = 10 })).Code);
        var deep = "<Document SchemaVersion=\"4\">" + string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100)) + "</Document>";
        Assert.Equal("swarf.import-too-large", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(Zip([("Document.xml", Encoding.UTF8.GetBytes(deep))]), "d.FCStd", Token)).Code);
    }

    [Fact]
    public void A_zip_claiming_more_entries_than_the_bound_is_refused_before_its_directory_is_read()
    {
        var zip = Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }]);
        // The end record's count of entries, said to be 65,000.
        var end = zip.Length - 22;
        Assert.Equal(0x06054b50u, BitConverter.ToUInt32(zip, end));
        zip[end + 10] = 0xE8;
        zip[end + 11] = 0xFD;
        Assert.Equal(65_000, FreeCadDocument.ZipEntryCount(zip));
        Assert.Equal("swarf.import-too-large", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(zip, "z.FCStd", Token)).Code);
    }

    [Fact]
    public void A_damaged_zip_is_refused_in_Swarfs_words_not_an_exceptions()
    {
        var zip = Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }]);
        // The central directory's place, said to be past the end.
        zip[^6] = 0xFF;
        zip[^5] = 0xFF;
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(zip, "z.FCStd", Token));
        Assert.Equal("swarf.import-freecad-damaged", refused.Code);
        Assert.StartsWith("z.FCStd is damaged", refused.Said, StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_is_cancelled_when_asked()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }]), "c.FCStd", cancelled.Token));
    }

    // ----- Stale shapes: what a shape imported depends on, changed or failed and not recomputed (review 1, M1)

    [Fact]
    public async Task A_Body_whose_hidden_feature_changed_and_wasnt_recomputed_is_said_through_it()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = ["Sketch", "Pad"], Extra = Link("Tip", "Pad") },
            new Fc("Sketch", "Sketcher::SketchObject") { Shown = false },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 10), Shown = false, Touched = true },
        ]));
        Assert.Equal(["Plate"], value.BodyNames);
        Assert.Contains("\"Plate\" (Body), through \"Pad\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-stale-elsewhere");
    }

    [Fact]
    public async Task A_Body_whose_feature_failed_is_said_with_FreeCADs_error()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = ["Pad"], Extra = Link("Tip", "Pad") },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 10), Shown = false, Invalid = true, Error = "Pad: Resulting shape is not a solid" },
        ]));
        var failed = Warned(value, "swarf.import-freecad-failed");
        Assert.Contains("\"Plate\" (Body), through \"Pad\"", failed.Message, StringComparison.Ordinal);
        Assert.Equal("Pad: Resulting shape is not a solid", failed.Detail);
    }

    [Fact]
    public async Task A_Boolean_whose_hidden_tool_changed_is_said_through_it_and_the_tool_still_counted()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10), Shown = false, Touched = true },
            new Fc("Cyl", "Part::Cylinder") { Shape = global::Kerf.Construction.Primitives.Cylinder(2, 10).Value.Shape, Shown = false },
            new Fc("Cut", "Part::Cut") { Shape = Box(10, 10, 10), Extra = Link("Base", "Box") + Link("Tool", "Cyl") },
        ]));
        Assert.Contains("\"Cut\", through \"Box\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        Assert.Contains("2 hidden shapes that others use", value.Imported, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_change_that_reaches_a_shape_far_down_its_dependencies_is_said()
    {
        // Cut ← Fuse (hidden) ← Box (hidden, changed): two steps away.
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Touched = true },
            new Fc("Fuse", "Part::MultiFuse") { Shape = Box(1, 1, 1), Shown = false, Extra = Link("Shapes", "Box") },
            new Fc("Cut", "Part::Cut") { Label = "Bracket", Shape = Box(1, 1, 1), Extra = Link("Base", "Fuse") },
        ]));
        Assert.Contains("\"Bracket\" (Cut), through \"Box\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_change_reaching_a_shape_only_by_an_expression_is_said_by_name_or_by_label()
    {
        // A spreadsheet's cell drives the box's length, by its name and then by its label (<<Sizes>>, escaped in the XML).
        foreach (var expression in new[] { "Spreadsheet.L", "&lt;&lt;Sizes&gt;&gt;.L * 2" })
        {
            var value = await Part(Fcstd(
            [
                new Fc("Spreadsheet", "Spreadsheet::Sheet") { Label = "Sizes", Touched = true },
                new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10), Extra = Expression("Length", expression) },
            ]));
            Assert.Contains("\"Box\", through \"Sizes\" (Spreadsheet)", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
            Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-stale-elsewhere");
        }
    }

    [Fact]
    public async Task A_change_nothing_imported_is_known_to_depend_on_is_still_said()
    {
        // A Python feature changed, nothing known to depend on it: something may, in a way Swarf doesn't follow.
        var value = await Part(Fcstd(
        [
            new Fc("Feature", "Part::FeaturePython") { Label = "Gear", Touched = true },
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10) },
        ]));
        Assert.Contains("\"Gear\" (Feature), changed and not recomputed", Warned(value, "swarf.import-freecad-stale-elsewhere").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-not-recomputed");
    }

    [Fact]
    public async Task What_never_drives_a_solid_changed_and_reaching_nothing_imported_isnt_said()
    {
        // Review 2, S2 (probe 82 and its neighbours): a drawing view left out of date ("Keep updated" off), its page, a
        // spreadsheet nothing names (probe 04, read only for display), an annotation and a measurement read shapes and make
        // none, so being out of date they can't have changed a solid.
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10) },
            new Fc("Page", "TechDraw::DrawPage") { Touched = true, Extra = "<Property name=\"Views\" type=\"App::PropertyLinkList\"><LinkList count=\"1\"><Link value=\"View\"/></LinkList></Property>\n" },
            new Fc("View", "TechDraw::DrawViewPart") { Touched = true, Extra = "<Property name=\"Source\" type=\"App::PropertyLinkList\"><LinkList count=\"1\"><Link value=\"Box\"/></LinkList></Property>\n" },
            new Fc("Spreadsheet", "Spreadsheet::Sheet") { Label = "Sizes", Touched = true },
            new Fc("Note", "App::AnnotationLabel") { Touched = true },
            new Fc("Measure", "Measure::MeasureDistance") { Invalid = true, Error = "nothing to measure" },
        ]));
        Assert.DoesNotContain(value.Warnings, w => w.Code is "swarf.import-freecad-stale-elsewhere" or "swarf.import-freecad-not-recomputed" or "swarf.import-freecad-failed");

        // A spreadsheet an imported shape's expression names is followed as before: said through it.
        var named = await Part(Fcstd(
        [
            new Fc("Spreadsheet", "Spreadsheet::Sheet") { Label = "Sizes", Touched = true },
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10), Extra = Expression("Length", "Sizes.L") },
        ]));
        Assert.Contains("\"Box\", through \"Sizes\" (Spreadsheet)", Warned(named, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
    }

    // ----- Another document, and every cause of "may be stale" spread alike (review 2, M1)

    private static string XLinkSubList(string property, string file, string name) =>
        $"<Property name=\"{property}\" type=\"App::PropertyXLinkSubList\"><XLinkSubList count=\"1\"><XLinkSub file=\"{file}\" stamp=\"\" name=\"{name}\"/></XLinkSubList></Property>\n";

    [Fact]
    public async Task A_Body_whose_SubShapeBinder_binds_another_document_is_said_through_it()
    {
        // Probe 61: PartDesign's way of designing one part from another file.
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = ["Binder", "Pad"], Extra = Link("Tip", "Pad") },
            new Fc("Binder", "PartDesign::SubShapeBinder") { Shape = Box(10, 10, 10), Shown = false, Extra = XLinkSubList("Support", "other.FCStd", "Box") },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 10), Shown = false, Extra = Link("BaseFeature", "Binder") },
        ]));
        Assert.Equal(["Plate"], value.BodyNames);
        Assert.Contains("\"Plate\" (Body), through \"Binder\" (from other.FCStd)", Warned(value, "swarf.import-freecad-other-document").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Cut_whose_hidden_Base_is_a_link_to_another_document_is_said_through_it()
    {
        // Probe 62.
        var value = await Part(Fcstd(
        [
            new Fc("Link", "App::Link") { Shown = false, Extra = "<Property name=\"LinkedObject\" type=\"App::PropertyXLink\"><XLink file=\"other.FCStd\" stamp=\"\" name=\"Box\"/></Property>\n" },
            new Fc("Cyl", "Part::Cylinder") { Shape = global::Kerf.Construction.Primitives.Cylinder(2, 10).Value.Shape, Shown = false },
            new Fc("Cut", "Part::Cut") { Shape = Box(10, 10, 10), Extra = Link("Base", "Link") + Link("Tool", "Cyl") },
        ]));
        Assert.Equal(["Cut"], value.BodyNames);
        Assert.Contains("\"Cut\", through \"Link\" (from other.FCStd)", Warned(value, "swarf.import-freecad-other-document").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shape_driven_by_a_spreadsheet_cell_from_another_document_is_said_through_the_sheet()
    {
        // Probe 63b: the cell is =other#Sheet.a; FreeCAD writes the other document's XLinks into the cells, as it does into
        // an expression engine.
        var value = await Part(Fcstd(
        [
            new Fc("Spreadsheet", "Spreadsheet::Sheet") { Extra =
                "<Property name=\"cells\" type=\"Spreadsheet::PropertySheet\"><Cells Count=\"1\" xlink=\"1\"><XLinks count=\"1\" docs=\"1\"><DocMap name=\"other\" label=\"other\" index=\"0\"/><XLink file=\"other.FCStd\" stamp=\"\" name=\"Sheet\"/></XLinks><Cell address=\"A1\" content=\"=other#Sheet.a\"/></Cells></Property>\n" },
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10), Extra = Expression("Length", "Spreadsheet.A1") },
        ]));
        Assert.Contains("\"Box\", through \"Spreadsheet\" (from other.FCStd)", Warned(value, "swarf.import-freecad-other-document").Message, StringComparison.Ordinal);
        // The sheet itself is no shape: left out, said; the other document isn't said again by the backstop.
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-stale-elsewhere");
    }

    [Fact]
    public async Task Every_cause_reaching_one_shape_is_said_each_by_its_own_code()
    {
        // A Cut whose tool failed, whose base changed, which reads another document by a binder, and which names an object
        // the document doesn't hold: four causes, each spread the same way, each said.
        var value = await Part(Fcstd(
        [
            new Fc("Tool", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Invalid = true, Error = "Box: zero length" },
            new Fc("Base", "Part::Box") { Shape = Box(10, 10, 10), Shown = false, Touched = true },
            new Fc("Binder", "PartDesign::SubShapeBinder") { Shape = Box(1, 1, 1), Shown = false, Extra = XLinkSubList("Support", "frame.FCStd", "Body") },
            new Fc("Fuse", "Part::MultiFuse") { Shape = Box(10, 10, 10), Shown = false, Extra = Link("Shapes", "Binder") + Link("Ref", "Gone") },
            new Fc("Cut", "Part::Cut") { Label = "Bracket", Shape = Box(10, 10, 10), Extra = Link("Base", "Base") + Link("Tool", "Tool") + Link("Extra", "Fuse") },
        ]));
        Assert.Equal(["Bracket"], value.BodyNames);
        var failed = Warned(value, "swarf.import-freecad-failed");
        Assert.Contains("\"Bracket\" (Cut), through \"Tool\"", failed.Message, StringComparison.Ordinal);
        Assert.Equal("Box: zero length", failed.Detail);
        Assert.Contains("\"Bracket\" (Cut), through \"Base\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        Assert.Contains("\"Bracket\" (Cut), through \"Binder\" (from frame.FCStd)", Warned(value, "swarf.import-freecad-other-document").Message, StringComparison.Ordinal);
        Assert.Contains("\"Bracket\" (Cut), through \"Fuse\" (naming \"Gone\", which the document doesn't hold)", Warned(value, "swarf.import-freecad-missing-dependency").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-stale-elsewhere");
    }

    [Fact]
    public async Task Another_document_read_by_what_nothing_imported_reaches_is_said_by_the_backstop()
    {
        // A hidden binder reading another file, which nothing imported is known to use: the backstop says it, as it says a
        // change; a shown link to another file is said by the link's own note, not again.
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10) },
            new Fc("Binder", "PartDesign::SubShapeBinder") { Shape = Box(1, 1, 1), Shown = false, Extra = XLinkSubList("Support", "frame.FCStd", "Body") },
            new Fc("Link", "App::Link") { Label = "Motor", Extra = "<Property name=\"LinkedObject\" type=\"App::PropertyXLink\"><XLink file=\"motor.FCStd\" stamp=\"\" name=\"Body\"/></Property>\n" },
        ]));
        var elsewhere = Warned(value, "swarf.import-freecad-stale-elsewhere").Message;
        Assert.Contains("\"Binder\" (from frame.FCStd)", elsewhere, StringComparison.Ordinal);
        Assert.DoesNotContain("motor.FCStd", elsewhere, StringComparison.Ordinal);
        Warned(value, "swarf.import-freecad-external-link");
    }

    // ----- Containers: decided by the extensions Document.xml lists (review 1, M2 and S7)

    [Fact]
    public async Task An_Assembly_places_and_hides_what_it_holds_and_isnt_said_as_not_a_shape()
    {
        var placed = await Part(Fcstd(
        [
            new Fc("Assembly", "Assembly::AssemblyObject") { Group = ["Box"], Placement = [100, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10) },
        ]));
        Assert.Equal(100, ((Shape)placed.Part).Bounds().Value.Minimum.X, 6);
        Assert.Empty(placed.Warnings);

        var hidden = await Part(Fcstd(
        [
            new Fc("Assembly", "Assembly::AssemblyObject") { Group = ["Box"], Shown = false },
            new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], hidden.BodyNames);
        Assert.Contains("\"Box\"", Warned(hidden, "swarf.import-freecad-hidden").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Python_container_with_a_GeoFeatureGroup_extension_places_and_hides_what_it_holds()
    {
        var placed = await Part(Fcstd(
        [
            new Fc("Container", "App::FeaturePython") { Group = ["Box"], Placement = [100, 0, 0, 0, 0, 0, 1], Extensions = ["App::GeoFeatureGroupExtensionPython"] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Equal(100, ((Shape)placed.Part).Bounds().Value.Minimum.X, 6);
        Assert.Empty(placed.Warnings);

        var hidden = await Error(Fcstd(
        [
            new Fc("Container", "App::FeaturePython") { Group = ["Box"], Shown = false, Extensions = ["App::OriginGroupExtensionPython"] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Contains("\"Box\" is hidden", hidden.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nested_containers_of_every_kind_compose_their_placements_outermost_first()
    {
        // An App::Part as FreeCAD writes it (its extension listed) in an Assembly in a Python container: 100 + 20 + 3 along X.
        var value = await Part(Fcstd(
        [
            new Fc("Outer", "App::FeaturePython") { Group = ["Assembly"], Placement = [100, 0, 0, 0, 0, 0, 1], Extensions = ["App::GeoFeatureGroupExtensionPython"] },
            new Fc("Assembly", "Assembly::AssemblyObject") { Group = ["Part"], Placement = [20, 0, 0, 0, 0, 0, 1], Extensions = ["App::OriginGroupExtension"] },
            new Fc("Part", "App::Part") { Group = ["Box"], Placement = [3, 0, 0, 0, 0, 0, 1], Extensions = ["App::OriginGroupExtension"] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Equal(123, ((Shape)value.Part).Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task A_plain_group_by_its_extension_neither_places_nor_hides_and_an_App_Part_in_it_still_does()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Folder", "App::FeaturePython") { Group = ["Part", "Loose"], Placement = [500, 0, 0, 0, 0, 0, 1], Shown = false, Extensions = ["App::GroupExtensionPython"] },
            new Fc("Part", "App::Part") { Group = ["Box"], Placement = [10, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Loose", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Box", "Loose"], value.BodyNames);
        Assert.Equal(10, ((Shape)value.Part).Bounds().Value.Minimum.X, 6);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task An_object_a_plain_group_and_an_App_Part_both_list_is_placed_by_the_Part()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Group", "App::DocumentObjectGroup") { Group = ["Box"] },
            new Fc("Part", "App::Part") { Group = ["Box"], Placement = [10, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Equal(10, ((Shape)value.Part).Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task A_placed_container_of_a_kind_Swarf_doesnt_know_is_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Holder", "Custom::Holder") { Group = ["Box"], Placement = [100, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Contains("\"Box\", in \"Holder\" (Custom::Holder)", Warned(value, "swarf.import-freecad-unknown-container").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_a_link_group_holds_is_left_out_and_named_never_placed_by_guess()
    {
        // FreeCAD's documentation couldn't be read to establish how a link group places its members (S7): left out, named.
        var value = await Part(Fcstd(
        [
            new Fc("LinkGroup", "App::LinkGroup") { Label = "Kit", Placement = [100, 0, 0, 0, 0, 0, 1],
                Extra = "<Property name=\"ElementList\" type=\"App::PropertyLinkList\"><LinkList count=\"1\"><Link value=\"Box\"/></LinkList></Property>\n" },
            new Fc("Box", "Part::Box") { Label = "Bolt", Shape = Box(10, 10, 10) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        Assert.Contains("\"Kit\" (LinkGroup), a link group holding \"Bolt\" (Box)", Warned(value, "swarf.import-freecad-link").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Containers_that_hold_each_other_in_a_loop_leave_what_they_hold_out_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("A", "App::Part") { Group = ["B"], Placement = [10, 0, 0, 0, 0, 0, 1] },
            new Fc("B", "App::Part") { Group = ["A", "Box"], Placement = [0, 10, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        Assert.Contains("in a loop", Warned(value, "swarf.import-freecad-placement").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Twenty_thousand_nested_groups_read_in_linear_time_and_memory()
    {
        // Each holder's frame is worked out once (S4): 15.6 GB and 8 s before, by walking every object's holders afresh.
        var list = new List<Fc>();
        for (var i = 0; i < 19_998; i++)
        {
            list.Add(new Fc($"G{i}", i % 2 == 0 ? "App::DocumentObjectGroup" : "App::Part") { Group = [$"G{i + 1}"], Placement = i % 2 == 0 ? null : [0.001, 0, 0, 0, 0, 0, 1] });
        }

        list.Add(new Fc("G19998", "App::DocumentObjectGroup") { Group = ["Box"] });
        list.Add(new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) });
        var bytes = Fcstd(list, gui: false);

        // What it allocates is the measure that doesn't depend on the machine: linear, a few hundred bytes an object beside
        // the XML. The time is the best of up to five, under a bound well clear of the 8 s it took when quadratic, so a
        // machine busy with other runs doesn't fail it: about 0.2 s alone, 1.1 s at best with the machine full (round 3).
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var read = FreeCadDocument.OpenFreeCad(bytes, "deep.FCStd", Token);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - allocated < 500L * 1024 * 1024);
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 5 && best >= TimeSpan.FromSeconds(3 * Machine.Slower); i++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            FreeCadDocument.OpenFreeCad(bytes, "deep.FCStd", Token);
            best = clock.Elapsed < best ? clock.Elapsed : best;
        }

        Assert.True(best < TimeSpan.FromSeconds(3 * Machine.Slower), $"{best.TotalMilliseconds} ms at best");
        // 9,999 App::Parts each 0.001 mm along X.
        Assert.Equal(9.999, read.Bodies.Single().Solid.Bounds().Value.Minimum.X, 6);
    }

    // ----- Placements (review 1, S3 and N1)

    [Fact]
    public async Task A_placement_by_angle_and_axis_is_read_first_as_FreeCAD_reads_it()
    {
        // The quaternion says no turn; A and the axis say 90° about Z, which FreeCAD takes.
        Fc[] objects =
        [
            new Fc("Part", "App::Part") { Group = ["Box"], Placement = [0, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(10, 20, 30) },
        ];
        var value = await Part(Edited(objects, d => d.Replace("A=\"0\" Ox=\"0\" Oy=\"0\" Oz=\"1\"", "A=\"1.5707963267948966\" Ox=\"0\" Oy=\"0\" Oz=\"1\"", StringComparison.Ordinal)));
        var bounds = ((Shape)value.Part).Bounds().Value;
        Assert.Equal(-20, bounds.Minimum.X, 6);
        Assert.Equal(10, bounds.Maximum.Y, 6);
    }

    [Fact]
    public async Task A_container_placed_absurdly_far_leaves_what_it_holds_out_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Part", "App::Part") { Group = ["Box"], Placement = [1e300, 0, 0, 0, 0, 0, 1] },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        var placement = Warned(value, "swarf.import-freecad-placement").Message;
        Assert.Contains("\"Box\" (placed there by \"Part\", which holds it) in part.FCStd lies more than 10 km from the origin, farther than Swarf imports", placement, StringComparison.Ordinal);
        Assert.DoesNotContain("trusted", placement, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shape_whose_own_BREP_places_it_absurdly_far_is_left_out_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Far", "Part::Box") { Shape = Box(1, 1, 1, at: 1e9) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        Assert.Contains("\"Far\" in part.FCStd lies more than 10 km from the origin, farther than Swarf imports, so it is left out", Warned(value, "swarf.import-freecad-placement").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shape_stored_mirrored_is_left_out_said_never_imported_inside_out()
    {
        var mirrored = BrepImportTests.Mirroring(Box(10, 10, 10).Moved(BrepImportTests.Mirror));
        var value = await Part(Fcstd(
        [
            new Fc("Mirror", "Part::Box") { ShapeBytes = mirrored },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        Assert.Equal(1, value.Part.Volume, 6);
        Assert.Contains("\"Mirror\"", Warned(value, "swarf.import-freecad-mirrored").Message, StringComparison.Ordinal);
        var alone = await Error(Fcstd([new Fc("Mirror", "Part::Box") { ShapeBytes = mirrored }]));
        Assert.Contains("mirrored", alone.Message, StringComparison.Ordinal);
    }

    // One FreeCAD's Reverse shapes made, inside out where it stands: turned round and said, by the rule a BREP's is
    // (ExactSolids), and one mirrored too still left out.
    [Fact]
    public async Task A_shape_stored_inside_out_is_turned_round_and_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Turned", "Part::Reverse") { Shape = Box(10, 10, 10).Reversed() },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Turned", "Other"], value.BodyNames);
        Assert.Equal(1001, value.Part.Volume, 6);
        Assert.Contains("\"Turned\" in part.FCStd was stored inside out", Warned(value, "swarf.import-freecad-inside-out").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-mirrored");
        var mirrored = BrepImportTests.Mirroring(Box(10, 10, 10).Moved(BrepImportTests.Mirror).Reversed());
        Assert.Contains("mirrored", (await Error(Fcstd([new Fc("Mirror", "Part::Box") { ShapeBytes = mirrored }]))).Message, StringComparison.Ordinal);
    }

    // A mirror within a solid leaves it out, and one within another too (from Kerf 0.13.0). One invalid as
    // stored is said so though it passes once turned round, and one missing a face is left out by name, the rest brought in.
    [Fact]
    public async Task Solids_mirrored_within_invalid_as_stored_or_not_closed_are_each_told_for_what_they_are()
    {
        static Shape Solid(params Shape[] shells) => (Shape)Kerf.Topology.Solid.Create(shells.Select(s => (Shell)s));
        static Shape Shell(Shape box) => (Shape)box.Shells()[0];
        var mirror = BrepImportTests.Mirror;
        // One on the shell alone, and one on the whole shape too, which Kerf refuses to read with no room for its copy.
        foreach (var twice in new[] { false, true })
        {
            var solid = Solid(Shell(Box(10, 20, 30)).Moved(mirror));
            var left = await Error(Fcstd([new Fc("Within", "Part::Feature") { ShapeBytes = BrepImportTests.Mirroring(twice ? solid.Moved(mirror) : solid) }]));
            Assert.Contains("\"Within\" in part.FCStd is stored mirrored or scaled", left.Message, StringComparison.Ordinal);
        }

        var two = await Part(Fcstd([new Fc("Two", "Part::Feature") { Shape = Solid(Shell(Box(10, 10, 10)), Shell(Box(20, 20, 20, at: 50)).Reversed()) }]));
        Assert.Contains("\"Two\"", Warned(two, "swarf.import-freecad-invalid-solid").Message, StringComparison.Ordinal);

        var open = new Fc("Gap", "Part::Feature") { Shape = Solid((Shape)Kerf.Topology.Shell.Create(Box(10, 10, 10).Faces().Skip(1))) };
        var rest = await Part(Fcstd([open, new Fc("Whole", "Part::Box") { Shape = Box(1, 1, 1) }]));
        Assert.Equal(["Whole"], rest.BodyNames);
        Assert.StartsWith("\"Gap\" in part.FCStd isn't a closed solid: a face is missing", Warned(rest, "swarf.import-freecad-open").Message, StringComparison.Ordinal);
        Assert.Contains("isn't a closed solid", (await Error(Fcstd([open]))).Message, StringComparison.Ordinal);
    }

    // A 10 mm box's text BREP with the placements given added to its table (each "1" and a matrix's three rows, or "2" and
    // pairs of a number and a power, ending 0), its root placed by the one numbered `root` (review 5, S1). Kerf writes the
    // box with no placements and its root as "+1 0".
    internal static byte[] RootPlaced(string[] places, int root)
    {
        var brep = Encoding.Latin1.GetString(Brep(Box(10, 10, 10))).Replace("\r\n", "\n", StringComparison.Ordinal);
        var at = brep.IndexOf("Locations 0\n", StringComparison.Ordinal);
        var geometry = brep.IndexOf("Curve2ds", StringComparison.Ordinal);
        Assert.True(at >= 0 && geometry > at);
        var text = (brep[..at] + $"Locations {places.Length}\n" + string.Concat(places.Select(p => p + "\n")) + brep[geometry..]).TrimEnd();
        Assert.EndsWith("\n+1 0", text, StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(text[..^1] + root.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");
    }

    private const string Moved5 = "1\n1 0 0 5\n0 1 0 0\n0 0 1 0";
    private const string Turned = "1\n0 -1 0 0\n1 0 0 0\n0 0 1 0";
    internal const string Twice = "1\n2 0 0 0\n0 2 0 0\n0 0 2 0";
    private const string Half = "1\n0.5 0 0 0\n0 0.5 0 0\n0 0 0.5 0";
    private const string Thousandth = "1\n0.001 0 0 0\n0 0.001 0 0\n0 0 0.001 0";
    private const string MirroredInX = "1\n-1 0 0 0\n0 1 0 0\n0 0 1 0";

    // Kerf makes a scale on a shape's own placement part of its geometry, and says so (exchange.root-scaled with the scale,
    // from Kerf 0.10.0-offline.25, its decision 6205): a shape FreeCAD places is rigid, so it is left out, said. So is a
    // mirror, from Kerf 0.13.0.
    [Theory]
    [InlineData("scaled 2", new[] { Twice }, 1)]
    [InlineData("scaled 0.001", new[] { Thousandth }, 1)]
    [InlineData("mirrored", new[] { MirroredInX }, 1)]
    [InlineData("a scale deeper in its chain", new[] { Moved5, Twice, "2 1 1 2 1 0" }, 3)]
    [InlineData("a scale to a power", new[] { Twice, "2 1 -1 0" }, 2)]
    [InlineData("a scale numbered after a repeat Kerf doesn't number", new[] { Moved5, "2 1 1 0", Twice }, 2)]
    public async Task A_shape_whose_own_placement_scales_or_mirrors_is_left_out_said_never_imported_the_wrong_size(string what, string[] places, int root)
    {
        var value = await Part(Fcstd(
        [
            new Fc("C", "Part::Feature") { Label = "Scaled", ShapeBytes = RootPlaced(places, root) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.True(value.BodyNames.SequenceEqual(["Other"]), what);
        Assert.Equal(1, value.Part.Volume, 6);
        Assert.Contains("\"Scaled\" (C) in part.FCStd is stored mirrored or scaled", Warned(value, "swarf.import-freecad-mirrored").Message, StringComparison.Ordinal);
    }

    // Its neighbours, read at their size and where they are placed: rigid placements, a chain of them, scales that cancel,
    // and a number past the table's end, which Kerf reads as no placement.
    [Theory]
    [InlineData("moved", new[] { Moved5 }, 1, 5)]
    [InlineData("turned", new[] { Turned }, 1, -10)]
    [InlineData("a chain of rigid placements", new[] { Moved5, Turned, "2 1 1 2 1 0" }, 3, -10)]
    [InlineData("scales that cancel", new[] { Twice, Half, "2 1 1 2 1 0" }, 3, 0)]
    [InlineData("the placement before a repeat", new[] { Moved5, "2 1 1 0", Twice }, 1, 5)]
    [InlineData("a number past the table", new[] { Twice }, 2, 0)]
    public async Task A_shape_whose_own_placement_is_rigid_comes_in_at_its_size(string what, string[] places, int root, double minX)
    {
        var value = await Part(Fcstd([new Fc("C", "Part::Feature") { Label = "Placed", ShapeBytes = RootPlaced(places, root) }]));
        Assert.True(value.BodyNames.SequenceEqual(["Placed"]), what);
        Assert.Equal(1000, value.Part.Volume, 6);
        Assert.Equal(minX, ((Shape)value.Part).Bounds().Value.Minimum.X, 6);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-mirrored");
    }

    // The same in binary BREP: the table's placements are "Locations n", a line's end, then each a byte (1) and twelve
    // doubles; the root's placement is the last four bytes.
    [Fact]
    public async Task A_binary_shape_whose_own_placement_scales_is_left_out_and_a_moved_one_read()
    {
        static byte[] Placed(double[] m)
        {
            var brep = Brep(Box(10, 10, 10), binary: true);
            var at = brep.AsSpan().IndexOf("Locations 0\n"u8);
            Assert.True(at >= 0);
            Assert.Equal(0, BitConverter.ToInt32(brep, brep.Length - 4));
            var place = new byte[1 + (12 * 8)];
            place[0] = 1;
            for (var i = 0; i < 12; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(place.AsSpan(1 + (8 * i)), m[i]);
            }

            byte[] placed = [.. brep[..at], .. "Locations 1\n"u8, .. place, .. brep[(at + 12)..]];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(placed.AsSpan(placed.Length - 4), 1);
            return placed;
        }

        Fc Shape(string name, double[] m) => new(name, "Part::Feature") { ShapeBytes = Placed(m), ShapeFile = $"PartShape{name}.bin" };
        var scaled = Shape("Scaled", [2, 0, 0, 0, 0, 2, 0, 0, 0, 0, 2, 0]);
        var moved = Shape("Moved", [1, 0, 0, 5, 0, 1, 0, 0, 0, 0, 1, 0]);
        var value = await Part(Fcstd([scaled, moved], more: [("PartShapeScaled.bin", scaled.ShapeBytes!), ("PartShapeMoved.bin", moved.ShapeBytes!)]));
        Assert.Equal(["Moved"], value.BodyNames);
        Assert.Equal(1000, value.Part.Volume, 6);
        Assert.Equal(5, ((Shape)value.Part).Bounds().Value.Minimum.X, 6);
        Assert.Contains("\"Scaled\"", Warned(value, "swarf.import-freecad-mirrored").Message, StringComparison.Ordinal);
    }

    // ----- Review 6: placements that aren't rigid left out (S1), and the table of placements bounded (M1)

    private const string ShearYByX = "1\n1 0 0 0\n1 1 0 0\n0 0 1 0";
    private const string ShearXByY = "1\n1 1 0 0\n0 1 0 0\n0 0 1 0";
    private const string Uneven = "1\n2 0 0 0\n0 1 0 0\n0 0 0.5 0";

    // A matrix's twelve numbers as a text placement, each written as `format` writes it.
    private static string PlaceText(double[] m, string format) =>
        "1\n" + string.Join("\n", Enumerable.Range(0, 3).Select(r => string.Join(" ", m.Skip(4 * r).Take(4).Select(v => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture)))));

    // A turn by `angle` about the unit axis (x, y, z), moved by 3 along x, row by row.
    private static double[] TurnAbout(double x, double y, double z, double angle)
    {
        double c = Math.Cos(angle), s = Math.Sin(angle), t = 1 - c;
        return [t * x * x + c, t * x * y - s * z, t * x * z + s * y, 3, t * x * y + s * z, t * y * y + c, t * y * z - s * x, 0, t * x * z - s * y, t * y * z + s * x, t * z * z + c, 0];
    }

    // Kerf (as OCCT's gp_Trsf::SetValues) takes the cube root of a matrix's determinant as its scale and squares the rest up,
    // saying nothing: a shear `y += x` (determinant 1) came in turned 45°, and a scale of 2, 1, 0.5 at the box's stored size,
    // which the file doesn't say. FreeCAD and Kerf write only rigid placements, so a table holding any other is left out.
    [Theory]
    [InlineData("a shear y += x at the root", new[] { ShearYByX }, 1)]
    [InlineData("a shear x += y at the root", new[] { ShearXByY }, 1)]
    [InlineData("an uneven scale 2, 1, 0.5 at the root", new[] { Uneven }, 1)]
    [InlineData("a shear in the root's chain", new[] { Moved5, ShearYByX, "2 1 1 2 1 0" }, 3)]
    [InlineData("a shear in the table the root doesn't use", new[] { Moved5, ShearYByX }, 1)]
    public async Task A_shape_whose_table_of_placements_holds_one_that_isnt_rigid_is_left_out_said(string what, string[] places, int root)
    {
        var value = await Part(Fcstd(
        [
            new Fc("C", "Part::Feature") { Label = "Sheared", ShapeBytes = RootPlaced(places, root) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.True(value.BodyNames.SequenceEqual(["Other"]), what);
        Assert.Equal(1, value.Part.Volume, 6);
        Assert.Contains("\"Sheared\" (C) in part.FCStd is stored mirrored or scaled, or placed sheared or scaled unevenly", Warned(value, "swarf.import-freecad-mirrored").Message, StringComparison.Ordinal);
    }

    // Below the root: the solid's shell placed by the shear, or the uneven scale. Kerf's own check sees a scale of 1 there,
    // and so does Swarf's check of the faces' placements, so only the table can tell.
    [Theory]
    [InlineData(ShearYByX)]
    [InlineData(Uneven)]
    public async Task A_shell_placed_by_a_placement_that_isnt_rigid_is_left_out_said(string place)
    {
        var text = Encoding.Latin1.GetString(RootPlaced([place], 0));
        var shell = new System.Text.RegularExpressions.Regex(@"(So\s+\d+\s+[+-]\d+) 0 \*");
        Assert.Matches(shell, text);
        var value = await Part(Fcstd(
        [
            new Fc("C", "Part::Feature") { Label = "Sheared", ShapeBytes = Encoding.Latin1.GetBytes(shell.Replace(text, "$1 1 *")) },
            new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1, at: 50) },
        ]));
        Assert.Equal(["Other"], value.BodyNames);
        Assert.Contains("\"Sheared\" (C)", Warned(value, "swarf.import-freecad-mirrored").Message, StringComparison.Ordinal);
    }

    // Rigid placements still come in, written to 17 digits as Kerf writes them or to 15 as older OCCT does: a part in a
    // billion is far above what the digits leave.
    [Theory]
    [InlineData(0.0, 0.0, 1.0, 30.0, "R")]
    [InlineData(0.0, 0.0, 1.0, 30.0, "G15")]
    [InlineData(0.57735026918962573, 0.57735026918962573, 0.57735026918962573, 40.0, "R")]
    [InlineData(0.57735026918962573, 0.57735026918962573, 0.57735026918962573, 40.0, "G15")]
    [InlineData(0.0, 0.6, 0.8, 123.0, "G15")]
    public async Task A_shape_turned_and_moved_rigidly_comes_in(double x, double y, double z, double degrees, string format)
    {
        var turn = TurnAbout(x, y, z, degrees * Math.PI / 180);
        var value = await Part(Fcstd([new Fc("C", "Part::Feature") { Label = "Turned", ShapeBytes = RootPlaced([PlaceText(turn, format), Moved5, "2 1 1 2 1 0"], 3) }]));
        Assert.Equal(["Turned"], value.BodyNames);
        Assert.Equal(1000, value.Part.Volume, 6);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-mirrored");
    }

    // Review 6, M1 (probe 610): 1,000 moves, a chain of 999 of them, then `records` products, each one move to a power times
    // the chain, all distinct. A product copies its right-hand chain, so each 18-byte line makes 999 items, which Kerf keeps:
    // 50,000 lines are a document of 116 KB, and Kerf held 8 GB (the counter 1.9 GB). `shapes` false leaves out the table of
    // shapes, which Kerf looks for only after reading the placements.
    private static byte[] ManyPlacements(int records, bool shapes = true)
    {
        var places = new List<string>(1001 + records);
        places.AddRange(Enumerable.Range(0, 1000).Select(i => PlaceText([1, 0, 0, i, 0, 1, 0, 0, 0, 0, 1, 0], "R")));
        places.Add("2 " + string.Concat(Enumerable.Range(1, 999).Select(i => $"{i} 1 ")) + "0");
        places.AddRange(Enumerable.Range(0, records).Select(i => $"2 1001 1 {1 + (i % 1000)} {2 + (i / 1000)} 0"));
        var brep = RootPlaced([.. places], 1);
        return shapes ? brep : Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(brep).Replace("TShapes", "Tshapes", StringComparison.Ordinal));
    }

    // The same in binary: each placement a byte (1, or 2) and twelve doubles, or pairs of a number and a power ending 0.
    private static byte[] ManyPlacementsBinary(int records)
    {
        var brep = Brep(Box(10, 10, 10), binary: true);
        var at = brep.AsSpan().IndexOf("Locations 0\n"u8);
        Assert.True(at >= 0);
        var places = new List<byte>(Encoding.ASCII.GetBytes($"Locations {1001 + records}\n"));
        void Int(int v)
        {
            var bytes = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes, v);
            places.AddRange(bytes);
        }

        for (var i = 0; i < 1000; i++)
        {
            places.Add(1);
            foreach (var v in new double[] { 1, 0, 0, i, 0, 1, 0, 0, 0, 0, 1, 0 })
            {
                var bytes = new byte[8];
                System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes, v);
                places.AddRange(bytes);
            }
        }

        places.Add(2);
        for (var i = 1; i <= 999; i++)
        {
            Int(i);
            Int(1);
        }

        Int(0);
        for (var i = 0; i < records; i++)
        {
            places.Add(2);
            Int(1001);
            Int(1);
            Int(1 + (i % 1000));
            Int(2 + (i / 1000));
            Int(0);
        }

        byte[] placed = [.. brep[..at], .. places, .. brep[(at + 12)..]];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(placed.AsSpan(placed.Length - 4), 1);
        return placed;
    }

    [Fact]
    public void A_table_of_placements_making_millions_of_items_is_refused_within_a_second_holding_little()
    {
        // Review 6's 116 KB document: 50 million items. Kerf counts them as its reading makes them, and refuses past the
        // document's 2,000,000 before making more, read once within the document's budget (from Kerf 0.10.0-offline.25, its
        // decision 6202; the shape was read up to 14 times before, doubling a measure from 10): about 180 MB allocated, nearly
        // all of it gone at once, in well under half a second.
        var doc = Fcstd([new Fc("C", "Part::Feature") { Label = "Placed", ShapeBytes = ManyPlacements(50_000) }], gui: false);
        Assert.True(doc.Length < 130_000, $"{doc.Length} bytes");
        var refused = RefusedBounded(doc, 1_000, TimeSpan.FromSeconds(2));
        Assert.Equal("swarf.import-too-large", refused.Code);
        Assert.Equal("The shape of \"Placed\" (C) in b.FCStd holds more placements than Swarf reads: Kerf's reading of its table of placements, with every shape's before it, makes more than the 2,000,000 items Swarf reads in a FreeCAD document (as several hundred thousand holes or other features patterned into one part would; 20,000 placed copies make about 130,000).", refused.Said);
        Assert.StartsWith("Split the document in FreeCAD", refused.Try, StringComparison.Ordinal);
        Assert.Contains("A document that holds few shapes may be damaged: open it in FreeCAD, recompute it (Ctrl+R) and save it again.", refused.Try, StringComparison.Ordinal);
        // Kerf's code and its figures, never its words (D17).
        Assert.Matches(@"^Kerf: exchange\.limit-exceeded \(count \d+, limit 2000000\)$", refused.Detail);

        // Its larger neighbour (446 KB, 200 million items), the same in binary, and the same with no table of shapes, whose
        // placements Kerf still reads.
        Assert.Equal("swarf.import-too-large", RefusedBounded(Fcstd([new Fc("C", "Part::Feature") { ShapeBytes = ManyPlacements(200_000) }], gui: false), 1_200, TimeSpan.FromSeconds(2)).Code);
        var binary = ManyPlacementsBinary(50_000);
        Assert.Equal("swarf.import-too-large", RefusedBounded(Fcstd([new Fc("C", "Part::Feature") { ShapeBytes = binary, ShapeFile = "PartShapeC.bin" }], gui: false, more: [("PartShapeC.bin", binary)]), 1_000, TimeSpan.FromSeconds(2)).Code);
        Assert.Equal("swarf.import-too-large", RefusedBounded(Fcstd([new Fc("C", "Part::Feature") { ShapeBytes = ManyPlacements(50_000, shapes: false) }], gui: false), 1_000, TimeSpan.FromSeconds(2)).Code);
    }

    [Fact]
    public void The_placements_bound_is_the_documents_over_every_shape_read()
    {
        // Two shapes of 1,200 moves each, each move counted by Kerf as made and as hashed to number it: 2,400 a shape, which
        // the document's budget is charged exactly, each shape read once (from Kerf 0.10.0-offline.25, its decision 6202).
        // So within 4,800 both come in; within 4,799, the second, read within the 2,399 left, is refused, and Kerf says the
        // budget refused it. The tests' bound is smaller; the rule is the same.
        var moves = RootPlaced([.. Enumerable.Range(0, 1200).Select(i => PlaceText([1, 0, 0, i, 0, 1, 0, 0, 0, 0, 1, 0], "R"))], 1);
        var doc = Fcstd([new Fc("A", "Part::Feature") { ShapeBytes = moves }, new Fc("B", "Part::Feature") { ShapeBytes = moves }], gui: false);
        Assert.Equal(2, FreeCadDocument.OpenFreeCad(doc, "two.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxPlacementItems = 4_800 }).Bodies.Count);
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(doc, "two.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxPlacementItems = 4_799 }));
        Assert.Matches(@"^Kerf: exchange\.limit-exceeded \(count \d+, limit 2399\)$", refused.Detail);
        Assert.StartsWith("The shape of \"B\" in two.FCStd holds more placements than Swarf reads", refused.Said, StringComparison.Ordinal);
        Assert.Contains("more than the 4,799 items", refused.Said, StringComparison.Ordinal);
    }

    [Fact]
    public void The_walks_bound_is_the_documents_over_every_shape_read()
    {
        // Kerf's walks over each shape are bounded for the document too (ko25's review 1), so many shapes each made slow
        // within a shape's limit (each of review 8's 1,100 boxes under chains took three minutes) can't add up to hours.
        // Two shapes of 100 boxes: within twice one shape's steps both come in; one step fewer, the second is refused,
        // and Kerf says the budget refused it. The tests' bound is smaller; the rule is the same.
        var shape = Brep(Shared(10, 10));
        var counted = new Kerf.Exchange.BrepBudget(long.MaxValue, long.MaxValue, long.MaxValue);
        using (var stream = new MemoryStream(shape))
        {
            Assert.True(Kerf.Exchange.Brep.Read(stream, null, counted, Token).IsSuccess);
        }

        var steps = counted.TraversalStepsUsed;
        Assert.True(steps > 0);
        var doc = Fcstd([new Fc("A", "Part::Compound") { ShapeBytes = shape }, new Fc("B", "Part::Compound") { ShapeBytes = shape }], gui: false);
        Assert.Equal(200, FreeCadDocument.OpenFreeCad(doc, "two.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxWalkSteps = 2 * steps }).Bodies.Count);
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(doc, "two.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxWalkSteps = (2 * steps) - 1 }));
        Assert.Equal("swarf.import-too-large", refused.Code);
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"The shape of \"B\" in two.FCStd, with every shape's before it, lists its parts, or its edges' curves, so many times over that Kerf would take too long to read them: Kerf's walks over them take more than the {(2 * steps) - 1:N0} steps Swarf allows a FreeCAD document, so the document isn't read."), refused.Said);
        Assert.Matches($@"^Kerf: exchange\.limit-exceeded \(count \d+, limit {steps - 1}\)$", refused.Detail);
    }

    [Fact]
    public void Twenty_thousand_placed_copies_moved_once_twice_or_three_times_still_come_in()
    {
        // FreeCAD writes a placement or two for each placed part of a shape: a compound of 20,000 copies of a box, each moved
        // once, twice or three times (a chain of one to three items), counts about 160,000 items made or walked, far within
        // the bound.
        var x = Placement.Translation(new Vector3D(0, 0, 1));
        var y = Placement.Translation(new Vector3D(0, 1, 0));
        var box = Box(1, 1, 1);
        var copies = Compound.Create(Enumerable.Range(0, 20_000).Select(i =>
        {
            var copy = box.Moved(Placement.Translation(new Vector3D(2 * i, 0, 0)));
            return i % 3 == 0 ? copy : i % 3 == 1 ? copy.Moved(x) : copy.Moved(x).Moved(y);
        }));
        var read = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("C", "Part::Compound") { Label = "Copies", Shape = copies }], gui: false), "copies.FCStd", Token);
        Assert.Equal(20_000, read.Bodies.Count);
        Assert.DoesNotContain(read.Notes, n => n.Code == "swarf.import-freecad-mirrored");
    }

    // Review 7's walk: n copies of a box whose every sub-shape (shell, faces, wires, edges, vertices) is placed by one chain of
    // k moves, a millimetre each, written by hand onto Kerf's BREP of the copies.
    private static byte[] Walked(int n, int k)
    {
        var box = Box(1, 1, 1);
        var text = Encoding.Latin1.GetString(Brep(Compound.Create(Enumerable.Range(0, n).Select(i => box.Moved(Placement.Translation(new Vector3D(2 * i, 0, 0))))))).Replace("\r\n", "\n", StringComparison.Ordinal);
        var places = System.Text.RegularExpressions.Regex.Match(text, "Locations (\\d+)\n");
        var count = int.Parse(places.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var geometry = text.IndexOf("Curve2ds", StringComparison.Ordinal);
        var extra = new StringBuilder();
        for (var i = 0; i < k; i++)
        {
            extra.Append(PlaceText([1, 0, 0, 0.001 * (i + 1), 0, 1, 0, 0, 0, 0, 1, 0], "R")).Append('\n');
        }

        extra.Append("2 ").Append(string.Concat(Enumerable.Range(count + 1, k).Select(i => $"{i} 1 "))).Append("0\n");
        var chain = count + k + 1;
        var head = text[..places.Index] + $"Locations {chain}\n" + text[(places.Index + places.Length)..geometry] + extra + text[geometry..];
        var at = head.IndexOf("TShapes", StringComparison.Ordinal);
        var lines = head[at..].Split('\n');
        for (var i = 0; i < lines.Length - 1; i++)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(lines[i].Trim(), @"^([+-]\d+ \d+ )*\*$"))
            {
                lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], @"([+-]\d+) 0(?= )", x => $"{x.Groups[1].Value} {chain}");
            }
        }

        return Encoding.Latin1.GetBytes(head[..at] + string.Join('\n', lines));
    }

    [Fact]
    public void Kerfs_own_walks_too_long_for_its_limits_are_refused_before_they_are_walked_hearing_Cancel()
    {
        // Review 7's M1: 20,000 copies of a box whose every sub-shape is placed by a chain of 700 moves (109 KB), within every
        // bound Swarf's counter had, held Cancel for 84 s inside Kerf's reading. Kerf now counts its walks' steps before it
        // takes them (0.10.0-offline.22, its decision 5101), and this one is 1.8 billion, past the 100 million Swarf gives it: refused in a
        // fraction of a second.
        var walked = Fcstd([new Fc("C", "Part::Compound") { Label = "Walked", ShapeBytes = Walked(20_000, 700) }], gui: false);
        Assert.True(walked.Length < 120_000, $"{walked.Length} bytes");
        var refused = RefusedBounded(walked, 1_000, TimeSpan.FromSeconds(2));
        Assert.Equal("swarf.import-too-large", refused.Code);
        Assert.StartsWith("The shape of \"Walked\" (C) in b.FCStd lists its parts, or its edges' curves, so many times over", refused.Said, StringComparison.Ordinal);
        Assert.Matches(@"^Kerf: exchange\.limit-exceeded \(count \d+, limit 100000000\)$", refused.Detail);

        // Round 8's version-1 face that the root doesn't use, its wire listing one edge 20,000 times and it listing the wire
        // 20,000 times (2 KB): Kerf finished every version-1 face it read, deaf to Cancel for 12 s. Refused at once.
        var box = Encoding.Latin1.GetString(Brep(Box(10, 10, 10))).Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("CASCADE Topology V3, (c) Open Cascade", "CASCADE Topology V1, (c) Matra-Datavision", StringComparison.Ordinal);
        var shapes = box.IndexOf("TShapes ", StringComparison.Ordinal);
        var eol = box.IndexOf('\n', shapes);
        var listed = box[(eol + 1)..].TrimEnd('\n').Split('\n');
        for (var i = 0; i < listed.Length; i++)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(listed[i].Trim(), @"^([+-]\d+ \d+ )*\*$") || (i == listed.Length - 1 && System.Text.RegularExpressions.Regex.IsMatch(listed[i].Trim(), @"^[+-]\d+ \d+$")))
            {
                listed[i] = System.Text.RegularExpressions.Regex.Replace(listed[i], @"([+-])(\d+) (\d+)", x => $"{x.Groups[1].Value}{int.Parse(x.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + 2} {x.Groups[3].Value}");
            }
        }

        var orphan = box[..shapes] + $"TShapes {int.Parse(box[(shapes + 8)..eol], System.Globalization.CultureInfo.InvariantCulture) + 2}\n" + string.Join('\n', listed[..^1]) + "\n" +
                     "Wi\n\n0101100\n" + string.Concat(Enumerable.Repeat("+34 0 ", 20_000)) + "*\n" +
                     "Fa\n0  1e-07 1 0\n\n0111000\n" + string.Concat(Enumerable.Repeat("+2 0 ", 20_000)) + "*\n\n" + listed[^1] + "\n";
        var face = Fcstd([new Fc("C", "Part::Feature") { Label = "Faced", ShapeBytes = Encoding.Latin1.GetBytes(orphan) }], gui: false);
        Assert.True(face.Length < 4_000, $"{face.Length} bytes");
        Assert.StartsWith("The shape of \"Faced\" (C) in b.FCStd lists its parts", RefusedBounded(face, 200, TimeSpan.FromSeconds(1)).Said, StringComparison.Ordinal);

        // Round 8's edge of 30,000 curves on as many surfaces (82 KB): each curve added compared with every one before it,
        // 450 million comparisons. Refused as Kerf's count passes its limit, in under a second, Cancel heard.
        var text = Encoding.Latin1.GetString(Brep(Box(10, 10, 10))).Replace("\r\n", "\n", StringComparison.Ordinal);
        var s = text.IndexOf("Surfaces 6\n", StringComparison.Ordinal);
        text = text[..s] + "Surfaces 30006\n" + text[(s + 11)..];
        var t = text.IndexOf("\nTriangulations", StringComparison.Ordinal) + 1;
        text = text[..t] + string.Concat(Enumerable.Repeat("1 0 0 0 1 0 -0 0 0 1 0 -1 0 \n", 30_000)) + text[t..];
        var e = text.IndexOf("1  1 0 0 10\n", StringComparison.Ordinal) + 12;
        text = text[..e] + string.Concat(Enumerable.Range(7, 30_000).Select(k => $"2  1 {k} 0 0 10\n")) + text[e..];
        var curves = Fcstd([new Fc("C", "Part::Feature") { Label = "Curved", ShapeBytes = Encoding.Latin1.GetBytes(text) }], gui: false);
        Assert.StartsWith("The shape of \"Curved\" (C) in b.FCStd lists its parts, or its edges' curves", RefusedBounded(curves, 400, TimeSpan.FromSeconds(2)).Said, StringComparison.Ordinal);
    }

    [Fact]
    public void A_solid_kept_holds_one_placement_whatever_chain_placed_it()
    {
        // 50 distinct boxes, each placed by one of five chains of 700 moves taken in turn, in a compound itself moved: each
        // solid found composes the compound's move with its chain, copying the chain (Kerf keeps the last four products a
        // thread, and five in turn find none). Kept as found, 5,000 such solids held 620 MB, 20,000 about 2.5 GB, from a table
        // Kerf counts as small. Each is kept at one placement holding the same transformation: so moving a body copies one
        // item, not 701 (about 120 KB as found).
        var chain = Placement.Translation(new Vector3D(0, 0, 0));
        for (var i = 0; i < 700; i++)
        {
            chain *= Placement.Translation(new Vector3D(0.001, 0, 0));
        }

        var ways = Enumerable.Range(0, 5).Select(j => chain * Placement.Translation(new Vector3D(0, 0, 2 * j))).ToArray();
        var boxes = Compound.Create(Enumerable.Range(0, 50).Select(i => (Solid)global::Kerf.Construction.Primitives.Box(1, 1, 1).Value.Shape.Moved(ways[i % 5])).Select(shape => ((IShape)shape).AsShape())).Moved(Placement.Translation(new Vector3D(0, 5, 0)));
        var read = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("C", "Part::Compound") { Label = "Chained", ShapeBytes = Brep(boxes) }], gui: false), "c.FCStd", Token);
        Assert.Equal(50, read.Bodies.Count);
        var solid = read.Bodies[7].Solid;
        Assert.Equal(new Point3D(0.7, 5, 4), solid.Bounds().Value.Minimum, new PointEqual());
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            _ = solid.Moved(Placement.Translation(new Vector3D(i, 0, 0)));
        }

        Assert.True(GC.GetAllocatedBytesForCurrentThread() - allocated < 2_000_000, $"{GC.GetAllocatedBytesForCurrentThread() - allocated} bytes");

        // The same solid listed twice at one place is one body, as Kerf's own list of solids gives it.
        var twice = Compound.Create([Box(1, 1, 1).Moved(chain), Box(1, 1, 1).Moved(chain)]);
        Assert.Equal(2, FreeCadDocument.OpenFreeCad(Fcstd([new Fc("C", "Part::Compound") { ShapeBytes = Brep(twice) }], gui: false), "t.FCStd", Token).Bodies.Count);
        var one = Box(1, 1, 1);
        Assert.Single(FreeCadDocument.OpenFreeCad(Fcstd([new Fc("C", "Part::Compound") { ShapeBytes = Brep(Compound.Create([one.Moved(chain), one.Moved(chain)])) }], gui: false), "o.FCStd", Token).Bodies);
    }

    private sealed class PointEqual : IEqualityComparer<Point3D>
    {
        public bool Equals(Point3D a, Point3D b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6 && Math.Abs(a.Z - b.Z) < 1e-6;

        public int GetHashCode(Point3D p) => 0;
    }

    [Fact]
    public async Task A_fault_of_Kerfs_reader_is_said_as_a_bug_in_Kerf_with_Report_never_as_the_file()
    {
        // Kerf gives a fault of its BREP reader's own as its failure (engine.fault, 0.10.0-offline.22, its decision 5104), where
        // a root scaled by 1e100 threw out of it. No small file is known to make the reader fault, so it is planted where
        // Swarf reads Kerf's answer: the reading ends there as Kerf's bug (C10), with Report a problem… offered.
        using (KerfSeam.Faults((site, _) => site == "brep-read"
                   ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(KerfFaults.Fault), "The BREP data couldn't be read: Kerf's reader met a fault of its own (a NullReferenceException), which is a bug in Kerf.")]
                   : null))
        {
            var doc = Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }]);
            var faulted = Assert.Throws<KerfFaulted>(() => FreeCadDocument.OpenFreeCad(doc, "f.FCStd", Token));
            Assert.Contains("f.FCStd", faulted.Message, StringComparison.Ordinal);
            var error = await Error(doc);
            Assert.Equal(KerfFaults.Fault, error.Code);
            Assert.True(FaultCodes.Of(error));
        }

        // Kerf's limit planted, its code and figures said as the detail, never its words.
        // (Planted on the second shape's read alone: the first, a box with no placements, is read once.)
        using (KerfSeam.Faults((site, n) => site == "brep-read" && n == 2
                   ? [Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("exchange.malformed"), "Words of Kerf's own.").WithValue("placement", 3)]
                   : null))
        {
            var read = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Other", "Part::Box") { Shape = Box(1, 1, 1) }]), "m.FCStd", Token);
            Assert.Single(read.Bodies);
            var note = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-shape-unreadable");
            Assert.Equal("Kerf: exchange.malformed (placement 3)", note.Detail);
            Assert.DoesNotContain("Words of Kerf's own", note.Detail, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("refusal-unmarked")]
    [InlineData("swarf-other")]
    public async Task What_the_reading_throws_is_said_as_whose_it_is(string kind)
    {
        // Thrown where the reader reads a solid's box (its reach, through the box seam, C32), as no file is known to make
        // Kerf throw there. Kerf's refusal it marks is the box's: unknown, said, the solid coming in. A bug in Kerf, marked or
        // told by where it was thrown, ends the reading as Kerf's, with Report a problem… offered. Kerf's refusal it doesn't
        // mark, or Swarf's own, goes on as thrown, to be said as a fault in Swarf or Kerf, never as the file damaged (C10).
        var doc = Fcstd([new Fc("Box", "Part::Box") { Label = "Box", Shape = Box(1, 1, 1) }]);
        using var thrown = KerfSeam.Throwing("box", kind switch
        {
            "refusal" => () => _ = new Direction3D(0, 0, 0),
            // A bug in Kerf by its own mark: a failed result holding kerf.engine-fault, read (Kerf 0.12, its decision 3370, says
            // Whose.Bug of it). A colour out of range was one before 0.12, and is now the caller's (its decision 3368).
            "bug" => () => _ = Kerf.Result<int>.Failure(Kerf.Diagnostic.Error(Kerf.DiagnosticCode.EngineFault, "A planted fault.")).Value,
            "bug-unmarked" => Kerf.Testing.Inside.Thrower.Null,
            "refusal-unmarked" => Kerf.Testing.Inside.Thrower.Refusal,
            _ => () => throw new KeyNotFoundException("Swarf's own."),
        });
        switch (kind)
        {
            case "refusal":
                var value = await Part(doc);
                Assert.Equal(["Box"], value.BodyNames);
                Assert.Equal("\"Box\" in part.FCStd comes in, but Kerf can't bound it (no finite box is known to hold it), so its size and where it lies aren't known.", Warned(value, Boxes.Code).Message);
                break;
            case "bug" or "bug-unmarked":
                Assert.Throws<KerfFaulted>(() => FreeCadDocument.OpenFreeCad(doc, "f.FCStd", Token));
                Assert.True(FaultCodes.Of(await Error(doc)));
                break;
            default:
                var e = Assert.ThrowsAny<Exception>(() => FreeCadDocument.OpenFreeCad(doc, "f.FCStd", Token));
                Assert.False(e is Refused or KerfFaulted, e.GetType().Name);
                break;
        }
    }

    // ----- What is left out, said (review 1, S1, S2 and N3)

    [Fact]
    public async Task A_shown_sketch_is_said_as_left_out()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = (Shape)global::Kerf.Construction.ShapeFactory.Line(new Point3D(0, 0, 0), new Point3D(5, 0, 0)).Value },
        ]));
        Assert.Contains("\"Sketch\"", Warned(value, "swarf.import-freecad-not-solid").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Loose_faces_beside_a_shapes_solids_are_said_as_left_out()
    {
        var face = (Shape)global::Kerf.Construction.ShapeFactory.FromSurface(new PlaneSurface(new Plane3D(new CoordinateSystem(Frame3D.XY))), (new Interval(-5 * 0.5, 5 * 0.5), new Interval(-5 * 0.5, 5 * 0.5)), checkResult: true).Value.Moved(Placement.Translation(new Vector3D(20, 0, 0)));
        var value = await Part(Fcstd([new Fc("Compound", "Part::Compound") { Shape = Compound.Create([Box(1, 1, 1), face]) }]));
        Assert.Equal(["Compound"], value.BodyNames);
        Assert.Contains("the faces, wires or points of \"Compound\"", Warned(value, "swarf.import-freecad-not-solid").Message, StringComparison.Ordinal);

        // Two solids sharing nothing loose: nothing said.
        var two = await Part(Fcstd([new Fc("Pair", "Part::Compound") { Shape = Compound.Create([Box(1, 1, 1), Box(1, 1, 1, at: 1)]) }]));
        Assert.Empty(two.Warnings);

        // A solid listed beside its own face: nothing is lost, so nothing is said, as of a BREP.
        var box = Box(1, 1, 1);
        Assert.Empty((await Part(Fcstd([new Fc("Own", "Part::Compound") { Shape = Compound.Create([box, (Shape)box.Faces()[0]]) }]))).Warnings);
    }

    [Fact]
    public async Task A_shape_kept_inside_Document_xml_is_said_as_such()
    {
        Fc[] objects = [new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Inline", "Part::Box") { ShapeFile = "x" }];
        var value = await Part(Edited(objects, d => d.Replace("<Part file=\"x\"/>", "<Part ElementMap=\"\" brep=\"1\">CASCADE Topology V1</Part>", StringComparison.Ordinal)));
        Assert.Contains("\"Inline\" inside its Document.xml", Warned(value, "swarf.import-freecad-inline-shape").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-no-shape");
    }

    // ----- Visibility, labels and versions (review 1, N2, S5 and S6)

    [Fact]
    public async Task The_objects_own_visibility_wins_over_GuiDocuments_as_in_FreeCAD()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Shown", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Visible = true },
            new Fc("Hidden", "Part::Box") { Shape = Box(1, 1, 1, at: 5), Shown = true, Visible = false },
        ]));
        Assert.Equal(["Shown"], value.BodyNames);
    }

    [Fact]
    public async Task A_label_of_millions_of_characters_is_cut_in_what_is_said()
    {
        var value = await Part(Fcstd(
        [
            new Fc("Box", "Part::Box") { Label = new string('x', 4_000_000), Shape = Box(1, 1, 1), Shown = false },
            new Fc("Box001", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        var hidden = Warned(value, "swarf.import-freecad-hidden");
        Assert.True(hidden.Message.Length < 1000);
        Assert.Contains(new string('x', 200) + "…\" (Box)", hidden.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_label_of_a_million_characters_on_hundreds_of_solids_reads_quickly_in_little_memory()
    {
        // Review 2, M2 (probe 92): the label was kept whole for each of 800 solids and each compared with every earlier one,
        // 18.9 s and 1.86 GB. Cut before it is numbered, named once, and renamed labels kept in a set: linear.
        var compound = Compound.Create(Enumerable.Range(0, 800).Select(i => Box(1, 1, 1, at: 2 * i)));
        var bytes = Fcstd([new Fc("C", "Part::Compound") { Label = new string('x', 1_000_000), Shape = compound }], gui: false);

        // What it allocates is the measure that doesn't depend on the machine: the XML and 800 boxes' BREP, a few hundred
        // characters of name a solid. The time is the best of up to five, under a bound well clear of the 19 s it took, so
        // a machine busy with other runs doesn't fail it: about 0.4 s alone.
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var read = FreeCadDocument.OpenFreeCad(bytes, "long.FCStd", Token);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - allocated < 400L * 1024 * 1024, $"{(GC.GetAllocatedBytesForCurrentThread() - allocated) / (1024 * 1024)} MB");
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 5 && best >= TimeSpan.FromSeconds(4 * Machine.Slower); i++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            FreeCadDocument.OpenFreeCad(bytes, "long.FCStd", Token);
            best = clock.Elapsed < best ? clock.Elapsed : best;
        }

        Assert.True(best < TimeSpan.FromSeconds(4 * Machine.Slower), $"{best.TotalMilliseconds} ms at best");

        // Each body keeps its number within the 80 characters (N7), so no two share a name; every label is cut in what is
        // said, and the renaming said once, briefly.
        Assert.Equal(800, read.Bodies.Count);
        Assert.Equal(800, read.Bodies.Select(b => b.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(read.Bodies, b => Assert.True(b.Name.Length <= ImportNames.MaxLength && b.Label.Length < 300));
        Assert.Equal(new string('x', 76) + " 800", read.Bodies[^1].Name);
        Assert.All(read.Notes, n => Assert.True(n.Words.Length < 2000));
        Assert.Contains(read.Notes, n => n.Code == "swarf.import-name-changed");
    }

    [Fact]
    public async Task A_hidden_Body_nothing_uses_is_named_though_its_features_link_back_to_it()
    {
        // Review 2, S1 (probe 86): a PartDesign feature's _Body (an App::PropertyLinkHidden, which the fixtures write as
        // FreeCAD does) is no use of the Body, so a hidden Body, an old version kept, is named, not counted.
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Old", Shape = Box(1, 1, 1), Shown = false, Group = ["Pad"], Extra = Link("Tip", "Pad") },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(1, 1, 1), Shown = false },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1, at: 5) },
        ]));
        Assert.Contains("\"Old\" (Body)", Warned(value, "swarf.import-freecad-hidden").Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden shape", value.Imported, StringComparison.Ordinal);
        Assert.Contains("_Body", Document([new Fc("Body", "PartDesign::Body") { Group = ["Pad"] }, new Fc("Pad", "PartDesign::Pad")]), StringComparison.Ordinal);
    }

    [Fact]
    public void A_notes_detail_and_an_entrys_name_are_bounded_in_what_is_said()
    {
        // Review 2, N1 (probe 80): a thousand failed objects, each its own long error: ten of them said, and how many more.
        var list = new List<Fc>();
        for (var i = 0; i < 1000; i++)
        {
            list.Add(new Fc($"B{i}", "Part::Box") { ShapeFile = "PartShapeX.brp", Invalid = true, Error = i + new string('e', 2500) });
        }

        var read = FreeCadDocument.OpenFreeCad(Fcstd(list, gui: false, more: ("PartShapeX.brp", Brep(Box(1, 1, 1)))), "f.FCStd", Token);
        var failed = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-failed");
        Assert.True(failed.Detail!.Length < 25_000, $"{failed.Detail.Length} characters");
        Assert.EndsWith("and 990 more", failed.Detail, StringComparison.Ordinal);

        // N2 (probe 88): a zip bomb's refusal names its entry cut.
        var name = new string('n', 60_000) + ".brp";
        var bomb = Zip([("Document.xml", Encoding.UTF8.GetBytes(Document([new Fc("Box", "Part::Box") { ShapeFile = name }]))), (name, new byte[3 * 1024 * 1024])]);
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(bomb, "b.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxShapeBytes = 1024 * 1024 }));
        Assert.Equal("swarf.import-too-large", refused.Code);
        Assert.True(refused.Said.Length < 1000);
    }

    [Fact]
    public async Task A_version_that_isnt_a_whole_number_is_said_as_unknown_never_older()
    {
        foreach (var head in new[] { "SchemaVersion=\"4.0\" FileVersion=\"1\"", "FileVersion=\"1\"", "SchemaVersion=\"4\" FileVersion=\"one\"" })
        {
            var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: head));
            Warned(value, "swarf.import-freecad-unknown-version");
            Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-older");
        }

        // Too large for an int is newer still: refused.
        Assert.Equal("swarf.import-freecad-newer", (await Error(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: "SchemaVersion=\"99999999999\""))).Code);
    }

    // ----- Review 3: every text bounded as it is read, each cause's words made once, Cancel heard throughout (M1)

    // Cheap shown shapes (an empty file attribute: nothing to read), each linking to one object.
    private static IEnumerable<Fc> Through(string cause, int shapes) =>
        Enumerable.Range(0, shapes).Select(i => new Fc($"D{i}", "Part::Feature") { ShapeFile = "", Extra = Link("Base", cause) });

    private static string XLinks(IEnumerable<string> files) =>
        "<Property name=\"Refs\" type=\"App::PropertyXLinkSubList\"><XLinkSubList count=\"1\">" +
        string.Concat(files.Select(f => $"<XLink file=\"{f}\" stamp=\"\" name=\"B\"/>")) + "</XLinkSubList></Property>\n";

    // A document read as a maker waits on it. What it allocates is the measure that doesn't depend on the machine. The time
    // is the best of up to five, under a bound well clear of the time the multiplied cost took, so a machine busy with
    // other runs doesn't fail it. And Cancel, asked a fifth, half and four fifths of the way through, stops it promptly: the
    // quickest of up to five tries at each point within a quarter of a second (it was seconds to minutes).
    private static FreeCadDocument.FreeCadRead ReadBounded(byte[] bytes, long mostMegabytes, TimeSpan most, bool cancels = true) =>
        Assert.IsType<FreeCadDocument.FreeCadRead>(Bounded(bytes, mostMegabytes, most, cancels));

    // The same for a document refused: refused as quickly, in as little, and as promptly stopped.
    private static Refused RefusedBounded(byte[] bytes, long mostMegabytes, TimeSpan most, TimeSpan? heard = null) => Assert.IsType<Refused>(Bounded(bytes, mostMegabytes, most, heard: heard));

    // A read, or its refusal.
    private static object ReadOrRefused(byte[] bytes, CancellationToken token)
    {
        try
        {
            return FreeCadDocument.OpenFreeCad(bytes, "b.FCStd", token);
        }
        catch (Refused refused)
        {
            return refused;
        }
    }

    // `heard`: how soon Cancel must be heard, a quarter of a second unless a case says why it may take longer.
    private static object Bounded(byte[] bytes, long mostMegabytes, TimeSpan most, bool cancels = true, TimeSpan? heard = null)
    {
        var soon = Machine.Slower * (heard ?? TimeSpan.FromMilliseconds(250));
        most *= Machine.Slower;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var read = ReadOrRefused(bytes, Token);
        var used = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (1024 * 1024);
        Assert.True(used < mostMegabytes, $"{used} MB");
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 5 && best >= most; i++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ReadOrRefused(bytes, Token);
            best = clock.Elapsed < best ? clock.Elapsed : best;
        }

        Assert.True(best < most, $"{best.TotalMilliseconds} ms at best");
        // A reading over in a few milliseconds has nothing to stop part-way.
        foreach (var part in !cancels || best < TimeSpan.FromMilliseconds(20) ? [] : new[] { 0.2, 0.5, 0.8 })
        {
            var after = best * part;
            var quickest = TimeSpan.MaxValue;
            for (var i = 0; i < 5 && quickest >= soon; i++)
            {
                using var stop = new CancellationTokenSource();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                long asked = 0;
                // The time is taken before Cancel is asked, so the read can't see it asked before the time is known.
                var asking = Task.Run(async () =>
                {
                    await Task.Delay(after, Token);
                    Interlocked.Exchange(ref asked, clock.Elapsed.Ticks);
                    await stop.CancelAsync();
                }, Token);
                try
                {
                    ReadOrRefused(bytes, stop.Token);
                    after /= 2; // read before it was asked: ask sooner on the next try
                }
                catch (OperationCanceledException)
                {
                    var late = clock.Elapsed - TimeSpan.FromTicks(Interlocked.Read(ref asked));
                    quickest = late < quickest ? late : quickest;
                }

                asking.Wait(Token);
            }

            Assert.True(quickest < soon, $"asked {part:P0} of the way through, it stopped {quickest.TotalMilliseconds} ms later at best");
        }

        return read;
    }

    [Fact]
    public void A_cause_with_hundreds_of_thousands_of_other_files_reached_by_thousands_of_shapes_reads_quickly()
    {
        // Review 3, M1 (probe 101e): one hidden object holding 400,000 XLinks to another file, and 19,000 shown shapes depending
        // on it, a 400 KB file within every bound. Each shape's note made the object's words again, its files made distinct
        // afresh each time: 221 s. Its files are now kept as read, distinct, ten at most, and its words made once: about 1.4 s
        // with the machine busy, most of it reading 18 MB of XML.
        var bytes = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("B", "Part::Feature") { Shown = false, Extra = XLinks(Enumerable.Repeat("other.FCStd", 400_000)) }, .. Through("B", 19_000)], gui: false);
        var read = ReadBounded(bytes, 1500, TimeSpan.FromSeconds(10));
        var other = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-other-document");
        Assert.Contains("\"D0\", through \"B\" (from other.FCStd)", other.Words, StringComparison.Ordinal);
        Assert.Contains("and 18990 more", other.Words, StringComparison.Ordinal);
        Assert.True(other.Words.Length < 2000);
    }

    [Fact]
    public void A_cause_with_thousands_of_long_other_files_reached_by_thousands_of_shapes_stops_when_asked()
    {
        // Probe 101f: 200,000 XLinks to one file on one object, 10,000 shapes through it. Cancelled at 5 s, it ran on to 40 s;
        // now it reads in a fraction of a second and stops within milliseconds of being asked, anywhere in the read (the
        // XML, the graph, the notes).
        var same = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("B", "Part::Feature") { Shown = false, Extra = XLinks(Enumerable.Repeat("other.FCStd", 200_000)) }, .. Through("B", 10_000)], gui: false);
        Assert.Contains("\"D0\", through \"B\" (from other.FCStd)", Assert.Single(ReadBounded(same, 1000, TimeSpan.FromSeconds(6)).Notes, n => n.Code == "swarf.import-freecad-other-document").Words, StringComparison.Ordinal);

        // Its neighbour with long names: 10,000 distinct files of 2,000 characters each on one object, 10,000 shapes.
        var files = Enumerable.Range(0, 10_000).Select(i => i + new string('f', 2_000));
        var bytes = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("B", "Part::Feature") { Shown = false, Extra = XLinks(files) }, .. Through("B", 10_000)], gui: false);
        var read = ReadBounded(bytes, 1000, TimeSpan.FromSeconds(6));
        var other = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-other-document");
        // Each file cut as it is read, ten of them said, and that there are others.
        Assert.Contains("0" + new string('f', 199) + "…", other.Words, StringComparison.Ordinal);
        Assert.Contains("and others)", other.Words, StringComparison.Ordinal);
        Assert.True(other.Words.Length < 25_000, $"{other.Words.Length} characters");
    }

    [Fact]
    public void A_long_error_or_a_long_file_name_reached_by_thousands_of_shapes_reads_quickly()
    {
        // Probe 121: an Invalid object whose Error is 10 million characters, 10,000 shapes through it. Each shape's error was
        // hashed whole: 1.8 s for 1,000 shapes, 3.2 s for 2,000, so about 16 s here. The error is cut as it is read and
        // looked at once for its object: a fifth of a second.
        var failed = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("B", "Part::Feature") { Shown = false, Invalid = true, Error = new string('e', 10_000_000) }, .. Through("B", 10_000)], gui: false);
        var read = ReadBounded(failed, 1000, TimeSpan.FromSeconds(4));
        var note = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-failed");
        Assert.Equal(new string('e', 2000) + "…", note.Detail);

        // Probe 121d: one XLink whose file is 25 million characters (here 10 million), 10,000 shapes through it: 8.3 s for
        // 2,000 shapes before.
        var named = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("B", "Part::Feature") { Shown = false, Extra = XLinks([new string('f', 10_000_000)]) }, .. Through("B", 10_000)], gui: false);
        var other = Assert.Single(ReadBounded(named, 1000, TimeSpan.FromSeconds(4)).Notes, n => n.Code == "swarf.import-freecad-other-document");
        Assert.Contains("(from " + new string('f', 200) + "…)", other.Words, StringComparison.Ordinal);
        Assert.True(other.Words.Length < 5000);
    }

    [Fact]
    public void A_long_name_is_kept_bounded_and_still_finds_its_object()
    {
        // Found looking for review 3's siblings: an object's name was a key hashed whole on every link and container edge, so a
        // Part with a name of a million characters holding 10,000 shapes took 9.6 s. A name longer than 200 characters is
        // kept cut, with a hash of the whole: 0.7 s.
        var name = new string('G', 1_000_000);
        var bytes = Fcstd([new Fc("Real", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc(name, "App::Part") { Group = [.. Enumerable.Range(0, 10_000).Select(i => $"D{i}")], Placement = [0, 0, 0, 0, 0, 0, 1], Touched = true },
            .. Enumerable.Range(0, 10_000).Select(i => new Fc($"D{i}", "Part::Feature") { ShapeFile = "" })], gui: false);
        var read = ReadBounded(bytes, 1000, TimeSpan.FromSeconds(4));
        // The Part still holds and places them, so its change is said through it, by its name cut.
        var through = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-not-recomputed");
        Assert.Contains("\"D0\", through \"" + new string('G', 200) + "…\"", through.Words, StringComparison.Ordinal);
        Assert.True(through.Words.Length < 3000, $"{through.Words.Length} characters");
    }

    [Fact]
    public async Task Two_long_names_alike_in_their_first_characters_stay_two_and_a_long_label_is_found_by_an_expression()
    {
        // A name or label is kept cut with a hash of the whole: two that differ only past the cut are still two objects, and
        // each link and <<label>> finds its own.
        var stem = new string('n', 300);
        var label = new string('L', 300) + " params";
        var value = await Part(Fcstd(
        [
            new Fc(stem + "A", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Touched = true },
            new Fc(stem + "B", "Part::Box") { Shape = Box(1, 1, 1), Shown = false },
            new Fc("Cut", "Part::Cut") { Shape = Box(5, 5, 5), Extra = Link("Base", stem + "B") },
            new Fc("Sheet", "Spreadsheet::Sheet") { Label = label, Touched = true },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1, at: 10), Extra = Expression("Length", $"&lt;&lt;{label}&gt;&gt;.width") },
        ]));
        Assert.Equal(["Cut", "Box"], value.BodyNames);
        // The Cut uses B, which didn't change; A changed and nothing imported reaches it; the Box's sheet changed.
        Assert.Contains("\"Box\", through \"" + new string('L', 200) + "…\" (Sheet)", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Cut\"", Warned(value, "swarf.import-freecad-not-recomputed").Message, StringComparison.Ordinal);
        Assert.Contains("changed and not recomputed", Warned(value, "swarf.import-freecad-stale-elsewhere").Message, StringComparison.Ordinal);
        Assert.Contains("1 hidden shape that others use", value.Imported, StringComparison.Ordinal);
    }

    [Fact]
    public void Many_causes_each_with_long_texts_reached_by_many_shapes_read_quickly()
    {
        // Many causes times many shapes: 4,000 objects, each Touched and Invalid with a 2,000-character error, ten other files
        // of 200 characters and ten missing targets, each reached by a shape; then every cause's words are made once.
        var list = new List<Fc> { new("Real", "Part::Box") { Shape = Box(1, 1, 1) } };
        for (var i = 0; i < 4_000; i++)
        {
            var missing = "<Property name=\"Miss\" type=\"App::PropertyLinkList\"><LinkList count=\"10\">" +
                          string.Concat(Enumerable.Range(0, 11).Select(k => $"<Link value=\"m{i}-{k}{new string('m', 200)}\"/>")) + "</LinkList></Property>\n";
            list.Add(new Fc($"C{i}", "Part::Feature") { Shown = false, Touched = true, Invalid = true, Error = i + new string('e', 2_000),
                Extra = XLinks(Enumerable.Range(0, 11).Select(k => $"{i}-{k}" + new string('f', 200))) + missing });
            list.Add(new Fc($"D{i}", "Part::Feature") { ShapeFile = "", Extra = Link("Base", $"C{i}") });
        }

        var read = ReadBounded(Fcstd(list, gui: false), 1500, TimeSpan.FromSeconds(8));
        foreach (var code in new[] { "swarf.import-freecad-failed", "swarf.import-freecad-not-recomputed", "swarf.import-freecad-other-document", "swarf.import-freecad-missing-dependency" })
        {
            var note = Assert.Single(read.Notes, n => n.Code == code);
            Assert.True(note.Words.Length < 30_000, $"{code}: {note.Words.Length} characters");
            Assert.Contains("and 3990 more", note.Words, StringComparison.Ordinal);
        }

        Assert.Contains("and others, which the document doesn't hold", Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-missing-dependency").Words, StringComparison.Ordinal);
        Assert.True(Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-failed").Detail!.Length < 25_000);
    }

    // ----- Review 3's NITs

    [Fact]
    public async Task What_holds_without_placing_changed_and_reaching_nothing_imported_isnt_said()
    {
        // N1: a plain group (by its type or by the group extension), an origin and its planes, a Draft Layer (by its Python
        // class, or an App::FeaturePython holding by a hidden-scope Group) and the Assembly's bill of materials, each Touched,
        // can't have changed a solid. A joint group can move parts, and a Python feature may make anything: both still said.
        var value = await Part(Fcstd(
        [
            new Fc("Group", "App::DocumentObjectGroup") { Group = ["Box"], Touched = true },
            new Fc("PyGroup", "App::FeaturePython") { Extensions = ["App::GroupExtensionPython"], Touched = true },
            new Fc("Origin", "App::Origin") { Group = ["XY_Plane"], Touched = true },
            new Fc("XY_Plane", "App::Plane") { Touched = true },
            new Fc("Layer", "App::FeaturePython") { Touched = true,
                Extra = "<Property name=\"Group\" type=\"App::PropertyLinkListHidden\"><LinkList count=\"1\"><Link value=\"Box\"/></LinkList></Property>\n" },
            new Fc("Layer001", "App::FeaturePython") { Touched = true,
                Extra = "<Property name=\"Proxy\" type=\"App::PropertyPythonObject\"><Python value=\"e30=\" encoded=\"yes\" module=\"draftobjects.layer\" class=\"Layer\"/></Property>\n" },
            new Fc("Bom", "Assembly::BomObject") { Touched = true },
            new Fc("Joints", "Assembly::JointGroup") { Touched = true },
            new Fc("Py", "Part::FeaturePython") { Touched = true },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        var said = Warned(value, "swarf.import-freecad-stale-elsewhere").Message;
        Assert.Contains("\"Joints\"", said, StringComparison.Ordinal);
        Assert.Contains("\"Py\"", said, StringComparison.Ordinal);
        foreach (var quiet in new[] { "\"Group\"", "\"PyGroup\"", "\"Origin\"", "\"XY_Plane\"", "\"Layer\"", "\"Layer001\"", "\"Bom\"" })
        {
            Assert.DoesNotContain(quiet, said, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_Body_whose_Group_or_Tip_names_an_object_the_document_doesnt_hold_is_said()
    {
        // N3: a Body's Group and Tip are links too, so one naming an object that isn't there is the missing-dependency cause
        // (probes 104 and 105; FreeCAD never saves either, so a file edited by hand).
        foreach (var (group, tip) in new[] { (new[] { "Pad", "Ghost" }, "Pad"), (new[] { "Pad" }, "Ghost") })
        {
            var value = await Part(Fcstd(
            [
                new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = group, Extra = Link("Tip", tip) },
                new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 10), Shown = false },
            ]));
            Assert.Contains("\"Plate\" (Body) (naming \"Ghost\", which the document doesn't hold)", Warned(value, "swarf.import-freecad-missing-dependency").Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_shown_feature_in_a_Body_that_isnt_its_Tip_is_named()
    {
        // N5: FreeCAD shows it, Swarf imports the Body's shape (its Tip's): left out, so said. The Tip shown, or a feature of a
        // hidden Body or in a hidden Part, says nothing: FreeCAD shows nothing more there.
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = ["Sketch", "Pad", "Pocket"], Extra = Link("Tip", "Pocket") },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = Box(1, 1, 1), Shown = false },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 20) },
            new Fc("Pocket", "PartDesign::Pocket") { Shape = Box(10, 10, 10), Extra = Link("BaseFeature", "Pad") },
            new Fc("Old", "PartDesign::Body") { Shape = Box(1, 1, 1), Shown = false, Group = ["OldPad"], Extra = Link("Tip", "Ghost2") },
            new Fc("OldPad", "PartDesign::Pad") { Shape = Box(1, 1, 1) },
            new Fc("Part", "App::Part") { Shown = false, Group = ["Inner"] },
            new Fc("Inner", "PartDesign::Body") { Shape = Box(1, 1, 1), Group = ["InnerPad"], Extra = Link("Tip", "Ghost3") },
            new Fc("InnerPad", "PartDesign::Pad") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Equal(["Plate"], value.BodyNames);
        var named = Warned(value, "swarf.import-freecad-not-tip").Message;
        Assert.StartsWith("\"Pad\" in \"Plate\" (Body) in part.FCStd is shown in FreeCAD but isn't its Body's Tip", named, StringComparison.Ordinal);
        Assert.DoesNotContain("Pocket", named, StringComparison.Ordinal);
        Assert.DoesNotContain("OldPad", named, StringComparison.Ordinal);
        Assert.DoesNotContain("InnerPad", named, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bodies_of_one_name_are_numbered_so_no_two_share_one()
    {
        // N5 (probe 103): a label "Plate 1" of one solid beside "Plate" of two gave two bodies "Plate 1". Now the name with
        // no number keeps it, and the others are numbered in turn past it.
        var beside = await Part(Fcstd(
        [
            new Fc("A", "Part::Box") { Label = "Plate 1", Shape = Box(1, 1, 1) },
            new Fc("B", "Part::Compound") { Label = "Plate", Shape = Compound.Create([Box(1, 1, 1, at: 5), Box(1, 1, 1, at: 10)]) },
        ]));
        Assert.Equal(["Plate 1", "Plate 2", "Plate 3"], beside.BodyNames);

        // Two objects of one label, each of one solid, and a third of two: numbered in turn, in the document's order.
        var alike = await Part(Fcstd(
        [
            new Fc("A", "Part::Box") { Label = "Plate", Shape = Box(1, 1, 1) },
            new Fc("B", "Part::Box") { Label = "Plate", Shape = Box(1, 1, 1, at: 5) },
            new Fc("C", "Part::Compound") { Label = "Plate", Shape = Compound.Create([Box(1, 1, 1, at: 10), Box(1, 1, 1, at: 15)]) },
            new Fc("D", "Part::Box") { Label = "Lid", Shape = Box(1, 1, 1, at: 20) },
        ]));
        Assert.Equal(["Plate 1", "Plate 2", "Plate 3", "Plate 4", "Lid"], alike.BodyNames);
        Assert.DoesNotContain(alike.Warnings, w => w.Code == "swarf.import-name-changed");

        // 2,000 labels alike in their first 80 characters, each of two solids: 4,000 names, all distinct, each at most 80.
        var two = Compound.Create([Box(1, 1, 1), Box(1, 1, 1, at: 5)]);
        var read = FreeCadDocument.OpenFreeCad(
            Fcstd([.. Enumerable.Range(0, 2_000).Select(i => new Fc($"B{i}", "Part::Compound") { Label = new string('p', 90) + i.ToString("D6", System.Globalization.CultureInfo.InvariantCulture), Shape = two })], gui: false),
            "alike.FCStd", Token);
        Assert.Equal(4_000, read.Bodies.Select(b => b.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(read.Bodies, b => Assert.True(b.Name.Length <= ImportNames.MaxLength));
    }

    // ----- Review 4: the work on shapes bounded by what they hold, not by their bytes (M1)

    // A compound of `fans[0]` placed boxes, in a compound of `fans[1]` placed copies of that, and so on: Kerf's BREP keeps each
    // shape once, so it is a few kilobytes however many solids it holds.
    private static Shape Shared(params int[] fans)
    {
        Shape s = Box(1, 1, 1);
        for (var level = 0; level < fans.Length; level++)
        {
            var below = s;
            var step = 2.0 * Math.Pow(10, level);
            s = Compound.Create(Enumerable.Range(0, fans[level]).Select(i => below.Moved(Placement.Translation(new Vector3D(i * step, level * 0.1, 0)))));
        }

        return s;
    }

    // A BREP made `levels` compounds deeper, each of ten placed copies of the one below (review 4's deepen.py). Kerf can't
    // make these (Compound.Make refuses a walk of over 10^8 shapes), so they are written by hand: the new compounds go at the
    // end of the table, where OCCT writes what holds after what it holds, so every reference before them, counted from the
    // end, moves by as many, and the root becomes the last.
    private static byte[] Deeper(byte[] brep, int levels)
    {
        var text = Encoding.Latin1.GetString(brep).Replace("\r\n", "\n", StringComparison.Ordinal);
        var at = text.IndexOf("TShapes ", StringComparison.Ordinal);
        var end = text.IndexOf('\n', at);
        var count = int.Parse(text[(at + 8)..end], System.Globalization.CultureInfo.InvariantCulture);
        var lines = text[(end + 1)..].TrimEnd().Split('\n').ToList();
        lines.RemoveAt(lines.Count - 1);
        var inList = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(lines[i], "^[01]{7}$"))
            {
                inList = true;
                continue;
            }

            if (inList)
            {
                lines[i] = System.Text.RegularExpressions.Regex.Replace(lines[i], @"([+\-ie])(\d+) (\d+)",
                    m => $"{m.Groups[1].Value}{int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + levels} {m.Groups[3].Value}");
                inList = !lines[i].Contains('*', StringComparison.Ordinal);
            }
        }

        for (var level = 1; level <= levels; level++)
        {
            lines.AddRange(["Co", "", "1100000", string.Join(" ", Enumerable.Range(2, 10).Select(l => $"+{levels - level + 2} {l}")) + " ", "*"]);
        }

        lines.AddRange(["", "+1 0"]);
        return Encoding.Latin1.GetBytes($"{text[..(at + 8)]}{count + levels}\n{string.Join('\n', lines)}\n");
    }

    private static byte[] Holding(byte[] brep) => Fcstd([new Fc("C", "Part::Compound") { Label = "Array", ShapeBytes = brep }], gui: false);

    [Fact]
    public void A_compound_sharing_what_it_holds_is_counted_once_Kerf_has_read_it_and_refused_past_the_bounds()
    {
        // Review 4, M1 (probes 230 and 231): 1 KB documents nesting placed copies. 4 deep (10,000 boxes) is an ordinary array
        // of arrays, and comes in; 5 deep took 19.7 s and 17.5 GB; 6 deep ran 43 s past Cancel; 7 deep never heard Cancel and
        // ran out of memory, said as damaged. Kerf reads 5 deep within its walk's limit (8.6 million steps), and what it holds
        // is counted, linearly, once read (143 MB on Kerf 0.13.0, under 128 before), and refused before Swarf walks it; 6 and 7 deep Kerf refuses itself, counting
        // its walk's steps before taking them (147 million and more, past the 100 million Swarf gives it).
        var three = ReadBounded(Holding(Brep(Shared(10, 10, 10))), 600, TimeSpan.FromSeconds(5));
        Assert.Equal(1_000, three.Bodies.Count);
        var four = Brep(Shared(10, 10, 10, 10));
        Assert.True(four.Length < 16_000);
        // Its Cancel is asked at three points by the 3-deep document's (the same work, a tenth of it), so not again here.
        Assert.Equal(10_000, ReadBounded(Holding(four), 4_000, TimeSpan.FromSeconds(15), cancels: false).Bodies.Count);
        var five = Holding(Deeper(four, 1));
        Assert.True(five.Length < 8_000, $"{five.Length} bytes");
        var held = RefusedBounded(five, 192, TimeSpan.FromSeconds(1));
        Assert.Equal("swarf.import-too-large", held.Code);
        Assert.Equal("b.FCStd's shapes hold at least 100,000 solids, more than the 20,000 Swarf reads in a FreeCAD document (counted as far as \"Array\" (C)).", held.Said);
        foreach (var levels in new[] { 2, 3 })
        {
            var deeper = Holding(Deeper(four, levels));
            Assert.True(deeper.Length < 8_000, $"{deeper.Length} bytes");
            // Refused in a few milliseconds, as Kerf counts its walk before taking it: nothing to stop part-way, so Cancel
            // isn't asked (a busy machine can stretch the first read past the 20 ms the helper asks it within, and the
            // refusal then comes before any Cancel can).
            var refused = Assert.IsType<Refused>(Bounded(deeper, 64, TimeSpan.FromSeconds(1), cancels: false));
            Assert.Equal("swarf.import-too-large", refused.Code);
            Assert.StartsWith("The shape of \"Array\" (C) in b.FCStd lists its parts, or its edges' curves, so many times over", refused.Said, StringComparison.Ordinal);
            Assert.Matches(@"^Kerf: exchange\.limit-exceeded \(count \d+, limit 100000000\)$", refused.Detail);
        }

        // The same, written as binary BREP.
        Assert.Equal(1_000, ReadBounded(Holding(Brep(Shared(10, 10, 10), binary: true)), 600, TimeSpan.FromSeconds(5)).Bodies.Count);
        Assert.Contains("at least 100,000 solids", RefusedBounded(Holding(Brep(Shared(10, 10, 10, 10, 10), binary: true)), 192, TimeSpan.FromSeconds(1)).Said, StringComparison.Ordinal);
    }

    // A box's BREP with the list of each of its shapes of `type` (its shell, "Sh", or its wires, "Wi") made its first entry
    // `n` times.
    private static byte[] Repeated(byte[] brep, string type, int n)
    {
        var text = Encoding.Latin1.GetString(brep);
        for (var at = text.LastIndexOf("\n" + type + "\n", StringComparison.Ordinal); at >= 0; at = at == 0 ? -1 : text.LastIndexOf("\n" + type + "\n", at - 1, StringComparison.Ordinal))
        {
            var flags = text.IndexOf('\n', text.IndexOf('\n', at + type.Length + 2) + 1);
            var end = text.IndexOf('*', flags);
            var first = text[(flags + 1)..end].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var list = new StringBuilder();
            for (var i = 0; i < n; i++)
            {
                list.Append(first[0]).Append(' ').Append(first[1]).Append(i % 10 == 9 ? '\n' : ' ');
            }

            text = text[..(flags + 1)] + list + text[end..];
        }

        return Encoding.Latin1.GetBytes(text);
    }

    // A box's BREP whose shell names its first face `n` times, each name spelt with `orientation` as its first character, on
    // the lines after the flags or (`sameLine`) on the flags' own line.
    private static byte[] Named(byte[] brep, int n, char orientation, bool sameLine)
    {
        var text = Encoding.Latin1.GetString(brep).Replace("\r\n", "\n", StringComparison.Ordinal);
        var at = text.LastIndexOf("\nSh\n", StringComparison.Ordinal);
        var flags = text.IndexOf('\n', text.IndexOf('\n', at + 4) + 1);
        var end = text.IndexOf('*', flags);
        var first = text[(flags + 1)..end].Split(' ', '\n', StringSplitOptions.RemoveEmptyEntries);
        // Written as bytes, a name at a time: 20,000,000 of them are 117 MB, which a string would double.
        var name = Encoding.Latin1.GetBytes($"{orientation}{first[0][1..]} {first[1]}");
        var head = Encoding.Latin1.GetBytes(text[..flags] + (sameLine ? " " : "\n"));
        var tail = Encoding.Latin1.GetBytes(text[end..]);
        var bytes = new byte[head.Length + ((long)n * (name.Length + 1)) + tail.Length];
        head.CopyTo(bytes, 0);
        var written = head.Length;
        for (var i = 0; i < n; i++)
        {
            name.CopyTo(bytes, written);
            written += name.Length;
            bytes[written++] = (byte)(i % 10 == 9 ? '\n' : ' ');
        }

        tail.CopyTo(bytes, written);
        return bytes;
    }

    // What Kerf's reading of the wide shells may take. Measured on Windows (kerf-tools/work/ko25-probes, a process each):
    // the 4,000,000-name shell 2.3 s and 1,799 MB allocated, a peak heap of 709 MB (Swarf's own counter refused it before
    // Kerf read it, in 0.2 s and 126 MB); the 20,000,000-name one 0.8 s and 2,016 MB, peak 1,108 MB (0.4 s, 550 MB). Each
    // bound is that with room for a loaded machine.
    private const long WideMegabytes = 2_400;
    private static readonly TimeSpan WideTime = TimeSpan.FromSeconds(6);
    private const long NamesMegabytes = 2_600;
    private static readonly TimeSpan NamesTime = TimeSpan.FromSeconds(4);

    [Fact]
    public void A_solid_listing_one_face_millions_of_times_is_refused_and_Cancel_is_heard_as_it_is_counted()
    {
        // Within one solid too: its shell names one face 4,000,000 times (24 MB of BREP, 140 KB zipped), 56 million parts.
        // Its 4,000,000 names are within the document's 5,000,000, so Kerf reads it, counting each name and hearing Cancel
        // within an entry (from Kerf 0.10.0-offline.25, its decision 6203), and what it holds is refused once read, before
        // Swarf walks it.
        var wide = Holding(Repeated(Brep(Box(1, 1, 1)), "Sh", 4_000_000));
        Assert.True(wide.Length < 200_000, $"{wide.Length} bytes");
        Assert.Contains("faces, edges and other parts (each counted every place it is used), more than the 5,000,000",
            RefusedBounded(wide, WideMegabytes, WideTime).Said, StringComparison.Ordinal);

        // What its table names is bounded by Kerf as it reads it, within what is left of the document's budget (Kerf's
        // BrepBudget.SubShapes, the parts' bound), as Kerf builds each name whether the root uses it or not: a shell naming
        // one face 20,000,000 times (683 KB zipped) held 4 GB in Kerf's reading. Here with the tests' smaller bound: 200,000
        // names, past 100,000, refused by Kerf at the 100,001st, said by the budget Kerf names, never by Kerf's words.
        var named = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(Holding(Repeated(Brep(Box(1, 1, 1)), "Sh", 200_000)), "n.FCStd", Token,
            new FreeCadDocument.FreeCadLimits { MaxShapeParts = 100_000 }));
        Assert.Equal("swarf.import-too-large", named.Code);
        Assert.Equal("The shape of \"Array\" (C) in n.FCStd names more sub-shapes in its table of shapes than the 100,000 Swarf reads in a FreeCAD document (each a face, edge or other part), so it isn't read.", named.Said);
        Assert.Matches(@"^Kerf: exchange\.limit-exceeded \(count 100001, limit 100000\)$", named.Detail);
        // With shapes read before it, what is left of the names: the box before it named 61 (its parts are 86).
        var second = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(
            Fcstd([new Fc("A", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("C", "Part::Compound") { Label = "Array", ShapeBytes = Repeated(Brep(Box(1, 1, 1)), "Sh", 99_980) }], gui: false),
            "s.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxShapeParts = 100_000 }));
        Assert.Contains("than the 99,939 left of the 100,000 Swarf reads in a FreeCAD document (the shapes before it named the rest)", second.Said, StringComparison.Ordinal);

        // Kerf reads the table as a stream of words, whatever its line breaks (review 8, M1), and counts every name as it reads
        // it: INTERNAL and EXTERNAL, which OCCT writes, and the names on the flags' own line, each refused as Kerf counts
        // them. A name whose orientation OCCT never writes (x, I) Kerf refuses as malformed (its decision 6206), at the first:
        // the shape is said unreadable, with Kerf's code.
        foreach (var (orientation, sameLine) in new[] { ('i', false), ('e', false), ('-', true), ('i', true) })
        {
            var spelt = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(Holding(Named(Brep(Box(1, 1, 1)), 200_000, orientation, sameLine)), "n.FCStd", Token,
                new FreeCadDocument.FreeCadLimits { MaxShapeParts = 100_000 }));
            Assert.StartsWith("The shape of \"Array\" (C) in n.FCStd names more sub-shapes", spelt.Said, StringComparison.Ordinal);
        }

        foreach (var orientation in new[] { 'x', 'I' })
        {
            var refusedByKerf = FreeCadDocument.OpenFreeCad(
                Fcstd([new Fc("A", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("C", "Part::Compound") { Label = "Array", ShapeBytes = Named(Brep(Box(1, 1, 1)), 200_000, orientation, sameLine: false) }], gui: false),
                "n.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxShapeParts = 100_000 });
            Assert.Single(refusedByKerf.Bodies);
            Assert.Equal("Kerf: exchange.malformed", Assert.Single(refusedByKerf.Notes, n => n.Code == "swarf.import-freecad-shape-unreadable").Detail);
        }

        // Review 8's 683 KB: 20,000,000 names spelt "i", which held 4 GB in Kerf's reading: refused by Kerf at the document's
        // 5,000,001st name (what is allocated is the 117 MB of BREP decompressed, Kerf's decoding of it, and the names built).
        var internalNames = Holding(Named(Brep(Box(1, 1, 1)), 20_000_000, 'i', sameLine: false));
        Assert.True(internalNames.Length < 800_000, $"{internalNames.Length} bytes");
        Assert.StartsWith("The shape of \"Array\" (C) in b.FCStd names more sub-shapes in its table of shapes than the 5,000,000", RefusedBounded(internalNames, NamesMegabytes, NamesTime).Said, StringComparison.Ordinal);

        // Each wire naming one edge 2,000 times, in a shell naming one face 1,000 times: six million edges and vertices.
        Assert.Equal("swarf.import-too-large", RefusedBounded(Holding(Repeated(Repeated(Brep(Box(1, 1, 1)), "Wi", 2_000), "Sh", 1_000)), 64, TimeSpan.FromSeconds(1)).Code);

        // The bounds are the document's, over every shape read: five shapes of 8,611 parts (100 solids) each come in, and a
        // sixth is past them. The tests' bounds are smaller; the rule is the same.
        var limits = new FreeCadDocument.FreeCadLimits { MaxShapeParts = 50_000 };
        var shape = Brep(Shared(10, 10));
        var five = Fcstd([.. Enumerable.Range(0, 5).Select(i => new Fc($"C{i}", "Part::Compound") { ShapeBytes = shape })], gui: false);
        Assert.Equal(500, FreeCadDocument.OpenFreeCad(five, "five.FCStd", Token, limits with { MaxSolids = 500 }).Bodies.Count);
        var six = Fcstd([.. Enumerable.Range(0, 6).Select(i => new Fc($"C{i}", "Part::Compound") { ShapeBytes = shape })], gui: false);
        var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(six, "six.FCStd", Token, limits));
        Assert.Equal("six.FCStd's shapes hold at least 51,666 faces, edges and other parts (each counted every place it is used), more than the 50,000 Swarf reads in a FreeCAD document (counted as far as \"C5\").", refused.Said);
        Assert.Contains("at least 600 solids, more than the 500", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(six, "six.FCStd", Token, new FreeCadDocument.FreeCadLimits { MaxSolids = 500 })).Said, StringComparison.Ordinal);
    }

    [Fact]
    public void One_stored_shape_named_by_many_objects_is_read_once_and_the_others_said()
    {
        // Review 4, M1 (b) (probes 232a and b): FreeCAD gives each object its own file. A 192 KB document whose 19,000 shown
        // objects named one box took 15.7 s and 9.6 GB; a 93 KB one whose 2,000 named a compound of 200 boxes, 8.4 minutes.
        // The first object naming each file is read; the others are said, and left out.
        static byte[] Naming(int objects, byte[] shape) =>
            Zip([("Document.xml", Encoding.UTF8.GetBytes(Document([.. Enumerable.Range(0, objects).Select(i => new Fc($"B{i}", "Part::Box") { ShapeFile = "S.brp" })]))), ("S.brp", shape)]);

        var boxes = ReadBounded(Naming(19_000, Brep(Box(1, 1, 1))), 600, TimeSpan.FromSeconds(4));
        Assert.Single(boxes.Bodies);
        var same = Assert.Single(boxes.Notes, n => n.Code == "swarf.import-freecad-same-shape");
        Assert.StartsWith("\"B1\" (S.brp, as \"B0\"), \"B2\" (S.brp, as \"B0\")", same.Words, StringComparison.Ordinal);
        Assert.Contains("and 18989 more in b.FCStd name stored shapes other objects name, which FreeCAD never writes", same.Words, StringComparison.Ordinal);
        Assert.Equal(200, ReadBounded(Naming(2_000, Brep(Compound.Create(Enumerable.Range(0, 200).Select(i => Box(1, 1, 1, i * 2))))), 400, TimeSpan.FromSeconds(4)).Bodies.Count);
    }

    [Fact]
    public void A_BREP_Kerf_refuses_is_said_unreadable_with_Kerfs_code_never_its_words()
    {
        // What Kerf can't read is said with Kerf's code and figures as the detail (D17), the rest coming in. Its table of
        // placements damaged (a matrix of no numbers), which Kerf reads and Swarf leaves to it:
        var box = Encoding.Latin1.GetString(Brep(Box(1, 1, 1))).Replace("\r\n", "\n", StringComparison.Ordinal);
        var damaged = Encoding.Latin1.GetBytes(box.Replace("Locations 0\n", "Locations 1\n1\n", StringComparison.Ordinal));
        var read = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Good", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Cut", "Part::Box") { ShapeBytes = damaged }]), "t.FCStd", Token);
        Assert.Single(read.Bodies);
        var unreadable = Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-shape-unreadable");
        Assert.Contains("\"Cut\"", unreadable.Words, StringComparison.Ordinal);
        Assert.StartsWith("Kerf: exchange.", unreadable.Detail, StringComparison.Ordinal);

        // Its table of shapes cut short: Kerf can't follow it, and refuses it as malformed (Swarf no longer reads the table
        // itself, from Kerf 0.10.0-offline.25): said unreadable, with Kerf's code.
        var cut = Encoding.Latin1.GetBytes(box[..box.IndexOf("TShapes", StringComparison.Ordinal)] + "TShapes 40\nSo\n");
        var short_ = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Good", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Cut", "Part::Box") { ShapeBytes = cut }]), "c.FCStd", Token);
        Assert.Single(short_.Bodies);
        Assert.StartsWith("Kerf: exchange.", Assert.Single(short_.Notes, n => n.Code == "swarf.import-freecad-shape-unreadable").Detail, StringComparison.Ordinal);

        // No table of shapes at all: Kerf makes no shape and says what its reader said (its decision 6204), never on the
        // console; said unreadable, with Kerf's code.
        var none = Encoding.Latin1.GetBytes(box[..box.IndexOf("TShapes", StringComparison.Ordinal)]);
        var empty = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Good", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("None", "Part::Box") { ShapeBytes = none }]), "c.FCStd", Token);
        Assert.Single(empty.Bodies);
        Assert.StartsWith("Kerf: exchange.", Assert.Single(empty.Notes, n => n.Code == "swarf.import-freecad-shape-unreadable").Detail, StringComparison.Ordinal);

        // Words after the root's reference, a second table's among them, which OCCT never writes: Kerf reads the shape
        // before them, as OCCT does (Swarf's own counter refused it; review 9, N3).
        var two = FreeCadDocument.OpenFreeCad(Fcstd([new Fc("Good", "Part::Box") { Shape = Box(1, 1, 1) }, new Fc("Two", "Part::Box") { ShapeBytes = Encoding.Latin1.GetBytes(box + "\nTShapes 0\n") }]), "t.FCStd", Token);
        Assert.Equal(2, two.Bodies.Count);
    }

    [Fact]
    public void A_binary_shape_of_distinct_boxes_reads_up_to_the_parts_bound_its_names_counted_by_Kerf()
    {
        // Review 8, S1: a bound of the binary table's bytes over nine took each name's geometry for names, about three times
        // the parts, and refused real binary shapes from about 1.6 million parts. Kerf counts the names entry by entry as it
        // reads them (from Kerf 0.10.0-offline.25), and a distinct box names 61 for its 86 parts, so distinct boxes, each its
        // own geometry, read up to the parts' bound in binary as in text (20,000 of them, 1.72 million parts, read so; the
        // full run keeps them out for the memory they take beside the other classes). With the tests' smaller bound: 580
        // boxes, 49,881 parts, within 50,000, read; 582, 50,053 parts, refused by the parts once read.
        var limits = new FreeCadDocument.FreeCadLimits { MaxShapeParts = 50_000 };
        byte[] Boxes(int n)
        {
            var binary = Brep(Compound.Create(Enumerable.Range(0, n).Select(i => Box(1, 1, 1, 2 * i))), binary: true);
            return Fcstd([new Fc("C", "Part::Compound") { Label = "Boxes", ShapeBytes = binary, ShapeFile = "PartShapeC.bin" }], gui: false, more: [("PartShapeC.bin", binary)]);
        }

        Assert.Equal(580, FreeCadDocument.OpenFreeCad(Boxes(580), "b.FCStd", Token, limits).Bodies.Count);
        Assert.Contains("at least 50,053 faces, edges and other parts", Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(Boxes(582), "b.FCStd", Token, limits)).Said, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_long_names_alike_to_any_hash_stay_two_and_one_name_defined_twice_is_refused()
    {
        // Review 4, S1 (probes 201a and b): two names whose 64-bit FNV-1a hashes were equal, found in seconds, were one object,
        // silently. Long names are now kept by a dictionary of the whole texts, exactly.
        var a = new string('A', 200) + "\u58D4\u7D85\u8CFE\u9E19\u4E00";
        var b = new string('A', 200) + "\u7368\u88B6\u78B1\u8FF0\u18B5";
        var two = FreeCadDocument.OpenFreeCad(Fcstd([new Fc(a, "Part::Box") { Label = "Left", Shape = Box(1, 1, 1) }, new Fc(b, "Part::Box") { Label = "Right", Shape = Box(1, 1, 1, 5) }]), "h.FCStd", Token);
        Assert.Equal(["Left", "Right"], two.Bodies.Select(x => x.Name));
        var cut = FreeCadDocument.OpenFreeCad(Fcstd([new Fc(a, "Part::Box") { Shape = Box(1, 1, 1), Shown = false }, new Fc("Cut", "Part::Cut") { Shape = Box(1, 1, 1), Extra = Link("Base", b) }]), "h.FCStd", Token);
        Assert.Contains("\"Cut\" (naming \"" + new string('A', 200) + "…\", which the document doesn't hold)", Assert.Single(cut.Notes, n => n.Code == "swarf.import-freecad-missing-dependency").Words, StringComparison.Ordinal);

        // Probe 202: two objects of one name, which FreeCAD never writes, merged into one silently. Refused, in each list.
        var objects = new List<Fc> { new("Box", "Part::Box") { Label = "Left", Shape = Box(1, 1, 1) } };
        var twice = Document([.. objects, new Fc("Box", "Part::Box") { Label = "Right" }]);
        foreach (var (document, gui, where) in new[]
                 {
                     (twice, Gui(objects), "Document.xml's list of objects"),
                     (Document(objects).Replace("</ObjectData>", "<Object name=\"Box\"><Properties Count=\"0\"></Properties></Object></ObjectData>", StringComparison.Ordinal), Gui(objects), "Document.xml's properties of objects"),
                     (Document(objects), Gui(objects).Replace("</ViewProviderData>", "<ViewProvider name=\"Box\"><Properties Count=\"0\"></Properties></ViewProvider></ViewProviderData>", StringComparison.Ordinal), "GuiDocument.xml"),
                 })
        {
            var refused = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(Zip([("Document.xml", Encoding.UTF8.GetBytes(document)), ("GuiDocument.xml", Encoding.UTF8.GetBytes(gui)), ("PartShapeBox.brp", Brep(Box(1, 1, 1)))]), "d.FCStd", Token));
            Assert.Equal("swarf.import-freecad-unreadable", refused.Code);
            Assert.Equal($"d.FCStd holds two objects named \"Box\" in its {where}, which FreeCAD never writes, so which is meant can't be told.", refused.Said);
        }
    }

    [Fact]
    public async Task A_Python_feature_of_another_class_holding_by_a_hidden_Group_still_warns()
    {
        // Review 4, S2 (probe 260a): the Draft Layer's structural form (a hidden-scope Group, no class written) silenced any
        // Python feature so holding. Where a Proxy class is written, it decides.
        var value = await Part(Fcstd(
        [
            new Fc("Ctl", "App::FeaturePython") { Touched = true,
                Extra = "<Property name=\"Group\" type=\"App::PropertyLinkListHidden\"><LinkList count=\"1\"><Link value=\"Box\"/></LinkList></Property>\n" +
                        "<Property name=\"Proxy\" type=\"App::PropertyPythonObject\"><Python value=\"e30=\" encoded=\"yes\" module=\"mywb.controller\" class=\"Controller\"/></Property>\n" },
            new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) },
        ]));
        Assert.Contains("\"Ctl\", changed and not recomputed", Warned(value, "swarf.import-freecad-stale-elsewhere").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_expression_of_millions_of_one_word_keeps_it_once_and_stops_when_asked()
    {
        // Review 4, N1 (probes 240a and b): 25 million copies of "a" in one 50 MB expression were 25 million strings (1.9 GB)
        // and Cancel waited 0.67 s. Each word is kept once for its object, and Cancel is heard every 64K characters.
        var expression = string.Concat(Enumerable.Repeat("a+", 25_000_000)) + "a";
        var bytes = Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1), Extra = Expression("Length", expression) }, new Fc("a", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Touched = true }], gui: false);
        var read = ReadBounded(bytes, 1_200, TimeSpan.FromSeconds(5));
        Assert.Contains("\"Box\", through \"a\"", Assert.Single(read.Notes, n => n.Code == "swarf.import-freecad-not-recomputed").Words, StringComparison.Ordinal);
    }

    [Fact]
    public void No_body_is_numbered_into_another_objects_label_and_a_number_isnt_said_as_a_change()
    {
        // Review 4, N3 (probe 280): "Plate" numbered in turn became "Plate 2", which another object is labelled. Every
        // object's own name is kept from the numbers first. And a label changed by the rule for names is said without the
        // number added after it.
        var read = FreeCadDocument.OpenFreeCad(Fcstd(
        [
            new Fc("A", "Part::Box") { Label = "Plate", Shape = Box(1, 1, 1) },
            new Fc("B", "Part::Compound") { Label = "Plate 2", Shape = Compound.Create([Box(1, 1, 1, 5), Box(1, 1, 1, 10)]) },
            new Fc("C", "Part::Box") { Label = "Plate", Shape = Box(1, 1, 1, 15) },
            new Fc("D", "Part::Compound") { Label = "Plate", Shape = Compound.Create([Box(1, 1, 1, 20), Box(1, 1, 1, 25)]) },
            new Fc("E", "Part::Box") { Label = "Plate 3", Shape = Box(1, 1, 1, 30) },
            new Fc("F", "Part::Box") { Label = "Plate\u2028", Shape = Box(1, 1, 1, 35) },
        ]), "n.FCStd", Token);
        Assert.Equal(["Plate 1", "Plate 2 1", "Plate 2 2", "Plate 4", "Plate 5", "Plate 6", "Plate 3", "Plate 7"], read.Bodies.Select(b => b.Name));
        Assert.EndsWith("so it was changed: \"Plate \" is \"Plate\" (a control character or a line's end made a space).", Assert.Single(read.Notes, n => n.Code == "swarf.import-name-changed").Words, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_datum_or_sketch_left_shown_in_a_Body_is_said_as_not_a_solid()
    {
        // Review 4, N4 (probe 270f): a kind that is never a solid isn't a step of the Body's solid: said as what it is.
        var value = await Part(Fcstd(
        [
            new Fc("Body", "PartDesign::Body") { Label = "Plate", Shape = Box(10, 10, 10), Group = ["DatumPlane", "Sketch", "Pad"], Extra = Link("Tip", "Pad") },
            new Fc("DatumPlane", "PartDesign::Plane") { Shape = Box(1, 1, 1) },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = Box(1, 1, 1) },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(10, 10, 10) },
        ]));
        Assert.Equal("\"DatumPlane\" in \"Plate\" (Body), \"Sketch\" in \"Plate\" (Body) in part.FCStd aren't solids (a sketch, a surface or a wire), so they are left out: Swarf imports solids.",
            Warned(value, "swarf.import-freecad-not-solid").Message);
        Assert.DoesNotContain(value.Warnings, w => w.Code == "swarf.import-freecad-not-tip");
    }

    // ----- The exported C#

    [Fact]
    public async Task A_graph_importing_a_FreeCAD_document_exports_C_sharp_that_reads_it_the_same_way()
    {
        var bytes = Fcstd(
        [
            new Fc("Box", "Part::Box") { Label = "Base\u2028plate", Shape = Box(10, 10, 10), Extra = Link("Base", "Tool") },
            new Fc("Tool", "Part::Box") { Shape = Box(1, 1, 1), Shown = false, Touched = true, Extra = XLinkSubList("Support", "frame.FCStd", "Body") },
            new Fc("Spare", "Part::Box") { Shape = Box(1, 1, 1, at: 50), Shown = false },
            new Fc("Part", "App::Part") { Group = ["Pin"], Placement = [0, 0, 20, 0, 0, 0, 1] },
            new Fc("Pin", "Part::Cylinder") { Shape = global::Kerf.Construction.Primitives.Cylinder(1, 2).Value.Shape },
            // Review 4: a second object naming the pin's stored shape, left out and said.
            new Fc("Copy", "Part::Feature") { ShapeFile = "PartShapePin.brp" },
            // Review 3: a Body with a feature left shown that isn't its Tip, and a label it shares with the pin.
            new Fc("Body", "PartDesign::Body") { Label = "Pin", Shape = Box(2, 2, 2, at: -10), Group = ["Pad", "Pocket"], Extra = Link("Tip", "Pocket") },
            new Fc("Pad", "PartDesign::Pad") { Shape = Box(2, 2, 3, at: -10) },
            new Fc("Pocket", "PartDesign::Pocket") { Shape = Box(2, 2, 2, at: -10), Extra = Link("BaseFeature", "Pad") },
        ]);
        var node = Graphs.Node.Create(BuiltIn.ImportFreeCadId, 1, ("file", new Literal(ImportFiles.Embedded("part.FCStd", bytes))));
        var graph = Graph.Of(node);
        var code = CSharpExport.Export(graph);
        Assert.Contains("ImportedFreeCad(Convert.FromBase64String(", code, StringComparison.Ordinal);
        Assert.Contains("private static class FreeCadDocument", code, StringComparison.Ordinal);
        var assembly = ExportTests.Compile(code);
        var build = assembly.GetType("Model")!.GetMethod("Build")!;
        var built = (Part)build.Invoke(null, [.. build.GetParameters().Select(_ => Type.Missing)])!;
        var value = Assert.IsType<PartValue>((await new Evaluator { Caches = false }.Evaluate(graph, Token))[node.Id]);
        Assert.Equal(value.Part.Volume, ((Shape)built).Volume, 6);
        Assert.Equal(((Shape)value.Part).Bounds().Value.Maximum.Z, ((Shape)built).Bounds().Value.Maximum.Z, 6);
        // The program keeps what the node warns of, with the same code and words.
        var said = (System.Collections.IEnumerable)assembly.GetType("Model+Warned")!.GetProperty("Said")!.GetValue(null)!;
        var words = said.Cast<object>().Select(w => ((string)w.GetType().GetProperty("Code")!.GetValue(w)!, (string)w.GetType().GetProperty("Said")!.GetValue(w)!)).ToList();
        Assert.Equal(value.Warnings.Select(w => (w.Code, w.Message)), words);
        Assert.Contains(words, w => w.Item1 == "swarf.import-name-changed");
        Assert.Contains(words, w => w.Item1 == "swarf.import-freecad-not-recomputed");
        Assert.Contains(words, w => w.Item1 == "swarf.import-freecad-other-document" && w.Item2.Contains("through \"Tool\" (from frame.FCStd)", StringComparison.Ordinal));
        Assert.Contains(words, w => w.Item1 == "swarf.import-freecad-not-tip");
        Assert.Contains(words, w => w.Item1 == "swarf.import-freecad-same-shape");
        Assert.Equal(["Base plate", "Pin 1", "Pin 2"], value.BodyNames);
    }

    [Fact]
    public void A_refusal_in_the_exported_code_is_the_nodes()
    {
        var bytes = Fcstd([new Fc("Box", "Part::Box") { Shape = Box(1, 1, 1) }], head: "SchemaVersion=\"9\"");
        var node = Graphs.Node.Create(BuiltIn.ImportFreeCadId, 1, ("file", new Literal(ImportFiles.Embedded("new.FCStd", bytes))));
        var code = CSharpExport.Export(Graph.Of(node));
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(code)).InnerException!;
        Assert.Equal("Refused", thrown.GetType().Name);
        Assert.Equal("swarf.import-freecad-newer", thrown.GetType().GetProperty("Code")!.GetValue(thrown));

        // Review 4: a document past the bounds is refused by the program too, in the node's words, having read nothing.
        var shared = Holding(Deeper(Brep(Shared(10, 10, 10, 10)), 1));
        var said = Assert.Throws<Refused>(() => FreeCadDocument.OpenFreeCad(shared, "many.FCStd", Token)).Said;
        var program = CSharpExport.Export(Graph.Of(Graphs.Node.Create(BuiltIn.ImportFreeCadId, 1, ("file", new Literal(ImportFiles.Embedded("many.FCStd", shared))))));
        var refused = Assert.Throws<System.Reflection.TargetInvocationException>(() => ExportTests.Run(program)).InnerException!;
        Assert.Equal("swarf.import-too-large", refused.GetType().GetProperty("Code")!.GetValue(refused));
        Assert.Equal(said, refused.GetType().GetProperty("Said")!.GetValue(refused));
    }
}
