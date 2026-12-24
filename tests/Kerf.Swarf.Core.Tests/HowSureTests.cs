using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// How sure a shape is, in a maker's words (step 28): Kerf's class and never a surer one, the least sure of several, and what a close check adds,
/// finds wrong, or doesn't finish.
/// </summary>
public sealed class HowSureTests
{
    private static readonly Settings Millimetres = Settings.Default;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Part Drilled() => (Part)(new Box(10, 10, 10) - new Cylinder(2, 20));

    private static HowSure Of(params ModelShape[] shapes) => HowSure.Of(shapes)!;

    private static async Task Until(Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30 * Machine.Slower);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, $"Waited too long for {what}.");
            await Task.Delay(5, Token);
        }
    }

    [Theory]
    [InlineData(AssuranceClass.Exact, Sureness.Exact)]
    [InlineData(AssuranceClass.Proved, Sureness.Proved)]
    [InlineData(AssuranceClass.Measured, Sureness.Measured)]
    [InlineData(AssuranceClass.Unverified, Sureness.NotKnown)]
    [InlineData((AssuranceClass)99, Sureness.NotKnown)] // one a later Kerf adds is never taken for sure
    public void Kerfs_classes_are_said_as_no_more_than_they_are(AssuranceClass kerfs, Sureness said) => Assert.Equal(said, HowSure.From(kerfs));

    [Fact]
    public void Every_class_of_Kerfs_is_one_of_Swarfs() =>
        Assert.Equal(Enum.GetValues<AssuranceClass>().Length, Enum.GetValues<AssuranceClass>().Select(HowSure.From).Distinct().Count());

    [Fact]
    public void A_box_is_exact_and_stays_so_when_checked()
    {
        var box = new Box(10, 20, 30);
        Assert.Equal((Sureness.Exact, false), (Of(box).Class, Of(box).Closely));
        Assert.Equal("Exact: nothing in the shape was fitted or measured.", InWords.In(Of(box).Said(), Millimetres));
        CloseChecks.Check(box, Token);
        Assert.Equal((Sureness.Exact, true), (Of(box).Class, Of(box).Closely));
    }

    [Fact]
    public void A_drilled_box_is_measured_as_made_and_proved_by_a_close_check()
    {
        var drilled = Drilled();
        Assert.Equal(Sureness.Measured, Of(drilled).Class);
        Assert.StartsWith("Measured, not proved: Kerf measured the shape closely as it was made, in cut1, and found", InWords.In(Of(drilled).Said(["cut1"]), Millimetres), StringComparison.Ordinal);
        var found = CloseChecks.Check(drilled, Token);
        Assert.Equal(AssuranceClass.Proved, found.Assurance!.Class);
        Assert.Same(found, CloseChecks.Check(drilled, Token)); // kept, not worked out again
        Assert.Equal(Sureness.Proved, Of(drilled).Class);
        Assert.StartsWith("Proved: Kerf has shown that every edge lies on its faces, to within ", InWords.In(Of(drilled).Said(), Millimetres), StringComparison.Ordinal);
        Assert.DoesNotContain("within 0 mm", InWords.In(Of(drilled).Said(), Millimetres), StringComparison.Ordinal); // a small figure isn't none
    }

    [Fact]
    public void A_fillet_is_never_said_to_be_exact_and_a_check_of_it_says_what_it_found()
    {
        var box = new Box(10, 10, 10);
        var rounded = Kerf.Modeling.Operations.Fillet(box, box.Edges().Take(1), 2).Value;
        Assert.Equal(Sureness.NotKnown, Of(rounded).Class);
        Assert.Equal("Not known: Kerf doesn't say how true a shape fillet1 makes is. That is no sign that anything is wrong.", InWords.In(Of(rounded).Said(["fillet1"]), Millimetres));
        CloseChecks.Check(rounded, Token);
        Assert.Equal(Sureness.NotKnown, Of(rounded).Class);
        Assert.Contains(" lie on their faces, to within ", InWords.In(Of(rounded).Said(["fillet1"]), Millimetres), StringComparison.Ordinal);
    }

    [Fact]
    public void Of_several_the_least_sure_is_said_and_none_is_nothing()
    {
        Assert.Null(HowSure.Of([]));
        Assert.Equal(Sureness.Measured, Of(new Box(1, 1, 1), Drilled()).Class);
        // Checked closely only when every one has been.
        var (one, other) = (Drilled(), Drilled());
        CloseChecks.Check(one, Token);
        Assert.Equal((Sureness.Measured, false), (Of(one, other).Class, Of(one, other).Closely));
    }

    [Fact]
    public void What_a_check_finds_wrong_is_said_with_its_figures_in_the_documents_unit_and_is_never_sure()
    {
        var box = new Box(10, 10, 10);
        var wrong = Diagnostic.Warning(ModelingDiagnostics.AssuranceUnderstated, "Kerf's words.").WithValue("stated", 0.001).WithValue("found", 0.5).WithValue("proved", 1);
        CloseChecks.Keep(box, new Checked(box.Assurance, [wrong]));
        Assert.Equal(Sureness.NotKnown, Of(box).Class);
        Assert.Equal("part of it is 0.5 mm from where it should be, where it was made to be within 0.001 mm", InWords.In(Assert.Single(Of(box).Wrong), Millimetres));

        var invalid = new Box(5, 5, 5);
        CloseChecks.Keep(invalid, new Checked(invalid.Assurance, [Diagnostic.Warning(ModelingDiagnostics.AssuranceInvalid, "Kerf's words.")]));
        Assert.Contains("isn't valid", InWords.In(Assert.Single(Of(invalid).Wrong), Millimetres), StringComparison.Ordinal);
        Assert.Equal(Sureness.NotKnown, Of(invalid).Class);

        Assert.Equal("part of it is 0.0197 in from where it should be, where it was made to be within 0.00004 in",
                     InWords.In(Assert.Single(Of(box).Wrong), Millimetres with { Length = NumberUnit.Inch }));

        // A figure Kerf leaves out isn't made up.
        var bare = new Box(6, 6, 6);
        CloseChecks.Keep(bare, new Checked(bare.Assurance, [Diagnostic.Warning(ModelingDiagnostics.AssuranceUnderstated, "Kerf's words.")]));
        Assert.Equal("part of it is further from where it should be than it was made to be", InWords.In(Assert.Single(Of(bare).Wrong), Millimetres));
    }

    [Fact]
    public void A_check_that_gave_no_answer_is_never_taken_for_one()
    {
        var box = new Box(10, 10, 10);
        CloseChecks.Keep(box, new Checked(null, [], "Kerf: it couldn't."));
        Assert.Equal(Sureness.NotKnown, Of(box).Class);
        Assert.Equal("Not known: it couldn't be checked closely. Kerf: it couldn't.", InWords.In(Of(box).Said(), Millimetres));
    }

    [Fact]
    public void A_check_already_cancelled_throws_and_keeps_nothing()
    {
        var drilled = Drilled();
        Assert.ThrowsAny<OperationCanceledException>(() => CloseChecks.Check(drilled, new CancellationToken(true)));
        Assert.Null(CloseChecks.Found(drilled));
    }

    [Fact]
    public async Task A_check_asked_for_runs_on_another_thread_and_says_when_it_lands_and_one_stopped_leaves_nothing()
    {
        var shapes = Enumerable.Range(0, 6).Select(i => (ModelShape)(Part)(new Box(10 + i, 10, 10) - new Cylinder(2, 20))).ToList();
        var landed = 0;
        void Heard() => Interlocked.Increment(ref landed);
        CloseChecks.Landed += Heard;
        try
        {
            CloseChecks.Ask(shapes);
            CloseChecks.Ask(shapes); // asked twice, begun once
            CloseChecks.Stop([shapes[^1]]);
            await Until(() => !shapes.Any(CloseChecks.Running), "the checks");
            Assert.All(shapes.Take(5), s => Assert.NotNull(CloseChecks.Found(s)));
            await Until(() => Volatile.Read(ref landed) >= 6, "word of them");
            // The stopped one has no answer unless it had finished before it was stopped, and can be asked for again.
            CloseChecks.Ask([shapes[^1]]);
            await Until(() => CloseChecks.Found(shapes[^1]) is not null, "the one stopped, asked for again");
        }
        finally
        {
            CloseChecks.Landed -= Heard;
        }
    }

    [Fact]
    public void The_volume_of_an_exact_shape_is_what_its_formula_gives()
    {
        // What "exact" is said of: the figure beside it agrees with the formula to what Swarf says of a volume.
        var cylinder = new Cylinder(7, 13);
        Assert.Equal(Sureness.Exact, Of(cylinder).Class);
        Assert.InRange(Math.Abs((cylinder.Volume / (Math.PI * 49 * 13)) - 1), 0, 1e-6);
        // And proved: a box with a hole through it.
        var drilled = Drilled();
        CloseChecks.Check(drilled, Token);
        Assert.InRange(Math.Abs((drilled.Volume / (1000 - (Math.PI * 4 * 10))) - 1), 0, 1e-6);
    }
}
