using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What feature depth asks of Kerf only to judge by (C10): a taper's outline offsets (whether it keeps its shape, its area
/// along the length, where it changes) and Through's prism in line with the profile are questions
/// (<see cref="Checks.Ask{T}(Result{T}, out bool, string[])"/>), their warnings kept as the node's once, and a doubtful answer
/// is said, never decided by quietly; a chamfer's and a refused taper's figures are trials (<see cref="Kerf.Swarf.Core.Warned.Trying"/>),
/// whose warnings aren't the node's. Each question is shown with a warning forced on it (<see cref="KerfSeam.Questions"/>),
/// as no ordinary case meets Kerf 0.10.0-offline.8's <c>geometry.conversion-inexact</c> on an offset.
/// </summary>
public sealed class FeatureDepthQuestionsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Inexact() =>
        Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words: kept past it.").WithValue("largest", 0.002).WithValue("tolerance", 1e-7);

    private static async Task<Value> Last(params Node[] nodes) => (await new Evaluator().Evaluate(Graph.Of(nodes), Token))[nodes[^1].Id];

    private static Node Tapered(Node profile, double distance, double taper) =>
        Node("op.extrude", ("profile", Ref(profile)), ("distance", Mm(distance)), ("taper", Deg(taper)), ("result", Choice("new")));

    [Fact]
    public async Task A_taper_judged_by_offsets_Kerf_warned_of_is_given_and_said_unchecked()
    {
        // A 10 mm square tapered 5° over 10 mm keeps its shape, and is checked: nothing to say. Its outline's offsets warned,
        // the judgement is in doubt, and there is no safe side to take of a shape: the taper is given, said to be unchecked
        // (never as checked), and Kerf's warning is the node's.
        var square = Rect(10, 10);
        var plain = Assert.IsType<PartValue>(await Last(square, Tapered(square, 10, 5)));
        Assert.DoesNotContain(plain.Warnings, w => w.Code == BuiltIn.TaperUnchecked);
        using (KerfSeam.Questions(Inexact()))
        {
            var made = Assert.IsType<PartValue>(await Last(square, Tapered(square, 10, 5)));
            Assert.Equal(plain.Part.Volume, made.Part.Volume, 9);
            var said = Assert.Single(made.Warnings, w => w.Code == BuiltIn.TaperUnchecked);
            Assert.Equal("Swarf couldn't be sure this taper keeps the profile's shape: Kerf gave a warning with an offset of the profile it was judged by (Kerf's " +
                         "warning is shown with this node's).", said.Message);
            Assert.Single(made.Warnings, w => w.Code == "geometry.conversion-inexact");
        }
    }

    [Fact]
    public async Task A_taper_refused_by_offsets_Kerf_warned_of_says_the_doubt_beside_the_reason()
    {
        // The square at 30° over 20 mm closes (each side moves 11.5 mm of its 5): refused, by the outline's offsets. Warned,
        // the refusal stands, as nothing is shown as right, and says that it may be wrong.
        var square = Rect(10, 10);
        var plain = Assert.IsType<ErrorValue>(await Last(square, Tapered(square, 20, 30)));
        Assert.Equal("swarf.taper-closes", plain.Code);
        Assert.DoesNotContain("may be wrong", plain.Message, StringComparison.Ordinal);
        using (KerfSeam.Questions(Inexact()))
        {
            var refused = Assert.IsType<ErrorValue>(await Last(square, Tapered(square, 20, 30)));
            Assert.Equal("swarf.taper-closes", refused.Code);
            Assert.StartsWith(plain.Message, refused.Message, StringComparison.Ordinal);
            Assert.EndsWith(" Kerf gave a warning with an offset of the profile this was judged by (Kerf's warning is shown with this node's), so this may be wrong.",
                            refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_through_whose_prism_Kerf_warned_of_is_cut_as_judged_and_said_unsure()
    {
        // Through's prism in line with the profile is part of its question: warned, the way and the depth are taken and said
        // to be unsure, as a doubtful Boolean there is; Kerf's warning is the node's, met once.
        var box = Box(40, 40, 20);
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var through = Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("through")), ("taper", Deg(0)), ("result", Choice("cut")), ("target", Ref(box)));
        using (KerfSeam.Questions(Inexact()))
        {
            var value = await Last(box, square, through);
            Assert.Equal(32000 - 2000, Assert.IsType<PartValue>(value).Part.Volume, 6);
            Assert.Equal(FeatureDepth.ThroughUnsureSaid, Assert.Single(value.Warnings, w => w.Code == FeatureDepth.ThroughUnsure).Message);
            Assert.Equal(1, Assert.Single(value.Warnings, w => w.Code == "geometry.conversion-inexact").Count);
        }
    }

    [Fact]
    public async Task A_tapered_through_shares_one_judgement_of_doubt_with_its_length()
    {
        // A tapered Through finds its length by the outline's offsets, then tapers: one scope, so warned, it is said unchecked
        // once, and unwarned it isn't.
        var box = Box(40, 40, 20);
        var square = Rect(10, 10).WithArgument("plane", PlaneOf("XY", 10));
        var through = Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("through")), ("taper", Deg(2)), ("result", Choice("cut")), ("target", Ref(box)));
        var plain = await Last(box, square, through);
        Assert.IsType<PartValue>(plain);
        Assert.DoesNotContain(plain.Warnings, w => w.Code == BuiltIn.TaperUnchecked);
        using (KerfSeam.Questions(Inexact()))
        {
            var value = await Last(box, square, through);
            Assert.IsType<PartValue>(value);
            Assert.Contains("Kerf gave a warning with an offset of the profile it was judged by", Assert.Single(value.Warnings, w => w.Code == BuiltIn.TaperUnchecked).Message,
                            StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_up_to_a_face_judged_by_a_prism_Kerf_warned_of_goes_as_judged_and_says_so()
    {
        // A 10 × 6 pocket from the middle of a 16 mm block down to its bottom face: which way the face is, and where the
        // extrusion ends on it, are judged from Kerf's prism and its split by the face, so a warning on them is no quiet turn
        // the other way: the pocket is cut as judged, said to be unsure, and Kerf's warning is the node's.
        var block = Box(40, 30, 16);
        var square = Rect(10, 6).WithArgument("plane", PlaneOf("XY", 8));
        var pocket = Node("op.extrude", ("profile", Ref(square)), ("extent", Choice("up-to-face")),
            ("face", Select("select.faces", Ref(block), ".GroupBy(Axis.Z).First()")), ("result", Choice("cut")), ("target", Ref(block)));
        var plain = Assert.IsType<PartValue>(await Last(block, square, pocket));
        Assert.DoesNotContain(plain.Warnings, w => w.Code == FeatureDepth.UpToUnsure);
        using (KerfSeam.Questions(Inexact()))
        {
            var value = Assert.IsType<PartValue>(await Last(block, square, pocket));
            Assert.Equal(plain.Part.Volume, value.Part.Volume, 9);
            Assert.Equal(FeatureDepth.UpToUnsureSaid, Assert.Single(value.Warnings, w => w.Code == FeatureDepth.UpToUnsure).Message);
            Assert.Single(value.Warnings, w => w.Code == "geometry.conversion-inexact");
        }
    }

    [Fact]
    public void A_question_keeps_its_warnings_once_but_those_its_caller_reads_and_is_in_doubt_only_by_the_rest()
    {
        Part cube = new Kerf.Modeling.Box(10, 10, 10);
        var approximate = Diagnostic.Warning(new DiagnosticCode("offset.approximated"), "Kerf's words: near.");
        Kerf.Swarf.Core.Warned.Begin();
        Checks.Ask(Result<Part>.Success(cube, [approximate]), out var read, "offset.approximated");
        Assert.False(read);
        Assert.Empty(Kerf.Swarf.Core.Warned.Said);
        Checks.Ask(Result<Part>.Success(cube, [Inexact()]), out var doubted, "offset.approximated");
        Checks.Ask(Result<Part>.Success(cube, [Inexact()]), out _, "offset.approximated");
        Assert.True(doubted);
        Assert.Single(Kerf.Swarf.Core.Warned.Said);
        Checks.Ask(Result<Part>.Failure(Diagnostic.Error(new DiagnosticCode("offset.failed"), "Kerf's words.")), out var failed);
        Assert.True(failed);
        // Within a trial, nothing is kept.
        Kerf.Swarf.Core.Warned.Begin();
        Kerf.Swarf.Core.Warned.Trying(() => Checks.Ask(Result<Part>.Success(cube, [Inexact()]), out _));
        Assert.Empty(Kerf.Swarf.Core.Warned.Said);
    }
}
