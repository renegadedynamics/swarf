using Kerf.Exchange;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A catch around a call into Kerf sorts what it caught by Kerf's own marks (<see cref="KerfFaults.Catches"/> and
/// <see cref="KerfFaults.Caught"/>, C10), never by its .NET type. Kerf 0.10.0-offline.21 made an approximation it wouldn't
/// keep unwatched an <see cref="ArithmeticException"/> where it was an <see cref="InvalidOperationException"/>, and every
/// catch that named the old type let it through: from a box read (the handles, the selector search), Kerf's refusal was
/// said as a fault in Swarf (the review of <c>kerf/offline-21</c>, M1). Each kind is thrown where Swarf reads a box
/// (<c>KerfSeam.Throwing("box", …)</c>, kept out of the exported code), as no input is known to make Kerf throw there.
/// </summary>
public sealed class KerfCatchTests
{
    // Kerf's UnwatchedFitException, made as Kerf makes it (the type is internal, its constructor public).
    private static Exception UnwatchedFit()
    {
        var type = Type.GetType("Kerf.Engine.Foundation.UnwatchedFitException, Kerf.Kernel.Foundation", throwOnError: true)!;
        var made = type.GetConstructor([typeof(Kerf.Diagnostic)])!;
        return (Exception)made.Invoke([Kerf.Diagnostic.Error(new Kerf.DiagnosticCode("geometry.conversion-inexact"), "Planted.")
            .WithValue("largest", 0.002).WithValue("tolerance", 1e-4)]);
    }

