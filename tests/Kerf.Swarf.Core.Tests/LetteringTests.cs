using System.Buffers.Binary;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Text along a path, and in a font from a file (docs/kerf-features.md, step 5): where the letters go and which way up, what
/// doesn't fit refused, bad and several fonts said, the export run and compared.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(5, "Text along paths, each made, exported and compared: a few seconds a case, over a minute in all on a busy machine (22 December 2026).")]
public sealed class LetteringTests
{
    private static async Task<Value> Last(params Node[] nodes) =>
        (await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken))[nodes[^1].Id];

    private static async Task<SketchValue> Made(params Node[] nodes)
    {
        var last = await Last(nodes);
        var made = last as SketchValue ?? throw new Xunit.Sdk.XunitException($"Not a sketch: {last}");
        var exported = Assert.IsAssignableFrom<Sketch>(ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        Assert.Equal(made.Sketch.Area, exported.Area, 9);
        var (a, b) = (made.Sketch.Bounds().Value, exported.Bounds().Value);
        Assert.True(a.Minimum.DistanceTo(b.Minimum) < 1e-9 && a.Maximum.DistanceTo(b.Maximum) < 1e-9);
        return made;
    }

    private static async Task<ErrorValue> Refuses(string code, params Node[] nodes)
    {
        var last = await Last(nodes);
        var error = last as ErrorValue ?? throw new Xunit.Sdk.XunitException($"Not refused: {last}");
        Assert.True(error.Code == code, $"{error.Code}: {error.Message}");
        Assert.False(string.IsNullOrEmpty(error.Try));
        Assert.ThrowsAny<Exception>(() => ExportTests.Run(CSharpExport.Export(Linked(nodes))));
        return error;
    }

    private static Node Words(string text, double size, params (string, Argument)[] arguments) =>
        Node("sketch.text", [("text", new Literal(new TextValue(text))), ("size", Mm(size)), .. arguments]);

    private static Node Along(Node path, string text, double size, string across = "centre", string sits = "on", double shift = 0, bool reverse = false) =>
        Words(text, size, ("lies", Choice("path")), ("path", Ref(path)), ("across", Choice(across)), ("sits", Choice(sits)), ("shift", Mm(shift)),
              ("reverse", new Literal(new BooleanValue(reverse))));

    private static (double Left, double Right, double Bottom, double Top) Box(SketchValue v) =>
        v.Sketch.Bounds().Value is var b ? (b.Minimum.X, b.Maximum.X, b.Minimum.Y, b.Maximum.Y) : default;

    // ----- Along a path

    [Fact]
    public async Task Along_a_straight_line_the_letters_are_as_on_a_plane()
    {
        var line = Sketch("line a (0, 5) (60, 5)\nfix a");
        var flat = await Made(Words("HIH", 10));
        var (left, right, _, _) = Box(flat);
        var wide = right - left;
        foreach (var (across, from) in new[] { ("left", 0.0), ("centre", 30 - (wide / 2)), ("right", 60 - wide) })
        {
            var made = await Made(line, Along(line, "HIH", 10, across));
            var box = Box(made);
            Assert.Equal(from, box.Left, 6);
            Assert.Equal(from + wide, box.Right, 6);
            Assert.Equal(5, box.Bottom, 6); // a capital stands on the line
            Assert.Equal(flat.Sketch.Area, made.Sketch.Area, 6);
            Assert.NotNull(made.Frame);
            Assert.Empty(made.Warnings);
        }

        Assert.Equal(12, Box(await Made(line, Along(line, "HIH", 10, "left", shift: 12))).Left, 6);
        // Under: below the line. Astride: both sides. The other way: turned over, so its letters stand below the line, from the far end.
        Assert.True(Box(await Made(line, Along(line, "HIH", 10, sits: "under"))).Top < 5);
        var astride = Box(await Made(line, Along(line, "HIH", 10, sits: "astride")));
        Assert.True(astride.Bottom < 5 && astride.Top > 5);
        var back = Box(await Made(line, Along(line, "HIH", 10, "left", reverse: true)));
        Assert.Equal((5.0, 60.0), (Math.Round(back.Top, 6), Math.Round(back.Right, 6)));
    }

    [Fact]
    public async Task Round_a_circle_the_text_is_outside_at_the_top_and_inside_at_the_bottom_the_other_way()
    {
        var circle = Disc(20);
        var top = await Made(circle, Along(circle, "HIH", 6));
        var (left, right, bottom, high) = Box(top);
        Assert.Equal(0, (left + right) / 2, 3);
        Assert.True(bottom > 17 && high > 24, $"{bottom} to {high}");
        Assert.All(top.Sketch.Vertices(), v => Assert.True(Math.Sqrt((v.Point.X * v.Point.X) + (v.Point.Y * v.Point.Y)) > 19.99));

        var under = await Made(circle, Along(circle, "HIH", 6, reverse: true));
        (left, right, bottom, high) = Box(under);
        Assert.Equal(0, (left + right) / 2, 3);
        // Each letter stands on the circle at its middle, so its feet's corners are a hair past it.
        Assert.True(high < -14 && bottom > -20.1, $"{bottom} to {high}");
    }

    // How far apart the parts of what is written are, each from the next.
    private static List<double> Apart(Sketch sketch)
    {
        var middles = sketch.Faces().Select(f => f.Center()).ToList();
        return [.. middles.Zip(middles.Skip(1)).Select(p => p.First.DistanceTo(p.Second))];
    }

    [Theory]
    [InlineData("%")]
    [InlineData("\"")]
    [InlineData("i")]
    [InlineData("j")]
    [InlineData("ö")]
    [InlineData("\u201c")] // a curly quotation mark
    [InlineData("É")]
    [InlineData("e\u0301")] // an e and an accent typed after it
    [InlineData("Å")]
    [InlineData("\ufb01")] // the fi ligature
    [InlineData("=")]
    [InlineData("…")]
    public async Task A_characters_parts_keep_together_round_a_path(string character)
    {
        var flat = await Made(Words(character, 10));
        Assert.True(flat.Sketch.Faces().Count > 1 || character is "É" or "Å" or "\ufb01", $"{character} is one piece");
        var circle = Disc(10);
        foreach (var reverse in new[] { false, true })
        {
            foreach (var sits in new[] { "on", "astride", "under" })
            {
                var round = await Made(circle, Along(circle, character, 10, sits: sits, reverse: reverse));
                Assert.Equal(flat.Sketch.Faces().Count, round.Sketch.Faces().Count);
                Assert.Equal(flat.Sketch.Area, round.Sketch.Area, 6);
                Assert.All(Apart(flat.Sketch).Zip(Apart(round.Sketch)), p => Assert.Equal(p.First, p.Second, 6));
            }
        }
    }

    [Fact]
    public async Task Among_other_letters_each_ones_parts_are_its_own_and_spaces_are_kept()
    {
        // The parts of "i%j" are the i's two, the %'s three and the j's two, whatever is beside them.
        var line = Disc(20);
        var made = Apart((await Made(line, Along(line, "Hi % j", 6))).Sketch);
        var (i, percent, j) = (Apart((await Made(Words("i", 6))).Sketch), Apart((await Made(Words("%", 6))).Sketch), Apart((await Made(Words("j", 6))).Sketch));
        Assert.Equal(7, made.Count); // H, i two, % three, j two: eight faces
        Assert.Equal(i[0], made[1], 6);
        Assert.Equal(percent[0], made[3], 6);
        Assert.Equal(percent[1], made[4], 6);
        Assert.Equal(j[0], made[6], 6);
        // The gap a space leaves, along the line as on a plane.
        var straight = Sketch("line a (0, 0) (60, 0)\nfix a");
        Assert.All(Apart((await Made(Words("a  b", 6))).Sketch).Zip(Apart((await Made(straight, Along(straight, "a  b", 6))).Sketch)), p => Assert.Equal(p.First, p.Second, 6));
    }

    [Fact]
    public async Task Letters_read_from_right_to_left_are_said_to_be_set_the_other_way()
    {
        var circle = Disc(20);
        const string shalom = "\u05e9\u05dc\u05d5\u05dd";
        foreach (var made in new[] { await Made(Words(shalom, 6)), await Made(circle, Along(circle, shalom, 6)) })
        {
            Assert.Equal(Lettering.RightToLeft, Assert.Single(made.Warnings).Code);
            // Typed the other way it is said again, as nothing tells which was meant: so it states what is done, never that it reads wrong.
            Assert.DoesNotContain("backwards", made.Warnings[0].Message, StringComparison.Ordinal);
            Assert.StartsWith("Check that it reads as you meant", made.Warnings[0].Try, StringComparison.Ordinal);
        }

        // One such letter reads the same either way, alone or with others about it, and so does each of two apart.
        foreach (var once in new[] { "\u05e9", "a\u05e9b", "\u05e9a\u05dc" })
        {
            Assert.Empty((await Made(Words(once, 6))).Warnings);
        }

        Assert.Empty((await Made(Words("Swarf", 6))).Warnings);
        // Kerf's own font hasn't Arabic's letters, and says so.
        Assert.Equal("font.missing-glyph", Assert.IsType<ErrorValue>(await Last(Words("\u0645\u0631", 6))).Code);
    }

    [Fact]
    public async Task On_a_plane_of_its_own_the_text_is_on_its_paths()
    {
        var line = Sketch("arc a (0, 0) (30, 0) (0, 30)\nfix a").WithArgument("plane", PlaneOf("XZ", 7));
        var made = await Made(line, Along(line, "Swarf", 6));
        Assert.All(made.Sketch.Vertices(), v => Assert.Equal(-7, v.Point.Y, 9));
        var solid = Node("op.extrude", ("profile", Up), ("distance", Mm(2)), ("result", Choice("new")));
        Assert.Equal(made.Sketch.Area * 2, Assert.IsType<PartValue>(await Last(line, Along(line, "Swarf", 6), solid)).Part.Volume, 4);
    }

    [Fact]
    public async Task Text_that_doesnt_fit_its_path_is_refused_with_by_how_much()
    {
        var line = Sketch("line a (0, 0) (20, 0)\nfix a");
        Assert.Contains("only 20 mm", (await Refuses(Lettering.TooLong, line, Along(line, "Swarf and more", 10))).Message, StringComparison.Ordinal);
        Assert.Contains("past the end", (await Refuses(Lettering.TooLong, line, Along(line, "HI", 10, "right", shift: 3))).Message, StringComparison.Ordinal);
        Assert.Contains("3 mm past the start", (await Refuses(Lettering.TooLong, line, Along(line, "HI", 10, "left", shift: -3))).Message, StringComparison.Ordinal);
        var small = Disc(3);
        await Refuses(Lettering.TooLong, small, Along(small, "Swarf and more", 10));
        // Round a closed path a shift goes on round, any distance.
        var circle = Disc(20);
        var once = await Made(circle, Along(circle, "HIH", 6));
        Assert.Equal(Box(once).Top, Box(await Made(circle, Along(circle, "HIH", 6, shift: 40 * Math.PI))).Top, 6);
    }

    [Fact]
    public async Task What_isnt_one_path_and_text_of_several_lines_are_refused()
    {
        var line = Sketch("line a (0, 0) (90, 0)\nfix a");
        await Refuses(Lettering.OneLine, line, Along(line, "Swarf\nmore", 6));
        var two = Sketch("line a (0, 0) (90, 0)\nline b (0, 10) (90, 10)\nfix a\nfix b");
        await Refuses(Lettering.NoPath, two, Along(two, "Swarf", 6));
        var branch = Sketch("line a (0, 0) (90, 0)\nline b (90, 0) (120, 0)\nline c (90, 0) (90, 20)\nfix a\nfix b\nfix c");
        await Refuses(Lettering.NoPath, branch, Along(branch, "Swarf", 6));
        Assert.Equal("swarf.missing-argument", Assert.IsType<ErrorValue>(await Last(Words("Swarf", 6, ("lies", Choice("path"))))).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Words_with_no_letters_are_refused_along_a_path_as_on_a_plane(string blank)
    {
        var circle = Disc(20);
        var flat = Assert.IsType<ErrorValue>(await Last(Words(blank, 6)));
        var along = Assert.IsType<ErrorValue>(await Last(circle, Along(circle, blank, 6)));
        Assert.Equal((flat.Code, flat.Message), (along.Code, along.Message));
        Assert.NotEqual("swarf.operation-failed", along.Code);
    }

    [Fact]
    public async Task Letters_that_meet_at_a_tight_bend_are_joined_and_said()
    {
        // Inside a small circle, their tops crowd together.
        var circle = Disc(6);
        var made = await Made(circle, Along(circle, "HHHHHH", 5, reverse: true));
        Assert.Contains(made.Warnings, w => w.Code == Lettering.Overlap);
        Assert.True(made.Sketch.Area < (await Made(Words("HHHHHH", 5))).Sketch.Area);
    }

    // ----- A font from a file

    // Liberation Sans as Kerf ships it, from Kerf's own files.
    internal static byte[] Liberation(string style)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Append(typeof(Kerf.Fonts.Font).Assembly).Where(a => !a.IsDynamic))
        {
            if (assembly.GetManifestResourceNames().FirstOrDefault(n => n.Contains($"LiberationSans-{style}", StringComparison.Ordinal)) is { } name)
            {
                using var stream = new System.IO.Compression.GZipStream(assembly.GetManifestResourceStream(name)!, System.IO.Compression.CompressionMode.Decompress);
                using var held = new MemoryStream();
                stream.CopyTo(held);
                return held.ToArray();
            }
        }

        throw new InvalidOperationException("Kerf's Liberation Sans wasn't found in its files.");
    }

    // Several fonts as one collection: the header, then each font with its tables' places moved on.
    internal static byte[] Collection(params byte[][] fonts)
    {
        var at = 12 + (4 * fonts.Length);
        var file = new byte[at + fonts.Sum(f => (f.Length + 3) & ~3)];
        "ttcf"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), (uint)fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12 + (4 * i)), (uint)at);
            fonts[i].CopyTo(file, at);
            var tables = BinaryPrimitives.ReadUInt16BigEndian(fonts[i].AsSpan(4));
            for (var t = 0; t < tables; t++)
            {
                var entry = file.AsSpan(at + 12 + (16 * t) + 8);
                BinaryPrimitives.WriteUInt32BigEndian(entry, BinaryPrimitives.ReadUInt32BigEndian(entry) + (uint)at);
            }

            at += (fonts[i].Length + 3) & ~3;
        }

        return file;
    }

    private static Node InFile(string text, string name, byte[] file, params (string, Argument)[] arguments) =>
        Words(text, 10, [("source", Choice("file")), ("file", new Literal(ImportFiles.Embedded(name, file))), .. arguments]);

    [Fact]
    public async Task A_font_from_a_file_draws_as_the_same_font_installed_does()
    {
        var named = await Made(Words("Swarf", 10, ("style", Choice("bold"))));
        var file = await Made(InFile("Swarf", "LiberationSans-Bold.ttf", Liberation("Bold")));
        Assert.Equal(named.Sketch.Area, file.Sketch.Area, 9);
        Assert.Equal(Box(named), Box(file));
        Assert.Empty(file.Warnings);
        // And along a path.
        var circle = Disc(30);
        var round = await Made(circle, InFile("Swarf", "LiberationSans-Bold.ttf", Liberation("Bold"), ("lies", Choice("path")), ("path", Ref(circle))));
        Assert.Equal(named.Sketch.Area, round.Sketch.Area, 6);
    }

    [Fact]
    public async Task A_collection_gives_the_font_named_and_says_which_where_none_is()
    {
        var both = Collection(Liberation("Regular"), Liberation("Bold"));
        var first = await Made(InFile("Swarf", "both.ttc", both));
        var said = Assert.Single(first.Warnings);
        Assert.Equal(Lettering.Several, said.Code);
        Assert.Contains("Liberation Sans Bold", said.Message, StringComparison.Ordinal);
        Assert.Equal((await Made(Words("Swarf", 10))).Sketch.Area, first.Sketch.Area, 9);

        var bold = await Made(InFile("Swarf", "both.ttc", both, ("face", new Literal(new TextValue("liberation sans bold")))));
        Assert.Empty(bold.Warnings);
        Assert.Equal((await Made(Words("Swarf", 10, ("style", Choice("bold"))))).Sketch.Area, bold.Sketch.Area, 9);

        var none = await Refuses(Lettering.NotInFile, InFile("Swarf", "both.ttc", both, ("face", new Literal(new TextValue("Comic")))));
        Assert.Contains("Liberation Sans Bold", none.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_isnt_a_font_and_one_cut_short_are_refused()
    {
        foreach (var bad in new[] { "not a font"u8.ToArray(), [], Liberation("Regular")[..2000], Liberation("Regular")[..^40000] })
        {
            var error = Assert.IsType<ErrorValue>(await Last(InFile("Swarf", "bad.ttf", bad)));
            Assert.StartsWith("font.", error.Code, StringComparison.Ordinal);
            Assert.False(string.IsNullOrEmpty(error.Try));
        }

        var other = Assert.IsType<ErrorValue>(await Last(InFile("Swarf", "box.stl", Liberation("Regular"))));
        Assert.Equal("swarf.import-wrong-kind", other.Code);
        Assert.Equal("font.missing-glyph", Assert.IsType<ErrorValue>(await Last(InFile("\U0001F600", "sans.ttf", Liberation("Regular")))).Code);
        Assert.Equal("swarf.missing-argument", Assert.IsType<ErrorValue>(await Last(Words("Swarf", 10, ("source", Choice("file"))))).Code);
    }
}
