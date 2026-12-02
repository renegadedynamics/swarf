using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Speed, measured for the budgets the owner will set (roadmap, "The tests a reviewer would run"): a rebuild of a model of
/// 103 steps after an early edit, and opening the NASA wing's 54 MB STEP file. Off unless asked for, with
/// <c>SWARF_SPEED=1</c>; each figure is the median and the spread of five runs, with the machine's load at each, written
/// to the test's output as a line beginning "SPEED". Nothing is asserted: no budget is set yet. The wing is read from
/// <c>SWARF_WING_STEP</c>, and is skipped, saying so, where that isn't given or isn't there. The orbit's figure is the
/// viewer's own (<c>OrbitSpeedTests</c>, in the viewer's tests).
/// </summary>
public sealed class SpeedTests
{
    public const string Switch = "SWARF_SPEED";
    public const string WingSwitch = "SWARF_WING_STEP";
    private const int Runs = 5;

    [DllImport("libc", EntryPoint = "getloadavg")]
    private static extern int GetLoadAverage([Out] double[] loads, int count);

    private static string Load()
    {
        try
        {
            var loads = new double[1];
            return GetLoadAverage(loads, 1) == 1 ? loads[0].ToString("0.0", CultureInfo.InvariantCulture) : "n/a";
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return "n/a";
        }
    }

    internal static bool On => Environment.GetEnvironmentVariable(Switch) == "1";

    /// <summary>Why a measure is skipped when not asked for: said as a skip, never shown as a pass.</summary>
    internal const string Off = "Set SWARF_SPEED=1 to measure Swarf's speed (it takes minutes, and reports figures without asserting).";

    private static string Ms(double x) => x.ToString("0", CultureInfo.InvariantCulture);

    /// <summary>Five runs of <paramref name="run"/>, which times what it measures itself, written as one line.</summary>
    private static async Task Measure(string what, Func<Task<double>> run, string? note = null)
    {
        var times = new List<double>();
        var loads = new List<string>();
        for (var i = 0; i < Runs; i++)
        {
            loads.Add(Load());
            times.Add(await run());
        }

        var sorted = times.Order().ToList();
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"SPEED | {what} | median {Ms(sorted[Runs / 2])} ms | {Ms(sorted[0])} to {Ms(sorted[^1])} ms over {Runs} runs | load {string.Join(", ", loads)}" +
            (note is null ? "" : $" | {note}"));
    }

    [Fact]
    public async Task A_model_of_103_steps_rebuilt()
    {
        if (!On)
        {
            Assert.Skip(Off);
        }

        var token = TestContext.Current.CancellationToken;
        var model = new Bin(5, 5);
        var built = await Selectors.Filled(model.Build(model.Start), new Evaluator(), token);

        // Built cold, as on opening the file.
        await Measure($"{model.Name}: built from nothing ({built.Nodes.Count} steps)", async () =>
        {
            var clock = Stopwatch.StartNew();
            await new Evaluator().Evaluate(built, token);
            return clock.Elapsed.TotalMilliseconds;
        });

        // An early edit, the base's corners' radius, with everything before it known: what the maker waits for.
        var edited = model.Edits().First();
        var after = edited.Apply(built);
        await Measure($"{model.Name}: rebuilt after an early edit ({edited.Label})", async () =>
        {
            var evaluator = new Evaluator();
            await evaluator.Evaluate(built, token);
            var clock = Stopwatch.StartNew();
            await evaluator.Evaluate(after, token);
            return clock.Elapsed.TotalMilliseconds;
        });
    }

    [Fact]
    public async Task The_wing_opened()
    {
        if (!On)
        {
            Assert.Skip(Off);
        }

        var output = TestContext.Current.TestOutputHelper!;
        if (Environment.GetEnvironmentVariable(WingSwitch) is not { Length: > 0 } path || !File.Exists(path))
        {
            output.WriteLine($"SPEED | the wing | not measured: {WingSwitch} doesn't name a file here");
            Assert.Skip($"Set {WingSwitch} to the NASA wing's STEP file (LH WING-AS BUILT MODEL SCALE.stp, 54 MB) to measure opening it.");
            return; // Assert.Skip ends the test; the compiler doesn't know it does
        }

        var token = TestContext.Current.CancellationToken;
        var file = new FileValue(Path.GetFileName(path), "", new FileInfo(path).Length);
        Value? read = null;
        await Measure($"the wing read ({(new FileInfo(path).Length / 1e6).ToString("0.0", CultureInfo.InvariantCulture)} MB STEP: the bytes, then Kerf's reader)", () =>
        {
            var clock = Stopwatch.StartNew();
            var bytes = File.ReadAllBytes(path);
            read = StepImport.Read(file, bytes, token);
            return Task.FromResult(clock.Elapsed.TotalMilliseconds);
        });

        Assert.True(read is PartValue, $"The wing didn't read: {read}");
        var part = ((PartValue)read!).Part;
        await Measure($"the wing meshed for the view ({part.Solids().Count} solids, {part.Faces().Count} faces)", () =>
        {
            var clock = Stopwatch.StartNew();
            _ = SceneItem.FromShape("wing", part);
            return Task.FromResult(clock.Elapsed.TotalMilliseconds);
        });
    }
}
