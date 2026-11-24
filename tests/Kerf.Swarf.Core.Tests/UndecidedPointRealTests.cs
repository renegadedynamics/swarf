using System.Reflection;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using Solid = Kerf.Topology.Solid;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Real undecided points, where Swarf asks Kerf. Kerf's classifier proves a line's crossings with B-spline faces within a
/// budget of patches a point (200,000); its own tests shrink that, on one thread, by an internal switch
/// (<c>SClassifier.s_pointBudget</c>), which these set to 1 by reflection: then a point near a tapped hole's thread can't be
/// decided, as Kerf 0.10.0 would say of a point grazing such a face. Everything here runs on the test's thread, the
/// evaluator too (<see cref="Evaluator.OneThread"/>), as the switch is the thread's own.
/// </summary>
public sealed class UndecidedPointRealTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Kerf's test switch: the patches one point's proofs may look at, on this thread; 0 is Kerf's own budget.
    private static readonly FieldInfo Budget = typeof(Kerf.Measurement.MeasureOperations).Assembly
        .GetType("Kerf.Engine.Classification.SClassifier")?.GetField("s_pointBudget", BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Kerf's classifier has no s_pointBudget: these tests need it (Kerf 0.10.0-offline.3).");

    private static T Starved<T>(Func<T> work)
    {
        Budget.SetValue(null, 1);
        try
        {
            return work();
        }
        finally
        {
            Budget.SetValue(null, 0);
        }
    }

    // A 20 × 20 × 5 plate, its top at z = 0, tapped M5 through at the origin (request 43's plate).
    private static Part Tapped() =>
        Threads.Tapped(new Part(Solid.MakeBox(20, 20, 5).Moved(new Location(new Vector3D(-10, -10, -5)))), [new Location()], "M5", 5, 0.8, 0.2, true, 0, null, false, true);

    [Fact]
    public void A_point_in_a_thread_s_groove_is_decided_by_Kerf_and_refused_where_Kerf_can_t_decide_it()
    {
        var tapped = Tapped();
        var point = new Point3D(0, 2.59, -3.84);
        Assert.False(Checks.Decided(q => tapped.IsInside(q), point)); // request 43: in the groove, outside the part
        var refused = Starved(() => Assert.Throws<Refused>(() => Checks.Decided(q => tapped.IsInside(q), point)));
        Assert.Equal(Checks.Undecided, refused.Code);
        Assert.Contains("(0, 2.59, -3.84)", refused.Said, StringComparison.Ordinal);
        Assert.NotNull(refused.Detail);

        // A distance from the plate to a box over the thread asks the same, and is refused as such.
        var over = Solid.MakeBox(1, 1, 1).Moved(new Location(new Vector3D(-0.5, 2, -4)));
        var far = Solid.MakeBox(1, 1, 1).Moved(new Location(new Vector3D(40, 0, 0)));
        var measured = Starved(() => Assert.Throws<Refused>(() => Checks.Distance(() => tapped.Shape.DistanceTo(over))));
        Assert.Equal(Checks.Undecided, measured.Code);
        Assert.True(Starved(() => Checks.Distance(() => tapped.Shape.DistanceTo(far))) > 1);
    }

    [Fact]
    public void A_second_thread_beside_the_first_is_refused_in_Swarfs_words()
    {
        var tapped = Tapped();
        var refused = Starved(() => Assert.Throws<Refused>(() =>
            Threads.Tapped(tapped, [new Location(new Vector3D(6, 0, 0))], "M5", 5, 0.8, 0.2, true, 0, null, false, true)));
        Assert.Equal(Checks.Undecided, refused.Code);
    }

    // A plate centred on the origin, its top at 2.5, tapped M5 at the origin; and a second node of the given kind on it.
    private static (Graph First, Graph Second, Node Last) Graphs(params (string, Argument)[] second)
    {
        var plate = Box(40, 20, 5);
        var tap = Node("op.hole", ("at", Vector(0, 0, 2.5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var next = Node("op.hole", [("target", Ref(tap)), .. second]);
        var tables = TableLibrary.Swarf.Shipped.ToSchematiqList();
        return (Linked(plate, tap) with { Tables = tables }, Linked(plate, tap, next) with { Tables = tables }, next);
    }

    // The second graph's last node, worked out starved, its tapped plate from the cache of a run made with Kerf's own
    // budget (the tapping itself classifies points of the thread's tool).
    private static Value Worked((Graph First, Graph Second, Node Last) graphs)
    {
        var evaluator = new Evaluator(scheduler: Evaluator.OneThread);
        Assert.IsType<PartValue>(evaluator.Evaluate(graphs.First, Token).GetAwaiter().GetResult()[graphs.First.Nodes[^1].Id]);
        return Starved(() => evaluator.Evaluate(graphs.Second, Token).GetAwaiter().GetResult()[graphs.Last.Id]);
    }

    // An undecided point said in Swarf's words, by Swarf's check or by Kerf's own failure explained: never a result.
    private static ErrorValue Undecided(Value value)
    {
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Contains(error.Code, new[] { Checks.Undecided, "measurement.classification-unknown", "modeling.classification-unknown" });
        Assert.NotEqual(Explain.General, error.Message);
        Assert.NotEqual("swarf.operation-failed", error.Code);
        return error;
    }

    [Theory]
    [InlineData("threaded")]
    [InlineData("nut")]
    [InlineData("counterbored")]
    public void A_Hole_beside_a_thread_where_Kerf_can_t_decide_a_point_is_the_node_s_error_in_Swarf_s_words(string kind)
    {
        (string, Argument)[] hole = kind switch
        {
            "threaded" => [("at", Vector(7, 0, 2.5)), ("kind", Choice("threaded")), ("thread", Choice("M5"))],
            "nut" => [("at", Vector(8, 0, 2.5)), ("kind", Choice("nut"))],
            _ => [("at", Vector(6, 0, 2.5)), ("kind", Choice("counterbored")), ("size", Choice("M3"))],
        };
        var worked = Worked(Graphs(hole));
        var error = Undecided(worked);
        Assert.NotNull(error.Try);
    }

    [Fact]
    public void The_exported_program_refuses_as_the_node_does()
    {
        // The program's own Checks, as exported: given the tapped plate and the point, starved, it refuses with the same
        // code and words as the app's.
        var (_, second, _) = Graphs(("at", Vector(7, 0, 2.5)), ("kind", Choice("threaded")), ("thread", Choice("M5")));
        var code = CSharpExport.Export(second);
        Assert.Contains("Checks.Decided(", code, StringComparison.Ordinal);
        var checks = ExportTests.Compile(code).GetType("Model")!.GetNestedType("Checks", BindingFlags.NonPublic | BindingFlags.Public)!;
        var decided = checks.GetMethod("Decided", BindingFlags.Public | BindingFlags.Static)!;
        var tapped = Tapped();
        var point = new Point3D(0, 2.59, -3.84);
        var thrown = Starved(() => Assert.Throws<TargetInvocationException>(() => decided.Invoke(null, [(Func<Point3D, bool>)(q => tapped.IsInside(q)), point])));
        var inner = thrown.InnerException!;
        Assert.Equal("Refused", inner.GetType().Name);
        var app = Starved(() => Assert.Throws<Refused>(() => Checks.Decided(q => tapped.IsInside(q), point)));
        Assert.Equal(app.Code, inner.GetType().GetProperty("Code")!.GetValue(inner));
        Assert.Equal(app.Said, inner.GetType().GetProperty("Said")!.GetValue(inner));
    }
}
