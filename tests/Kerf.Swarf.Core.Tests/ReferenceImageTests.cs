using System.Buffers.Binary;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A reference image (the roadmap's "a reference image scaled by two points"): its picture's size read from its header
/// alone and bounded before anything decodes it; scaled by two points and a distance, written as asked; and never part of
/// the model: not the graph's result, not exported, not in the C# beyond a comment naming its file.
/// </summary>
public sealed class ReferenceImageTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A PNG's signature and header claiming a size: all the header reader reads (nothing else is decoded here).</summary>
    internal static byte[] PngHeader(uint width, uint height)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), height);
        (bytes[24], bytes[25]) = (8, 6);
        return bytes;
    }

    /// <summary>A JPEG's start, an APP0 segment, and a frame header giving a size.</summary>
    internal static byte[] JpegHeader(ushort width, ushort height) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
        0xFF, 0xC0, 0x00, 0x11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
        0xFF, 0xD9,
    ];

    private static async Task<(Value Picture, Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)> Picture(byte[] bytes, string name = "photo.png", params (string Name, Argument Argument)[] more)
    {
        var node = Graphs.Node.Create(BuiltIn.ImportImageId, 1, [("file", new Literal(ImportFiles.Embedded(name, bytes))), .. more]);
        var graph = Graph.Of(node);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        return (results[node.Id], graph, results);
    }

    [Fact]
    public void A_pictures_size_is_read_from_its_header_and_a_huge_one_is_refused_before_it_is_decoded()
    {
        Assert.Equal(("png", 640, 480), PictureHeader.Read(PngHeader(640, 480), "a.png"));
        Assert.Equal(("jpeg", 4032, 3024), PictureHeader.Read(JpegHeader(4032, 3024), "a.jpg"));
        // 100,000 pixels a side claimed in 33 bytes: refused from the header, nothing decoded.
        Assert.Equal("swarf.import-too-large", Assert.Throws<ImportException>(() => PictureHeader.Read(PngHeader(100_000, 100_000), "huge.png")).Code);
        Assert.Equal("swarf.import-too-large", Assert.Throws<ImportException>(() => PictureHeader.Read(PngHeader(16_000, 16_000), "wide.png")).Code);
        Assert.Equal("swarf.import-too-large", Assert.Throws<ImportException>(() => PictureHeader.Read(JpegHeader(65_000, 2), "strip.jpg")).Code);
        Assert.Equal("swarf.import-image-unreadable", Assert.Throws<ImportException>(() => PictureHeader.Read(PngHeader(0, 10), "none.png")).Code);
        Assert.Equal("swarf.import-image-unreadable", Assert.Throws<ImportException>(() => PictureHeader.Read("GIF89a"u8.ToArray(), "a.png")).Code);
        // A JPEG whose segment says it runs past the end: the walk stops at the file's end, never past it.
        byte[] cut = [0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xF0, 1, 2];
        Assert.Equal("swarf.import-image-unreadable", Assert.Throws<ImportException>(() => PictureHeader.Read(cut, "cut.jpg")).Code);
    }

    [Fact]
    public async Task A_picture_not_yet_scaled_is_shown_at_a_stated_size_and_says_so()
    {
        var (value, _, _) = await Picture(PngHeader(200, 100));
        var picture = Assert.IsType<PictureValue>(value);
        Assert.False(picture.Scaled);
        Assert.Equal(BuiltIn.UnscaledWidth, picture.Width, 9);
        Assert.Equal(50, picture.Height, 9);
        Assert.Equal("swarf.image-unscaled", Assert.Single(picture.Warnings).Code);
        Assert.Contains("not yet scaled", picture.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_points_and_their_distance_scale_it_and_a_width_set_by_hand_does_too_quietly()
    {
        // 30 pixels apart said to be 15 mm: half a millimetre a pixel, so the 200 pixel picture is 100 mm wide.
        var (value, _, _) = await Picture(PngHeader(200, 100), "photo.png",
            ("scale", Choice(BuiltIn.ScaleByPoints)), ("from-x", Plain(10)), ("from-y", Plain(40)), ("to-x", Plain(28)), ("to-y", Plain(64)), ("distance", Mm(15)));
        var picture = Assert.IsType<PictureValue>(value);
        Assert.True(picture.Scaled);
        Assert.Equal(0.5, picture.MillimetresPerPixel, 12);
        Assert.Empty(picture.Warnings);

        var (byWidth, _, _) = await Picture(PngHeader(200, 100), "photo.png", ("scale", Choice(BuiltIn.ScaleByWidth)), ("width", Mm(80)));
        Assert.Equal(40, Assert.IsType<PictureValue>(byWidth).Height, 9);
        Assert.Empty(byWidth.Warnings);
    }

    [Fact]
    public async Task Two_points_with_no_distance_typed_are_not_a_scale_and_the_file_holds_them_so()
    {
        var (value, graph, _) = await Picture(PngHeader(200, 100), "photo.png",
            ("scale", Choice(BuiltIn.ScaleByPoints)), ("from-x", Plain(10)), ("from-y", Plain(40)), ("to-x", Plain(28)), ("to-y", Plain(64)));
        var picture = Assert.IsType<PictureValue>(value);
        Assert.False(picture.Scaled);
        Assert.Equal(BuiltIn.UnscaledWidth, picture.Width, 9);
        Assert.Contains("the true distance between them is wanted", Assert.Single(picture.Warnings, w => w.Code == "swarf.image-unscaled").Message, StringComparison.Ordinal);
        // Written and read back, the points are there and the distance isn't.
        var again = Files.GraphFile.Read(Files.GraphFile.Write(graph));
        Assert.False(again.Nodes[0].Arguments.ContainsKey("distance"));
        Assert.True(again.Nodes[0].Arguments.ContainsKey("to-x"));
        Assert.Equal(Files.GraphFile.Write(graph), Files.GraphFile.Write(again));
    }

    [Fact]
    public async Task Points_off_the_picture_or_on_one_another_are_refused_with_a_code()
    {
        var (outside, _, _) = await Picture(PngHeader(200, 100), "photo.png", ("scale", Choice(BuiltIn.ScaleByPoints)), ("to-x", Plain(500)));
        Assert.Equal("swarf.image-point-outside", Assert.IsType<ErrorValue>(outside).Code);
        var (same, _, _) = await Picture(PngHeader(200, 100), "photo.png", ("scale", Choice(BuiltIn.ScaleByPoints)), ("to-x", Plain(0.5)));
        Assert.Equal("swarf.image-points-same", Assert.IsType<ErrorValue>(same).Code);
    }

    [Fact]
    public void A_point_of_the_picture_and_its_place_in_the_model_are_each_others_on_any_plane_turned_and_moved()
    {
        var plane = Frame3D.At(new Kerf.Geometry.Point3D(5, 6, 7), new Kerf.Geometry.Vector3D(0, 1, 0), new Kerf.Geometry.Vector3D(1, 0, 0));
        var picture = new PictureValue("p.png", ReadOnlyMemory<byte>.Empty, "sha256:x", 200, 100, plane) { Centre = (3, -4), Turn = 30, MillimetresPerPixel = 0.25 };
        foreach (var (x, y) in new[] { (0.0, 0.0), (200.0, 100.0), (37.5, 81.25) })
        {
            var at = picture.At(x, y);
            var back = picture.PixelAt(at);
            Assert.Equal(x, back.X, 9);
            Assert.Equal(y, back.Y, 9);
        }

        // Its middle is where its centre says, on its plane.
        var middle = picture.At(100, 50);
        var expected = plane.Origin + (3 * new Kerf.Geometry.Vector3D(plane.XDirection.X, plane.XDirection.Y, plane.XDirection.Z)) - (4 * new Kerf.Geometry.Vector3D(plane.YDirection.X, plane.YDirection.Y, plane.YDirection.Z));
        Assert.Equal(expected.X, middle.X, 9);
        Assert.Equal(expected.Y, middle.Y, 9);
        Assert.Equal(expected.Z, middle.Z, 9);
    }

    [Fact]
    public async Task A_picture_is_never_the_models_result_nor_exported_and_its_code_is_a_comment_naming_its_file()
    {
        var box = Graphs.Node.Create("part.box", 1, []).WithName("plate");
        var picture = Graphs.Node.Create(BuiltIn.ImportImageId, 1, [("file", new Literal(ImportFiles.Embedded("bracket photo.png", PngHeader(64, 32))))]);
        var graph = Graph.Of(box, picture);
        var results = await new Evaluator().Evaluate(graph, Token);
        Assert.IsType<PictureValue>(results[picture.Id]);

        // The graph's result steps over the picture brought in last: the plate is what is exported.
        Assert.True(ShapeExport.SteppedOver(picture, results[picture.Id]));
        var stl = ShapeExport.Write(graph, results, ShapeFormat.Stl, Token);
        Assert.Equal(box.Id, stl.Node);
        Assert.StartsWith("The graph's result, node 1", ShapeExport.What(graph, box.Id, results), StringComparison.Ordinal);
        // Asked to export the picture itself, the export refuses, in its words: it is no solid.
        Assert.Equal("swarf.export-not-a-solid", Assert.Throws<ShapeExportException>(() => ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, picture.Id, Token)).Code);

        var code = CSharpExport.Export(graph);
        Assert.Contains("// A reference image: a picture to draw over in Swarf, bracket photo.png, never part of the model.", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Convert.FromBase64String", code, StringComparison.Ordinal); // its bytes aren't written into the program
        Assert.Null(BuiltIn.FilesNamed(graph));
    }
}
