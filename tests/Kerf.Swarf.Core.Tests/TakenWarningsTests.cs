using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The one way a surface outside a node calls Kerf's measuring (<see cref="KerfWarnings.Taken{T}"/>): what Kerf gave on the
/// results it went on with, and what a volume it reads carries, is given back to say, each once; inside a node's work, or
/// another surface's taking, nothing is given and the outer scope has it, once. A node's work never inherits another's scope
/// (<see cref="KerfWarnings.ForNode"/>); a node says what its value's objects carry that no node said before it
/// (<see cref="KerfWarnings.Carried"/>), and a threaded hole's seeded figure keeps its measure's warnings.
/// </summary>
public sealed class TakenWarningsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Warning(string words) => Diagnostic.Warning(new DiagnosticCode("measurement.surface-test"), words);

    // Text in a family no machine has, which falls back, warning: Kerf's own warning on its result and its object.
    private static ModelTextOptions NoSuchFamily { get; } = new() { Font = "No Such Family For Swarf's Tests" };

    // A real warning of Kerf's on a result the work goes on with (from Kerf 0.11 there is no capture for Kerf to raise into).
    private static void RaiseAsKerfDoes() => _ = Warned.Kept(Kerf.Modeling.Text.Make("A", 10, NoSuchFamily)).Value;

    private static Task<Value> InNode(Func<Value> work) => Task.Run(() => KerfWarnings.Around(work), Token);

    [Fact]
    public void Outside_a_node_a_taking_gives_what_Kerf_raised_in_it()
    {
        var taken = KerfWarnings.Taken(() =>
        {
            RaiseAsKerfDoes();
            return 7;
        });

        Assert.Equal(7, taken.Value);
        Assert.NotEmpty(taken.Warnings);
        var said = KerfWarnings.Said(taken.Warnings, "measure");
        Assert.All(said, n => Assert.NotNull(n.Detail)); // Kerf's words kept as the detail, never dropped
    }

    [Fact]
    public async Task Inside_a_node_a_taking_gives_nothing_and_the_node_says_it_once()
    {
        var given = new List<Diagnostic>();
        var value = await InNode(() =>
        {
            var taken = KerfWarnings.Taken(() =>
            {
                RaiseAsKerfDoes();
                return 0;
            });
            given.AddRange(taken.Warnings);
            return new NumberValue(1, Dimension.None);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);

        Assert.Empty(given);
        var outside = KerfWarnings.Taken(() =>
        {
            RaiseAsKerfDoes();
            return 0;
        });
        Assert.Equal(KerfWarnings.Said(outside.Warnings, "measure").Count, value.Warnings.Count);
        Assert.All(value.Warnings, w => Assert.Equal(1, w.Count));
    }

    [Fact]
    public void A_taking_within_a_taking_gives_nothing_and_the_outer_has_it_once()
    {
        IReadOnlyList<Diagnostic>? inner = null;
        using (KerfSeam.Raising(Warning("Raised in the inner taking.")))
        {
            var outer = KerfWarnings.Taken(() => inner = KerfWarnings.Taken(() => 1).Warnings);
            Assert.Empty(inner!);
            // The outer raises its own too (the seam raises in every taking): one warning, said once.
            Assert.Equal(["Raised in the inner taking."], KerfWarnings.Said(outer.Warnings, "measure").Select(n => n.Detail));
        }
    }

    [Fact]
    public void A_volume_read_in_a_taking_gives_its_figures_warnings_once_however_often_it_is_read()
    {
        Part box = new Box(13.41, 7.4, 3.6);
        Volumes.Warns.Add(box, [Warning("The box's volume warned in a taking.")]);
        var taken = KerfWarnings.Taken(() => Volumes.Of(box).Value + Volumes.Of(box).Value + (Volumes.Shown(box)?.Value ?? 0));
        Assert.Equal(["The box's volume warned in a taking."], KerfWarnings.Said(taken.Warnings, "measure", "volume").Select(n => n.Detail));
        Assert.Equal("Kerf warns about this volume.", KerfWarnings.Said(taken.Warnings, "measure", "volume")[0].Message);
    }

    [Fact]
    public void Measured_in_place_in_a_taking_the_figures_warning_is_said_once()
    {
        Part box = new Box(13.42, 7.5, 3.7);
        Volumes.Warns.Add(box, [Warning("The in-place measure warned in a taking.")]);
        Volumes.InPlace.Value = true;
        try
        {
            var taken = KerfWarnings.Taken(() => Volumes.Of(box));
            Assert.Equal(["The in-place measure warned in a taking."], taken.Value.Warnings.Select(w => w.Message));
            Assert.Equal(["The in-place measure warned in a taking."], KerfWarnings.Said(taken.Warnings, "measure").Select(n => n.Detail));
        }
        finally
        {
            Volumes.InPlace.Value = false;
        }
    }

    [Fact]
    public async Task A_volume_read_in_a_node_gives_the_node_nothing()
    {
        Part box = new Box(13.43, 7.6, 3.8);
        Volumes.Warns.Add(box, [Warning("Read in a node, said by none.")]);
        _ = Volumes.Of(box); // measured once, outside
        var value = await InNode(() =>
        {
            _ = KerfWarnings.Taken(() => Volumes.Of(box));
            return new PartValue(box);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public void A_nodes_work_sets_aside_a_scope_it_would_inherit_and_says_it_in_tests()
    {
        var told = new List<string>();
        Kerf.Swarf.TestSupport.InheritedScopeGuard.Expecting.Value = told; // this test means it: recorded, not failed
        try
        {
            Value? inner = null;
            var outer = KerfWarnings.Around(() =>
            {
                inner = KerfWarnings.ForNode(() =>
                {
                    Warned.Relay?.Invoke([Warning("Said by the node alone.")]);
                    return new NumberValue(1, Dimension.None);
                });
                return new NumberValue(0, Dimension.None);
            });

            Assert.Single(told); // loud in a test
            Assert.Equal(["Said by the node alone."], inner!.Warnings.Select(w => w.Detail)); // the node's own, once
            Assert.Empty(outer.Warnings); // the starter's scope took none of what the node kept
        }
        finally
        {
            Kerf.Swarf.TestSupport.InheritedScopeGuard.Expecting.Value = null;
        }

        Assert.IsType<NumberValue>(KerfWarnings.ForNode(() => new NumberValue(1, Dimension.None)));
    }

    [Fact]
    public void Armed_for_every_test_a_node_begun_inside_a_scope_it_did_not_expect_fails_the_test()
    {
        // As every other test runs: nothing expected, so the guard throws, naming the test, before the node's scope opens.
        var failed = Assert.Throws<InheritedScopeException>(() => KerfWarnings.Around(() => KerfWarnings.ForNode(() => new NumberValue(1, Dimension.None))));
        Assert.Contains(nameof(Armed_for_every_test_a_node_begun_inside_a_scope_it_did_not_expect_fails_the_test), failed.Message, StringComparison.Ordinal);

        // Recorded for the run's end too, where a catch could have hidden it: this test meant it, so it takes its own back.
        var mine = Assert.Single(Kerf.Swarf.TestSupport.InheritedScopeGuard.Violations, v => v.Value == failed.Message);
        Assert.True(Kerf.Swarf.TestSupport.InheritedScopeGuard.Violations.TryRemove(mine.Key, out _));
    }

    // A box whose volume's measure warns, by a rule on this flow (Volumes.WarnsWhen), so the node that makes it says it.
    private static Node WarnedBox(double length, string words)
    {
        Volumes.WarnsWhen.Value = (shape => shape.Bounds().Value is var b && !b.IsEmpty && Math.Abs(b.Size.X - length) < 1e-9, [Warning(words)]);
        return Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", new Literal(new NumberValue(length, Dimension.Length))));
    }

    [Theory]
    [InlineData(true, 13.51)] // the browser's one thread: the computation runs inline, in the starter's flow
    [InlineData(false, 13.52)] // the desktop's: a task, which carries the starter's flow
    public async Task An_evaluation_started_inside_a_nodes_scope_says_its_warnings_once_as_its_own(bool oneThread, double length)
    {
        var words = $"The box's measure warned ({oneThread}, in a scope).";
        var box = WarnedBox(length, words);
        var told = new List<string>();
        Kerf.Swarf.TestSupport.InheritedScopeGuard.Expecting.Value = told; // this test means it: recorded, not failed
        try
        {
            IReadOnlyDictionary<NodeId, Value>? results = null;
            var starter = await Task.Run(() => KerfWarnings.Around(() =>
            {
                results = new Evaluator(scheduler: oneThread ? Evaluator.OneThread : null).Evaluate(Graph.Of(box), Token).GetAwaiter().GetResult();
                return new NumberValue(0, Dimension.None);
            }), Token).WaitAsync(TimeSpan.FromSeconds(60), Token);

            var made = Assert.IsType<PartValue>(results![box.Id]); // no error: the maker's result stands
            var said = Assert.Single(made.Warnings, w => w.Detail == words);
            Assert.Equal(1, said.Count);
            Assert.Empty(starter.Warnings); // the starter took none of the node's
            Assert.NotEmpty(told); // and in a test it was loud
        }
        finally
        {
            Kerf.Swarf.TestSupport.InheritedScopeGuard.Expecting.Value = null;
        }
    }

    [Theory]
    [InlineData(true, 13.53)]
    [InlineData(false, 13.54)]
    public async Task An_evaluation_started_off_the_apps_thread_says_its_warnings_once_as_its_own(bool oneThread, double length)
    {
        var words = $"The box's measure warned ({oneThread}, off the app's thread).";
        var box = WarnedBox(length, words);
        var results = await Task.Run(() =>
            new Evaluator(scheduler: oneThread ? Evaluator.OneThread : null).Evaluate(Graph.Of(box), Token).GetAwaiter().GetResult(), Token)
            .WaitAsync(TimeSpan.FromSeconds(60), Token);

        var made = Assert.IsType<PartValue>(results[box.Id]);
        Assert.Equal(1, Assert.Single(made.Warnings, w => w.Detail == words).Count);
    }

    [Fact]
    public void A_repeat_is_said_once_counted_naming_every_place_it_arose()
    {
        var first = Warning("Unable to clean the pieces.");
        var second = Warning("Unable to clean the pieces."); // a second raise, of another Boolean
        var said = Assert.Single(KerfWarnings.Said([(first, "lid and box"), (second, "peg and box"), (first, "lid and box")], "measure", "fit check"));
        Assert.Equal(2, said.Count); // two raises; the first read twice is still one
        Assert.Equal(["lid and box", "peg and box"], said.Where.Select(p => p.Description));
        Assert.Equal("Kerf warns about this fit check. (2 times) Where: lid and box; peg and box. Kerf: Unable to clean the pieces.", said.Text);
    }

    [Fact]
    public async Task A_seeded_figure_keeps_its_measures_warnings_and_the_node_still_says_them()
    {
        Part box = new Box(13.44, 7.7, 3.9);
        Volumes.Warns.Add(box, [Warning("The seeded measure warned.")]);
        var value = await InNode(() =>
        {
            var volume = box.Volume;
            Volumes.Seed(box, volume);
            return new PartValue(box);
        }).WaitAsync(TimeSpan.FromSeconds(60), Token);

        Assert.Equal(["The seeded measure warned."], value.Warnings.Select(w => w.Detail));
        Assert.Equal(["The seeded measure warned."], Volumes.Of(box).Warnings.Select(w => w.Message));
    }

    [Fact]
    public async Task A_node_says_what_its_values_objects_carry_and_a_node_after_it_doesnt_say_it_again()
    {
        // From Kerf 0.11 an object carries its step's warnings and its inputs' (decision 3032): the node that made it says
        // them, and a node that only passes it on (a Move after it) says nothing of them.
        Sketch made = new Kerf.Modeling.Text("A", 10, NoSuchFamily);
        Assert.NotEmpty(made.Warnings);
        var first = await InNode(() => new SketchValue(made)).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Equal(made.Warnings.Length, first.Warnings.Sum(w => w.Count));

        var moved = made.Moved(Kerf.Topology.Placement.Translation(new Kerf.Geometry.Vector3D(5, 0, 0)));
        var after = await InNode(() => new SketchValue(moved)).WaitAsync(TimeSpan.FromSeconds(60), Token);
        Assert.Equal(made.Warnings.Length, moved.Warnings.Length); // the copy carries them
        Assert.Empty(after.Warnings);                               // but they were said already
    }

    [Fact]
    public void A_figure_with_warnings_is_marked_where_it_is_said()
    {
        var figure = new Volumes.Figure(12, true) { Warnings = [Warning("w")] };
        Assert.Equal("12 mm³ (Kerf warned)", figure.Said("12 mm³"));
        Assert.Equal("12 mm³ (unconfirmed; Kerf warned)", (figure with { Confirmed = false }).Said("12 mm³"));
        Assert.Equal("12 mm³", new Volumes.Figure(12, true).Said("12 mm³"));
    }
}
