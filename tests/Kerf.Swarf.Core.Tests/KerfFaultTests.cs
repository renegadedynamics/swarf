using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A bug in Kerf said as one (C10; Kerf 0.10.0-offline.14, its decision 12304): a failure holding <c>engine.fault</c> is
/// never put down to the maker's size, and where the fault came in a step after the size asked, the size asked's own
/// failure is said first, then the notice, then the fault, each once, in the detail every place that shows an error shows.
/// No input is known to make Kerf fault, so the faults here are Kerf's own diagnostic of a planted exception
/// (<c>Diagnostic.FromException</c>), and the words of the failures around them are Kerf's composer's.
/// </summary>
public sealed class KerfFaultTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Error(string code, string words) => Diagnostic.Error(new DiagnosticCode(code), words);

    // A fault as Kerf gives it: engine.fault, from an exception of a bug's kind.
    private static Diagnostic Fault() => Diagnostic.FromException(new NullReferenceException("planted in a test"));

    private const string Own = "The corner at (10, 0, 0) can't be filleted with a radius of 1E-09: its arc would be 1.57E-09 long, shorter than the tolerance of 1E-06.";
    private const string Notice = "While trying a larger radius (2E-06) at the corner at (10, 0, 0), the kernel met a fault (a bug); its details follow.";

    private static int Count(string text, string part) => (text.Length - text.Replace(part, "", StringComparison.Ordinal).Length) / part.Length;

    [Fact]
    public void Kerfs_fault_is_its_code()
    {
        // The code Swarf reads is the one Kerf gives a bug's exception, so planting one here is what Kerf would send.
        Assert.Equal(KerfFaults.Fault, Fault().Code.Value);
        Assert.True(Diagnostic.IsKernelBug(new NullReferenceException()));
    }

    [Fact]
    public void A_fault_after_the_radius_asked_is_said_after_its_own_failure_in_order_and_once()
    {
        var fault = Fault();
        var corner = Kerf.Topology.Vertex.Make(10, 0, 0).AsShape();
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", Own), Error("modeling.fillet-interrupted", Notice).WithShapes([corner]), fault]);

        // The size asked's own failure is the error: its code, and its words first.
        Assert.Equal("modeling.fillet-failed", kerf.Code);
        Assert.Equal($"{Own} {Notice} {fault.Message}", kerf.Detail);
        Assert.Equal(1, Count(kerf.Detail!, fault.Message));
        // The notice's corner was only being tried, so it isn't where the failure is.
        Assert.Empty(kerf.Where);

        var said = Explain.Error("sketch.round-corners", "Round corners", null, kerf);
        Assert.StartsWith("Kerf couldn't build this rounding. While this was looked into further, Kerf met a fault of its own, a bug in Kerf", said.Message, StringComparison.Ordinal);
        Assert.Equal("Please report it, with the file: Kerf's words below are for the report.", said.Try);
        Assert.Equal(kerf.Detail, said.Detail);
    }

    [Fact]
    public void A_fault_in_the_size_asked_is_the_failure_and_never_says_to_try_a_smaller_size()
    {
        var fault = Fault();
        var own = "The corner at (10, 0, 0) can't be filleted with a radius of 2: a step of the fillet failed through a fault in the kernel (a bug); its details follow.";
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", own), fault]);
        Assert.Equal($"{own} {fault.Message}", kerf.Detail);

        // A 3D fillet's row would say "try a smaller size"; a fault is said as Kerf's, for any operation.
        foreach (var (operation, display, noun) in new[] { ("op.fillet", "Fillet", "fillet"), ("op.chamfer", "Chamfer", "chamfer"), ("sketch.round-corners", "Round corners", "rounding"), ("op.shell", "Shell", "shell") })
        {
            var said = Explain.Error(operation, display, null, kerf);
            Assert.Equal($"Kerf couldn't build this {noun}: it met a fault of its own, a bug in Kerf, not a problem with your model.", said.Message);
            Assert.StartsWith("Please report it, with the file", said.Try, StringComparison.Ordinal);
            Assert.DoesNotContain("smaller", said.Message + said.Try, StringComparison.OrdinalIgnoreCase);
        }

        // Kerf's fault alone, from any operation, the same.
        var bare = Explain.Error("op.loft", "Loft", null, ErrorValue.From(fault));
        Assert.Equal("Kerf couldn't build this loft: it met a fault of its own, a bug in Kerf, not a problem with your model.", bare.Message);
        Assert.Equal(fault.Message, bare.Detail);
    }

    [Fact]
    public void The_kernels_composed_failure_keeps_its_own_code_first_and_its_places_alone()
    {
        // The kernel's 2D fillet and chamfer compose theirs alike, with fillet.interrupted; Swarf meets them only through
        // Kerf.Modeling's 2D chamfer, which it doesn't call, so this is any way in.
        var fault = Fault();
        var corner = Kerf.Topology.Vertex.Make(0, 0, 0).AsShape();
        var tried = Kerf.Topology.Vertex.Make(10, 0, 0).AsShape();
        var own = "A fillet of radius 1E-09 couldn't be built at the corner at (0, 0, 0): the kernel's 2D fillet and chamfer builder failed there without saying why.";
        var kerf = ErrorValue.From([Error("fillet.failed", own).WithShapes([corner]),
                                    Error("fillet.interrupted", "While trying a larger size (a fillet of radius 1E-07) at the corner at (10, 0, 0), the kernel met a fault (a bug); its details follow.").WithShapes([tried]),
                                    fault]);
        Assert.Equal("fillet.failed", kerf.Code);
        Assert.StartsWith(own + " While trying a larger size", kerf.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, kerf.Detail, StringComparison.Ordinal);
        Assert.Equal("a corner at (0, 0, 0)", Assert.Single(kerf.Where).Description);
    }

    [Fact]
    public void A_failure_with_no_fault_is_said_as_it_always_was()
    {
        // A 3D fillet too large: Kerf's entries after the first name its edges and carry its figure, said by the table.
        var kerf = ErrorValue.From([Error("modeling.fillet-failed", "The fillet failed."), Error("fillet.too-large", "Too large.")]);
        Assert.Equal("The fillet failed.", kerf.Detail);
        var said = Explain.Error("op.fillet", "Fillet", null, kerf);
        Assert.Contains("is too large for", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bug", said.Message + said.Try, StringComparison.Ordinal);
    }

    // ----- Swarf's own search for a chamfer that fits

    private static Node Chamfer(Node box, double length, double second) =>
        Node("op.chamfer", ("edges", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()")), ("kind", Choice("two-lengths")),
             ("length", Mm(length)), ("face", Select("select.faces", Ref(box), ".GroupBy(Axis.Z).Last()")), ("second", Mm(second)));

    private static async Task<(ErrorValue Error, int Builds)> Planted(Func<int, Kerf.Result<Kerf.Modeling.Part>, Kerf.Result<Kerf.Modeling.Part>> plant)
    {
        var builds = 0;
        FeatureDepth.Probing.Value = new FeatureDepth.Probe { Chamfer = built => plant(++builds, built) };
        try
        {
            var box = Box(20, 20, 20);
            var chamfer = Chamfer(box, 2, 25);
            var value = (await new Evaluator().Evaluate(Graph.Of(box, chamfer), Token))[chamfer.Id];
            return (Assert.IsType<ErrorValue>(value), builds);
        }
        finally
        {
            FeatureDepth.Probing.Value = null;
        }
    }

    [Fact]
    public async Task A_chamfer_that_faults_is_never_searched_for_a_figure_that_fits()
    {
        // Without a fault, the Second length too long is said with the most that fits, found by trying.
        var (plain, tries) = await Planted((_, built) => built);
        Assert.StartsWith("The Second length, 25 mm, is too long", plain.Message, StringComparison.Ordinal);
        Assert.True(tries > 2);

        // The chamfer asked faulting is Kerf's bug, not a figure too long, and nothing is tried.
        var fault = Fault();
        var (faulted, builds) = await Planted((n, built) => Kerf.Result<Kerf.Modeling.Part>.Failure([fault]));
        Assert.Equal(1, builds);
        Assert.Equal(KerfFaults.Fault, faulted.Code);
        Assert.Equal("Kerf couldn't build this chamfer: it met a fault of its own, a bug in Kerf, not a problem with your model.", faulted.Message);
    }

    [Fact]
    public async Task A_fault_while_searching_ends_the_search_and_is_said_after_the_chamfers_own_failure()
    {
        var fault = Fault();
        var (error, builds) = await Planted((n, built) => n == 3 ? Kerf.Result<Kerf.Modeling.Part>.Failure([fault]) : built);
        Assert.Equal(3, builds);
        // The chamfer asked's own failure first (Kerf's), then Swarf's notice of the trial, then the fault, once.
        Assert.Equal("modeling.chamfer-failed", error.Code);
        Assert.Contains(" While Swarf tried a chamfer of ", error.Detail, StringComparison.Ordinal);
        Assert.EndsWith(fault.Message, error.Detail, StringComparison.Ordinal);
        Assert.Equal(1, Count(error.Detail!, fault.Message));
        Assert.True(error.Detail!.IndexOf("While Swarf tried", StringComparison.Ordinal) > 0);
        // Kerf's own failure of 2 and 25, said by both figures: Kerf's limit is of whichever length it found too large.
        Assert.StartsWith("A chamfer with lengths of 2 mm and 25 mm is too large for its edge (edge 9). While this was looked into further, Kerf met a fault of its own, a bug in Kerf",
                          error.Message, StringComparison.Ordinal);
        Assert.Equal("Make the lengths smaller: each must fit on the face it is measured along. Kerf's words below say which is too large. And report Kerf's fault, with the file.", error.Try);
        Assert.DoesNotContain("most that fits is", error.Message, StringComparison.Ordinal);
    }
}
