using System.Collections.Concurrent;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The one queue every fine volume measure goes through (Volumes): at most its workers measuring, newest asked first, a
/// solid nobody wants any more dropped before it is begun, a compound the sum of its parts, and what the app shows asking
/// without waiting and told when a figure lands. Solids here are thickenings of a bowl's turned face, made in a moment, each
/// with a face on an offset surface; where a test needs a measure to take its time, it gives its own solids a slow stand-in
/// (Volumes.StandIns), touching no other test's figures.
/// </summary>
public sealed class VolumesQueueTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The leaning bowl's turned face (Kerf's own bowl) thickened outwards by each thickness: solids with an offset face.
    private static List<Part> Skins(params double[] thicknesses)
    {
        static Kerf.Geometry.Point3D P(double x, double y) => new(x, y, 0);
        Kerf.Geometry.Point3D[] side = [P(20, 0), P(35, 10), P(30, 40), P(40, 60)];
        var outline = new Curve().Add([new Bezier(side), new Polyline(side[^1], P(0, 60), P(0, 0), side[0])]).Value;
        var bowl = Kerf.Modeling.Operations.Revolve(Kerf.Modeling.Operations.FillOutline(outline).Value, Axis3D.YAxis, Angle.FromDegrees(360)).Value;
        var turned = bowl.Faces().Single(f => f.GeometryKind == GeometryKind.Revolution);
        return [.. thicknesses.Select(t => Kerf.Modeling.Operations.Thicken([turned], t).Value)];
    }

    private static async Task Until(Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, $"{what} didn't happen within a minute.");
            await Task.Delay(20, Token);
        }
    }

    [Fact]
    public async Task Ten_quick_edits_keep_to_the_workers_and_never_begin_a_superseded_solid()
    {
        // Ten thicknesses one after another, as ten quick edits evaluate: each node's warm waits for its solid, and is cancelled
        // as the next edit supersedes it. Never more than the workers are measuring (whoever's), and a solid whose warm was
        // cancelled before it was begun is dropped, never measured later.
        // Each measure waits at a gate the test opens only once every edit is made, never on the clock: so a measure begun
        // can't land before its edit is superseded (a 400 ms sleep against a 60 ms window once did, on a loaded machine), the
        // workers stay busy with the first solids, and every later one but the last is superseded while still queued.
        var skins = Skins([.. Enumerable.Range(0, 10).Select(i => 1 + (0.1 * i))]);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        for (var i = 0; i < skins.Count; i++)
        {
            var figure = 1000.0 + i;
            Volumes.StandIns.Add(skins[i], () =>
            {
                gate.Task.Wait();
                return figure;
            });
        }

        var begun = new ConcurrentBag<Part>();
        var most = 0;
        void Began(Part part, int measuring)
        {
            begun.Add(part);
            int seen;
            while ((seen = Volatile.Read(ref most)) < measuring && Interlocked.CompareExchange(ref most, measuring, seen) != seen)
            {
            }
        }

        Volumes.Beginning += Began;
        try
        {
            var dropped = new List<Part>();
            Task last = Task.CompletedTask;
            for (var i = 0; i < skins.Count; i++)
            {
                var skin = skins[i];
                var cancel = new CancellationTokenSource();
                var warm = Task.Run(() => Volumes.Warm(skin, cancel.Token), Token);
                // The edit's solid asked for, queued or begun, before the next edit supersedes it.
                await Until(() => Volumes.StateOf(skin) is { Queued: true } or { Begun: true }, $"solid {i} asked for");
                if (i == skins.Count - 1)
                {
                    last = warm;
                    break;
                }

                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => warm);
                var (queued, isBegun, kept) = Volumes.StateOf(skin);
                Assert.False(queued, "a superseded solid nobody wants is left queued");
                Assert.False(kept, "a measure landed though its gate was shut");
                if (!isBegun)
                {
                    dropped.Add(skin);
                }
            }

            // Every edit made: the measures begun land, and then the last.
            gate.TrySetResult();
            await last.WaitAsync(TimeSpan.FromSeconds(60), Token);
            await Until(() => skins.All(s => !Volumes.StateOf(s).Begun), "the measures begun landing");
            TestContext.Current.TestOutputHelper?.WriteLine($"{begun.Count} begun, {dropped.Count} dropped, at most {most} at once, {Volumes.Workers} workers");
            Assert.InRange(most, 1, Volumes.Workers);
            // At most the workers' worth of the first nine were begun, so at least the rest were dropped.
            Assert.True(dropped.Count >= skins.Count - 1 - Volumes.Workers, $"{dropped.Count} dropped");
            // Dropped is gone from the queue: nothing asks for it again, so nothing can begin it later.
            Assert.All(dropped, d => Assert.Equal((false, false, false), Volumes.StateOf(d)));
            Assert.DoesNotContain(begun, b => dropped.Any(d => ReferenceEquals(d, b)));
            Assert.Equal(1009, Volumes.Shown(skins[^1])!.Value.Value);
        }
        finally
        {
            gate.TrySetResult();
            Volumes.Beginning -= Began;
        }
    }

    [Fact]
    public async Task A_waiter_on_a_partner_whose_asking_solid_is_collected_is_woken_and_measured_by_its_own()
    {
        // A caller asks through a solid made for the asking (OfShape's way: a new Part of a shape), and is cancelled; a second
        // waits on the same queued entry through a partner it holds. The asking solid is collected, so the queue drops the
        // entry before it is begun: the second waiter is woken with nothing, looks again by its own solid, and is measured.
        var skins = Skins([.. Enumerable.Range(0, Volumes.Workers).Select(i => 1.05 + (0.01 * i)), 1.33]);
        var busy = skins[..^1];
        var skin = skins[^1];
        // Held until the asking solid is gone, however long a busy machine takes over it: never for a time.
        using var gate = new ManualResetEventSlim();
        using var released = new Release(gate);
        foreach (var b in busy)
        {
            Volumes.StandIns.Add(b, () =>
            {
                gate.Wait(TimeSpan.FromSeconds(60));
                return 1;
            });
        }

        Volumes.StandIns.Add(skin, () => 55);
        var occupied = busy.Select(b => Task.Run(() => Volumes.Warm(b, Token), Token)).ToList();
        await Until(() => busy.All(b => Volumes.StateOf(b).Begun), "every worker busy");

        using var cancel = new CancellationTokenSource();
        var (first, asking) = AskThroughAPartOfItsOwn(skin.Shape, cancel.Token);
        await Until(() => Volumes.StateOf(skin).Queued, "the asking queued");
        var second = Task.Run(() => Volumes.Of(skin), Token);
        await Task.Delay(100, Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first!);
        first = null;
        for (var i = 0; i < 3 && asking.TryGetTarget(out _); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(asking.TryGetTarget(out _), "the asking solid wasn't collected");
        gate.Set();
        var figure = await second.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal(55, figure.Value);
        await Task.WhenAll(occupied).WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    // Opens the gate however the test ends, so a failure leaves no worker held.
    private sealed class Release(ManualResetEventSlim gate) : IDisposable
    {
        public void Dispose() => gate.Set();
    }

    // A wait through a part made for it alone, kept by nothing but the wait: its solid can be collected once the wait ends.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (Task? Wait, WeakReference<Part> Part) AskThroughAPartOfItsOwn(Kerf.Topology.Shape shape, CancellationToken token)
    {
        var part = new Part(shape);
        var weak = new WeakReference<Part>(part);
        return (Task.Run(() => Volumes.Warm(part, token), CancellationToken.None), weak);
    }

    [Fact]
    public async Task A_compound_is_the_sum_of_its_parts_and_asks_only_for_those_missing()
    {
        // Two solids measured (stand-ins: 10 and 20) shown together, as Shown.Combined makes a node's several shapes one: 30,
        // at once. With a third not yet measured, the compound is working until that one lands, and then the sum.
        var (a, b, c) = Skins(1, 1.5, 2) is [var x, var y, var z] ? (x, y, z) : throw new InvalidOperationException();
        Volumes.StandIns.Add(a, () => 10);
        Volumes.StandIns.Add(b, () => 20);
        Volumes.StandIns.Add(c, () =>
        {
            Thread.Sleep(300);
            return 40;
        });
        Volumes.Warm(a, Token);
        Volumes.Warm(b, Token);
        Assert.Equal(30, Volumes.Shown(new Part([a.Shape, b.Shape]))!.Value.Value);

        var both = new Part([a.Shape, c.Shape]);
        Assert.Equal(Volumes.Working, Volumes.Showing(both, f => f.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await Until(() => Volumes.Shown(both) is not null, "the compound's missing part landing");
        Assert.Equal(50, Volumes.Shown(both)!.Value.Value);
        Assert.True(Volumes.StateOf(c).Kept);
        // Held to the end: a solid let go of takes its kept figure and its stand-in with it, and would be measured afresh.
        GC.KeepAlive(a);
        GC.KeepAlive(b);
    }

    [Fact]
    public async Task What_the_app_shows_asks_without_waiting_and_a_landing_is_counted_in_the_store()
    {
        // A solid not yet measured: the app's summary says working and returns at once, never waiting (it asks); the measure
        // lands on a worker, and the store, told, counts it, so what showed working is drawn again.
        var store = new AppStore(a => a());
        var before = store.State.VolumesLanded;
        var skin = Skins(1.25)[0];
        Volumes.StandIns.Add(skin, () =>
        {
            Thread.Sleep(300 * Machine.Slower);
            return 77;
        });
        var waited = new ConcurrentBag<int>();
        void Waited(int thread) => waited.Add(thread);
        Volumes.Waiting += Waited;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.Equal($"solid, {Volumes.Working}", new Kerf.Swarf.Core.Values.PartValue(skin).Summary);
            Assert.True(clock.ElapsedMilliseconds < 250 * Machine.Slower, $"the summary took {clock.ElapsedMilliseconds} ms");
            Assert.DoesNotContain(Environment.CurrentManagedThreadId, waited);
            await Until(() => Volumes.Shown(skin) is not null, "the measure landing");
            Assert.Equal("solid, 77 mm³", new Kerf.Swarf.Core.Values.PartValue(skin).Summary);
            await Until(() => store.State.VolumesLanded > before, "the store hearing of it");
        }
        finally
        {
            Volumes.Waiting -= Waited;
        }
    }
}
