using System.Text;
using Kerf.Geometry;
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
public sealed class FreeCadImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Shape Box(double x, double y, double z, double at = 0) =>
        at == 0 ? Solid.MakeBox(x, y, z) : Solid.MakeBox(x, y, z).Moved(new Location(new Vector3D(at, 0, 0)));

    private static async Task<Value> Imported(byte[] bytes, string name = "part.FCStd") =>
        await ImportTests.Imported(BuiltIn.ImportFreeCadId, name, bytes);

    private static async Task<PartValue> Part(byte[] bytes) => Assert.IsType<PartValue>(await Imported(bytes));

    private static async Task<ErrorValue> Error(byte[] bytes) => Assert.IsType<ErrorValue>(await Imported(bytes));

    private static Notice Warned(PartValue value, string code) => Assert.Single(value.Warnings, w => w.Code == code);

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
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = Kerf.Topology.Wire.MakePolygon([new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0)], true), Shown = false },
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
            new Fc("Cylinder", "Part::Cylinder") { Label = "Pin", Shape = Solid.MakeCylinder(1, 2).Moved(new Location(new Vector3D(40, 0, 0))) },
        ]));
        Assert.Equal(["Base", "Arm", "Pin"], value.BodyNames);
        Assert.Equal(1000 + 1 + (Math.PI * 2), value.Part.Volume, 4);
    }

    [Fact]
    public async Task A_shape_of_several_solids_is_a_body_each_numbered_after_its_label()
    {
        var two = Compound.Make([Box(1, 1, 1), Box(1, 1, 1, at: 5)]);
        var value = await Part(Fcstd([new Fc("Compound", "Part::Compound") { Label = "Pair", Shape = two }]));
        Assert.Equal(["Pair 1", "Pair 2"], value.BodyNames);
    }

    [Fact]
    public async Task A_shapes_own_placement_is_in_its_BREP_and_is_kept()
    {
        var value = await Part(Fcstd([new Fc("Box", "Part::Box") { Shape = Box(10, 10, 10, at: 100), Placement = [100, 0, 0, 0, 0, 0, 1] }]));
        var bounds = ((Shape)value.Part).Bounds();
        Assert.Equal(100, bounds.Min.X, 6);
        Assert.Equal(110, bounds.Max.X, 6);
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
        var bounds = ((Shape)value.Part).Bounds();
        Assert.Equal(80, bounds.Min.X, 6);
        Assert.Equal(100, bounds.Max.X, 6);
        Assert.Equal(0, bounds.Min.Y, 6);
        Assert.Equal(10, bounds.Max.Y, 6);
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
        Assert.Contains("2 hidden shapes used by others", value.Imported, StringComparison.Ordinal);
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
            new Fc("Face", "Part::Plane") { Label = "Sheet", Shape = Kerf.Topology.Face.Make(Kerf.Topology.Wire.MakePolygon([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0)], true)) },
            new Fc("Sketch", "Sketcher::SketchObject") { Shape = Kerf.Topology.Wire.MakePolygon([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0)], true), Shown = false },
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
        Assert.Equal(50, ((Shape)value.Part).Bounds().Min.Z, 6);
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
            new Fc("Body", "PartDesign::Body") { Label = "Empty body", Shape = Compound.Make([]) },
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

    // ----- The exported C#

    [Fact]
    public async Task A_graph_importing_a_FreeCAD_document_exports_C_sharp_that_reads_it_the_same_way()
    {
        var bytes = Fcstd(
        [
            new Fc("Box", "Part::Box") { Label = "Base", Shape = Box(10, 10, 10) },
            new Fc("Spare", "Part::Box") { Shape = Box(1, 1, 1, at: 50), Shown = false },
            new Fc("Part", "App::Part") { Group = ["Pin"], Placement = [0, 0, 20, 0, 0, 0, 1] },
            new Fc("Pin", "Part::Cylinder") { Shape = Solid.MakeCylinder(1, 2) },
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
        Assert.Equal(((Shape)value.Part).Bounds().Max.Z, ((Shape)built).Bounds().Max.Z, 6);
        // The program keeps what the node warns of, with the same code and words.
        var said = (System.Collections.IEnumerable)assembly.GetType("Model+Warned")!.GetProperty("Said")!.GetValue(null)!;
        var words = said.Cast<object>().Select(w => ((string)w.GetType().GetProperty("Code")!.GetValue(w)!, (string)w.GetType().GetProperty("Said")!.GetValue(w)!)).ToList();
        Assert.Equal(value.Warnings.Select(w => (w.Code, w.Message)), words);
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
    }
}