    // Each kind of throw, as Kerf or Swarf would throw it at the read.
    private static Action Thrower(string kind) => kind switch
    {
        // Kerf's refusal it marks with its failure: a direction of no length.
        "refusal" => () => _ = new Direction3D(0, 0, 0),
        // Kerf's refusal as an ArithmeticException carrying its code (geometry.conversion-inexact, its decision 5002).
        "unwatched" => () => throw UnwatchedFit(),
        // A bug in Kerf by Kerf's own verdict (a colour's component out of range), and one told by where it was thrown.
        "bug" => () => _ = new Kerf.Color(2, 0, 0),
        "bug-unmarked" => Kerf.Testing.Inside.Thrower.Null,
        // The other bug kinds Kerf doesn't mark, thrown inside Kerf: a bad cast, an index, a division by zero. Kerf refuses
        // nothing with them, so they are Kerf's bug at every catch (the second review, S4).
        "cast" => Kerf.Testing.Inside.Thrower.Cast,
        "index" => Kerf.Testing.Inside.Thrower.Index,
        "divide" => Kerf.Testing.Inside.Thrower.Divide,
        // Kerf's refusal it doesn't mark, told by where it was thrown.
        "refusal-unmarked" => Kerf.Testing.Inside.Thrower.Refusal,
        // Swarf's own, of a type the catches caught before, and of one they didn't.
        "swarf" => () => throw new InvalidOperationException("Swarf's own."),
        "swarf-other" => () => throw new KeyNotFoundException("Swarf's own."),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    [Theory]
    [InlineData("refusal", KerfThrew.Refusal)]
    [InlineData("unwatched", KerfThrew.Refusal)]
    [InlineData("bug", KerfThrew.Bug)]
    [InlineData("bug-unmarked", KerfThrew.Bug)]
    [InlineData("cast", KerfThrew.Bug)]
    [InlineData("index", KerfThrew.Bug)]
    [InlineData("divide", KerfThrew.Bug)]
    [InlineData("refusal-unmarked", KerfThrew.Refusal)]
    [InlineData("swarf", KerfThrew.NotKerfs)]
    [InlineData("swarf-other", KerfThrew.NotKerfs)]
    public void What_a_catch_around_Kerf_caught_is_told_by_Kerfs_marks_not_its_type(string kind, KerfThrew expected)
    {
        var e = Assert.ThrowsAny<Exception>(Thrower(kind));
        Assert.Equal(expected, KerfFaults.Threw(e));

        // Caught by Kerf's marks whatever its type; what isn't Kerf's only as the catch's old filter caught it.
        Assert.Equal(expected != KerfThrew.NotKerfs, KerfFaults.Catches(e, asWas: false));
        Assert.True(KerfFaults.Catches(e, asWas: true));

        // A bug ends the work as Kerf's fault; the rest return, for the catch to say in its own words.
        if (expected == KerfThrew.Bug)
        {
            var fault = Assert.Throws<KerfFaulted>(() => KerfFaults.Caught(e, KerfFaults.Threw(e), "a trial"));
            Assert.Contains(fault.Diagnostics, d => d.Code.Value == KerfFaults.Fault);
        }
        else
        {
            Assert.Equal(expected, KerfFaults.Caught(e, KerfFaults.Threw(e), "a trial"));
        }

        // At a catch that took its type before, only an argument exception Kerf doesn't mark stays what the catch took it as
        // (below): a null reference, a bad cast, an index or a division thrown inside Kerf is Kerf's bug there too. What
        // Kerf marks is told by its marks alone.
        Assert.Equal(expected, KerfFaults.Threw(e, asWas: true));

        // Cancellation and running out of memory are never Kerf's to sort, wherever they come from.
        Assert.Equal(KerfThrew.NotKerfs, KerfFaults.Threw(new OperationCanceledException()));
        Assert.Equal(KerfThrew.NotKerfs, KerfFaults.Threw(new OutOfMemoryException()));
    }

    [Fact]
    public void A_size_Kerf_refuses_with_a_plain_argument_exception_stays_a_refusal_where_the_catch_took_it_as_one()
    {
        // Kerf.Sketching refuses a negative length with an ArgumentOutOfRangeException it doesn't mark, thrown inside Kerf, so
        // its frames alone would call it a bug (found by the exported programs' sweep: a sketch's distance of -84.5 said as
        // a bug in Kerf). Where the catch was written for Kerf's argument refusals, it stays one.
        var e = Assert.ThrowsAny<ArgumentException>(Kerf.Testing.Inside.Thrower.OutOfRange);
        Assert.Equal(KerfThrew.Bug, KerfFaults.Threw(e));
        Assert.True(KerfFaults.Catches(e, asWas: e is ArgumentException, out var threw));
        Assert.Equal(KerfThrew.Refusal, threw);
        Assert.Equal(KerfThrew.Refusal, KerfFaults.Caught(e, threw, "a trial"));

        // A catch that never took it as a refusal ends the work at it, as Kerf's.
        Assert.True(KerfFaults.Catches(e, asWas: false, out threw));
        Assert.Throws<KerfFaulted>(() => KerfFaults.Caught(e, threw, "a trial"));
    }

    // A Rotate's handle: a ring about its axis through the middle of the shape's box.
    private static IReadOnlyList<Grip> TurnGrips(Part part) =>
        GripsOf.TurnAbout(new GripInputs(name => name switch
        {
            "axis" => new AxisValue(Axis3D.ZAxis),
            "shape" => new PartValue(part),
            _ => null,
        }), "shape");

    [Theory]
    [InlineData("refusal")]
    [InlineData("unwatched")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("cast")]
    [InlineData("index")]
    [InlineData("divide")]
    [InlineData("refusal-unmarked")]
    [InlineData("swarf")]
    [InlineData("swarf-other")]
    public void A_box_read_for_a_handle_says_Kerfs_refusal_as_no_handle_and_a_bug_in_Kerf_as_Kerfs(string kind)
    {
        Assert.Single(TurnGrips(new Box(10, 20, 30))); // read as Kerf gives it: one ring

        // A part of its own each time: a part's box is read once and kept.
        using (KerfSeam.Throwing("box", Thrower(kind)))
        {
            var part = new Box(10, 20, 30);
            switch (kind)
            {
                case "refusal" or "unwatched" or "refusal-unmarked":
                    // Kerf refused the box: no middle to put the handle by, so none, never a fault in Swarf. A refusal Kerf
                    // marks is an unknown box at the seam (Boxes.Refuses); one it doesn't, the handles' own catch.
                    Assert.Empty(TurnGrips(part));
                    break;
                case "bug" or "bug-unmarked" or "cast" or "index" or "divide":
                    // A bug in Kerf ends it as Kerf's fault, which the app says as Kerf's (SwarfFault.InKerf): a bad cast inside
                    // Kerf too, which the handles' catch took by its type before (the second review, S4).
                    var fault = Assert.Throws<KerfFaulted>(() => TurnGrips(part));
                    Assert.Contains(fault.Diagnostics, d => d.Code.Value == KerfFaults.Fault);
                    break;
                case "swarf":
                    // Swarf's own, of a type the catch caught before: caught as before.
                    Assert.Empty(TurnGrips(part));
                    break;
                default:
                    // Swarf's own, of a type it didn't: let go as before.
                    Assert.Throws<KeyNotFoundException>(() => TurnGrips(part));
                    break;
            }
        }
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("unwatched")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("refusal-unmarked")]
    [InlineData("swarf")]
    [InlineData("swarf-other")]
    public void A_box_read_in_the_selector_search_says_Kerfs_refusal_as_no_nearest_rule_and_a_bug_in_Kerf_as_Kerfs(string kind)
    {
        // One face picked: Kerf's rules for it, then the one nearest its centre, from its box.
        Part box = new Box(30, 20, 10);
        var top = SelectorSearch.Selected(box, Selects.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"));
        Assert.IsType<NearStep>(Assert.Single(SelectorSearch.Suggest(box, Selects.Faces, top)[^1].Steps));

        using (KerfSeam.Throwing("box", Thrower(kind)))
        {
            switch (kind)
            {
                case "refusal" or "unwatched" or "refusal-unmarked" or "swarf":
                    // Kerf refused the box (or Swarf's own, caught as before): no nearest rule; Kerf's are still offered.
                    var found = SelectorSearch.Suggest(box, Selects.Faces, top);
                    Assert.NotEmpty(found);
                    Assert.DoesNotContain(found, s => s.Steps.Any(step => step is NearStep));
                    break;
                case "bug" or "bug-unmarked":
                    var fault = Assert.Throws<KerfFaulted>(() => SelectorSearch.Suggest(box, Selects.Faces, top));
                    Assert.Contains(fault.Diagnostics, d => d.Code.Value == KerfFaults.Fault);
                    break;
                default:
                    Assert.Throws<KeyNotFoundException>(() => SelectorSearch.Suggest(box, Selects.Faces, top));
                    break;
            }
        }
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("unwatched")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("cast")]
    [InlineData("refusal-unmarked")]
    [InlineData("argument-unmarked")]
    [InlineData("swarf")]
    [InlineData("swarf-other")]
    public async Task Kerfs_own_failure_thrown_bare_inside_a_node_is_said_in_Swarfs_words_not_as_a_fault_Swarf_doesnt_expect(string kind)
    {
        // A node that reads Kerf past Kerf.Modeling (a STEP file read by Kerf's reader itself, here; a box read straight from
        // the kernel, in a through hole's reach) meets Kerf's failure bare. Kerf's marked refusal is the node's error with
        // Kerf's code, which Explain says in Swarf's words; a bug in Kerf, as Kerf's; anything else, as before.
        using var stream = new MemoryStream();
        Assert.True(Exporters3D.ExportStep(new Box(1, 1, 1), stream, StepWriteOptions.Default with { Timestamp = "2026-12-06T00:00:00" }, TestContext.Current.CancellationToken).IsSuccess);
        using (KerfSeam.Throwing("step-read", kind == "argument-unmarked" ? Kerf.Testing.Inside.Thrower.OutOfRange : Thrower(kind)))
        {
            var error = Assert.IsType<ErrorValue>(await ImportTests.Imported(BuiltIn.ImportStepId, "box.step", stream.ToArray()));
            switch (kind)
            {
                case "refusal":
                    // Kerf's plain refusal it marks (a direction of no length): the node's error with Kerf's code, never a
                    // bug, nor a failure Swarf doesn't expect.
                    Assert.NotEmpty(error.KerfCodes);
                    Assert.DoesNotContain(KerfFaults.Fault, error.KerfCodes);
                    Assert.DoesNotContain("doesn't expect", error.Message, StringComparison.Ordinal);
                    Assert.False(FaultCodes.Of(error));
                    break;
                case "unwatched":
                    Assert.Contains("geometry.conversion-inexact", error.KerfCodes);
                    Assert.DoesNotContain("doesn't expect", error.Message, StringComparison.Ordinal);
                    Assert.Contains("within its tolerance of 0.0001", error.Message, StringComparison.Ordinal);
                    Assert.False(FaultCodes.Of(error));
                    break;
                case "bug" or "bug-unmarked" or "cast":
                    // Marked or not: a null reference or a bad cast inside Kerf is Kerf's bug (the second review, S4).
                    Assert.Equal(KerfFaults.Fault, error.Code);
                    Assert.Contains("bug in Kerf", error.Message, StringComparison.Ordinal);
                    Assert.True(FaultCodes.Of(error));
                    break;
                default:
                    // Kerf's refusal it doesn't mark, an argument exception it doesn't mark (which may be a refusal: Kerf's
                    // upper layers refuse sizes so), and Swarf's own of any type: a failure Swarf doesn't expect, as before.
                    Assert.Equal(FaultCodes.OperationFailed, error.Code);
                    Assert.Contains("doesn't expect", error.Message, StringComparison.Ordinal);
                    break;
            }
        }
    }

    // ----- The box seam turns Kerf's marked refusal into an unknown box (the second review, S2), so the readers without a
    // catch of their own (the inspector's Size, the face on the bed, placing, the assistant's places, Expectation's sizes)
    // say "unknown" in their own words (C32), never a fault in Swarf.

    [Theory]
    [InlineData("refusal")]
    [InlineData("unwatched")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("refusal-unmarked")]
    [InlineData("swarf")]
    public void Kerfs_marked_refusal_of_a_box_is_an_unknown_box_and_anything_else_goes_on_as_thrown(string kind)
    {
        using (KerfSeam.Throwing("box", Thrower(kind)))
        {
            // A part of its own each time: a part's box is read once and kept.
            var part = new Box(10, 20, 30);
            switch (kind)
            {
                case "refusal" or "unwatched":
                {
                    var box = Boxes.Of(part);
                    Assert.False(box.IsKnown);
                    Assert.True(box.IsRefused);
                    Assert.Null(box.Known);
                    Assert.Equal(Boxes.RefusedWords, box.Words);
                    // Kerf's code after Swarf's words, never its words, which may be an exception's own text (D17); those
                    // stay in Fallback, for a detail.
                    Assert.Equal($"{Boxes.RefusedWords}. (Kerf: {box.Fallback!.Code.Value})", box.Said);
                    Assert.NotEmpty(box.Fallback.Message);
                    Assert.Equal(Boxes.Code, Assert.Throws<Refused>(() => box.Box).Code);
                    Assert.False(Boxes.Enclosure(new Box(1, 2, 3)).IsKnown);
                    if (kind == "unwatched")
                    {
                        Assert.Equal("geometry.conversion-inexact", box.Fallback?.Code.Value);
                    }

                    // A reader without a catch: Expectation's size of the shape is unknown, never thrown.
                    Part other = new Box(4, 5, 6);
                    var expect = Expectation.Of(other.Faces(), other);
                    Assert.Equal(new double[] { 0, 0, 0 }, expect.Shape!.Size);

                    // And the node's warning says Kerf refused the box, not that it isn't finite.
                    var warned = Evaluation.Evaluator.Bounded(new PartValue(new Box(7, 8, 9)));
                    var warning = Assert.Single(warned.Warnings, w => w.Code == Boxes.Code);
                    Assert.Equal(Boxes.RefusedWords + ".", warning.Message);
                    Assert.NotNull(warning.Detail);
                    break;
                }

                case "bug" or "bug-unmarked":
                    // A bug in Kerf is never an unknown size: it goes on, to be said as Kerf's where it is caught.
                    Assert.Equal(KerfThrew.Bug, KerfFaults.Threw(Assert.ThrowsAny<Exception>(() => Boxes.Of(part))));
                    break;
                case "refusal-unmarked":
                    // Kerf doesn't mark it: told only by its frames, so not the seam's to read as unknown; each catch sorts it.
                    Assert.IsType<InvalidOperationException>(Assert.ThrowsAny<Exception>(() => Boxes.Of(part)));
                    break;
                default:
                    Assert.Throws<InvalidOperationException>(() => Boxes.Of(part));
                    break;
            }
        }
    }

    // ----- Every closed path's catch around Kerf (SketchFaces.Nested, exported code) under the rule (the second review, S5).

    [Theory]
    [InlineData("refusal")]
    [InlineData("bug")]
    [InlineData("bug-unmarked")]
    [InlineData("refusal-unmarked")]
    [InlineData("argument-unmarked")]
    [InlineData("swarf")]
    [InlineData("swarf-other")]
    public async Task Every_closed_path_says_only_Kerfs_refusal_as_Kerf_failing_a_bug_as_Kerfs_and_Swarfs_own_as_thrown(string kind)
    {
        // A 20 mm square, its region and its four sides, worked out by Every region.
        var node = SketchNodes.Create(string.Join('\n', "line b (0, 0) (20, 0)", "line r (20, 0) (20, 20)", "line t (20, 20) (0, 20)", "line l (0, 20) (0, 0)",
            "coincident b.end r.start", "coincident r.end t.start", "coincident t.end l.start", "coincident l.end b.start"));
        var sketch = Assert.IsType<SketchValue>((await new Evaluation.Evaluator { Caches = false }.Evaluate(Graph.Of(node), TestContext.Current.CancellationToken))[node.Id]).Sketch;
        var curves = sketch.Faces().SelectMany(f => ((Kerf.Topology.Shape)f).Edges()).Select((e, i) => ($"e{i}", (Kerf.Topology.IShape)e)).ToList();
        Assert.Single(SketchFaces.Nested(sketch, curves).Faces());

        using (KerfSeam.Throwing("box", kind == "argument-unmarked" ? Kerf.Testing.Inside.Thrower.OutOfRange : Thrower(kind)))
        {
            switch (kind)
            {
                case "argument-unmarked":
                    // An argument exception Kerf doesn't mark: a refusal or a bug, which can't be told, so never said as Kerf
                    // failing there nor as Kerf's bug: on as thrown, to the evaluator's "Swarf or Kerf" (the third review, N1).
                    Assert.Throws<ArgumentOutOfRangeException>(() => SketchFaces.Nested(sketch, curves));
                    break;
                case "refusal":
                    // Kerf refused a box it read: the box is unknown, said in Swarf's words of an unknown box (C32).
                    var unknown = Assert.Throws<Refused>(() => SketchFaces.Nested(sketch, curves));
                    Assert.Equal(Boxes.Code, unknown.Code);
                    break;
                case "refusal-unmarked":
                    // Kerf's refusal, told by its frames: said as Kerf failing there, with a way round it, as before.
                    var refused = Assert.Throws<Refused>(() => SketchFaces.Nested(sketch, curves));
                    Assert.Equal(SketchFaces.Failed, refused.Code);
                    Assert.Contains("Kerf failed there", refused.Said, StringComparison.Ordinal);
                    break;
                case "bug" or "bug-unmarked":
                    // A bug in Kerf, never a refusal with a way round it.
                    var fault = Assert.Throws<KerfFaulted>(() => SketchFaces.Nested(sketch, curves));
                    Assert.Contains(fault.Diagnostics, d => d.Code.Value == KerfFaults.Fault);
                    break;
                case "swarf":
                    // Swarf's own, never said as Kerf failing: on as thrown, to the evaluator, which says it as unexpected.
                    Assert.Throws<InvalidOperationException>(() => SketchFaces.Nested(sketch, curves));
                    break;
                default:
                    Assert.Throws<KeyNotFoundException>(() => SketchFaces.Nested(sketch, curves));
                    break;
            }
        }
    }
}
