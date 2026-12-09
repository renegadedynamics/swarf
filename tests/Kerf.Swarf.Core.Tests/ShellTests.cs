using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Shell (roadmap Later, owner's order, 16 November 2026): a solid hollowed to a wall, faces left open, checked
/// against volumes worked by hand, exported as the same Offset call.</summary>
public sealed class ShellTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    // A 40 × 30 × 20 box, shelled open at the top.
    private static Node[] Box(string side, double thickness = 2) =>
    [
        S.Box(40, 30, 20),
        Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(thickness)), ("side", Choice(side))),
    ];

    [Fact]
    public async Task Inside_keeps_the_outside_and_takes_the_walls_in()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("inside"))).Part;
        // The box, less a 36 × 26 × 18 cavity open at the top.
        Assert.Equal(40 * 30 * 20 - 36 * 26 * 18, part.Volume, 6);
        Assert.Equal(40, part.Shape.Bounds().Value.Maximum.X - part.Shape.Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task Outside_keeps_the_inside_and_puts_the_walls_round_it()
    {
        var part = Assert.IsType<PartValue>(await Last(Box("outside"))).Part;
        // Walls 2 mm round the box and under it, their outer edges rounded: wider than the box, the cavity the box itself.
        Assert.Equal(44, part.Shape.Bounds().Value.Maximum.X - part.Shape.Bounds().Value.Minimum.X, 6);
        Assert.InRange(part.Volume, 44 * 34 * 22 - 40 * 30 * 20 - 300, 44 * 34 * 22 - 40 * 30 * 20);
        Assert.True(part.IsValid);
    }

    [Fact]
    public async Task Walls_too_thick_for_the_shape_are_Kerfs_error()
    {
        var value = await Last(Box("inside", thickness: 16));
        Assert.IsType<ErrorValue>(value);
    }

    // A tapered Extrude shelled inwards, open at the top. From Kerf 0.10.0-offline.9 (K3f, its decisions 3221 to 3223) a
    // taper's shell is exact: its inside walls are the taper's own sides moved in by the thickness, so the inside's section
    // at height z is the outline drawn in by z·tan θ and then by t / cos θ more (a side leaning θ, moved t square to itself,
    // is moved t / cos θ across), from the floor at z = t to the open top. The volumes in closed form: a square's section is
    // (w − 2(z·tan θ + c))², a disc's π(r − z·tan θ − c)².
    [Theory]
    [InlineData("square", 5.0)]
    [InlineData("square", 10.0)]
    [InlineData("disc", 5.0)]
    public async Task A_tapered_extrude_shells_to_the_exact_volume_of_its_walls(string outline, double taper)
    {
        const double size = 20, height = 10, t = 1;
        var tan = Math.Tan(taper * Math.PI / 180);
        var c = t / Math.Cos(taper * Math.PI / 180);
        // ∫ (a − b·z)² dz from z0 to z1, in closed form.
        static double Squared(double a, double b, double z0, double z1) =>
            (Math.Pow(a - b * z0, 3) - Math.Pow(a - b * z1, 3)) / (3 * b);
        var (outer, inner) = outline == "square"
            ? (Squared(size, 2 * tan, 0, height), Squared(size - 2 * c, 2 * tan, t, height))
            : (Math.PI * Squared(size / 2, tan, 0, height), Math.PI * Squared(size / 2 - c, tan, t, height));
        Node[] nodes =
        [
            outline == "square" ? Rect(size, size) : Disc(size / 2),
            Node("op.extrude", ("profile", Up), ("distance", Mm(height)), ("taper", Deg(taper)), ("result", Choice("new"))),
            Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(t)), ("side", Choice("inside"))),
        ];
        var tapered = Assert.IsType<PartValue>(await Last(nodes[..2])).Part;
        Assert.Equal(outer, tapered.Volume, 1e-6 * outer);
        var shelled = Assert.IsType<PartValue>(await Last(nodes)).Part;
        TestContext.Current.TestOutputHelper?.WriteLine($"{outline} {taper}°: {shelled.Volume:R} against {outer - inner:R}, " +
                                                        $"{shelled.Shape.Faces().Count()} faces, {shelled.Shape.Edges().Count()} edges");
        Assert.True(shelled.IsValid);
        Assert.Equal(outer - inner, shelled.Volume, 1e-6 * outer);
    }

    // From Kerf 0.10.0-offline.9 a taper's shell whose other side would cross itself is refused as a taper is
    // (modeling.taper-changes-shape), with the most thickness that keeps its shape as its limit. Kerf carries the inside
    // on past the narrow end, so a hole or a side meets sooner than at the top. A square plate 20 across with a Ø14 hole,
    // tapered 5° over 10: walls of 1 mm cross, and Kerf's limit is 0.6227 mm. A 20 mm square tapered 10° shelled 9 mm:
    // its inside loses its sides, Kerf's limit 8.1116 mm. Said in a shell's words with what to try, never Kerf's general
    // "couldn't build" (offline.9 said that until this rule).
    [Theory]
    [InlineData("ring", 5.0, 1.0, "0.6227 mm", "0.621 mm")]
    [InlineData("square", 10.0, 9.0, "8.111 mm", "8.11 mm")]
    public async Task A_tapered_extrude_too_thin_for_its_shell_is_an_error_in_a_shells_words(string outline, double taper, double t, string most, string fits)
    {
        Node[] nodes =
        [
            outline == "ring" ? Sketch(Sketching.Starters.Rectangle(20, 20) + "\ncircle hole (0, 0) 7\nfix hole") : Rect(20, 20),
            Node("op.extrude", ("profile", Up), ("distance", Mm(10)), ("taper", Deg(taper)), ("result", Choice("new"))),
            Node("op.shell", ("openings", TopOf("select.faces", Up)), ("thickness", Mm(t)), ("side", Choice("inside"))),
        ];
        Assert.IsType<PartValue>(await Last(nodes[..2]));
        var error = Assert.IsType<ErrorValue>(await Last(nodes));
        TestContext.Current.TestOutputHelper?.WriteLine($"{error.Code}: {error.Message} | {error.Try} | {error.Detail}");
        Assert.Equal("modeling.taper-changes-shape", error.Code);
        Assert.Equal($"The shell couldn't be made with walls {t:0} mm thick: the solid is a taper, and its inside, the taper's sides moved in by the walls, " +
                     $"would cross itself (a side shrinks away, or a hole meets the outline), so walls thinner than {most} keep its shape.", error.Message);
        Assert.Equal($"Make the walls {fits} thick or less.", error.Try);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }

    [Fact]
    public async Task It_exports_as_Kerfs_Offset_and_gives_the_graphs_result()
    {
        foreach (var side in new[] { "inside", "outside" })
        {
            var graph = Linked(Box(side));
            var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
            var code = CSharpExport.Export(graph);
            Assert.Contains("Offset(", code);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Part.Volume, part.Volume);
        }
    }
}
