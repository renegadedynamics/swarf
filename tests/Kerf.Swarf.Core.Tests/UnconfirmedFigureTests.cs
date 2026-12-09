using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A volume or an area Kerf can't confirm (its <c>measurement.unconfirmed</c>: a face whose figures finer integrations
/// don't agree with, or whose boundary can't be read) is shown, marked unconfirmed, with Kerf's words of why, never as
/// confirmed and never as a refusal of the solid (C30). NIST's CTC-02 in its AP203 file with PMI has such a face (369,
/// confirmed to 1e-5, not 1e-6), and Swarf refused the whole file as one that "couldn't be read". No shape made in Kerf
/// reaches it on demand (Kerf's own operations check their volumes, and refuse first), so Kerf's own switch for its tests is
/// set, as Kerf's tests set it: every confirmation on this thread fails, so nothing is confirmed, even coarser. The real
/// file is read by <c>OutsideStepFileTests</c> in Kerf.Swarf.Assist.Tests, given SWARF_NIST_STEP.
/// </summary>
public sealed class UnconfirmedFigureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Unconfirmable(Action action) => Kerf.Swarf.Tests.KerfConfirmsNothing.While(() => OnApp(action));

    // Whether this thread is, just now, the app's: set only while the test itself asks, as the app would. A thread's id
    // can't say so: the test runs on a pool thread, and once it awaits, the measure it started may run on that same
    // thread, with that same id, and be taken for the app (it failed so, once, under the thread sweep).
    [ThreadStatic] private static bool asApp;

    private static T OnApp<T>(Func<T> asked)
    {
        var was = asApp;
        asApp = true;
        try
        {
            return asked();
        }
        finally
        {
            asApp = was;
        }
    }

    private static void OnApp(Action asked) => OnApp(() => { asked(); return 0; });

    private static Diagnostic Doubt(Volumes.Figure figure)
    {
        var doubt = Assert.Single(figure.Warnings);
        Assert.True(Volumes.IsDoubt(doubt));
        Assert.Contains("couldn't be confirmed to", doubt.Message, StringComparison.Ordinal); // Kerf's own words
        return doubt;
    }

    private static double ValueOf(Diagnostic d, string name) => d.TryGetValue(name, out var v) ? v : double.NaN;

    [Fact]
    public void A_volume_and_an_area_Kerf_cant_confirm_are_shown_unconfirmed_with_Kerfs_words()
    {
        Part box = new Box(10, 20, 30);
        Volumes.Figure volume = default, area = default;
        Unconfirmable(() => (volume, area) = (Volumes.Of(box), Volumes.AreaOf(box)));

        // Kerf's fixed rule is exact on flat faces; nothing confirmed it, so it is said so.
        Assert.Equal(6000, volume.Value, 1e-6);
        Assert.False(volume.Confirmed);
        Assert.Equal("6000 mm³ (unconfirmed)", volume.Said("6000 mm³"));
        var doubt = Doubt(volume);
        Assert.Equal(1e-6, ValueOf(doubt, "asked"));
        Assert.Equal(0, ValueOf(doubt, "confirmed"));
        Assert.Equal(3, ValueOf(doubt, "dimension"));

        Assert.Equal(2200, area.Value, 1e-6);
        Assert.False(area.Confirmed);
        Assert.Equal(2, ValueOf(Doubt(area), "dimension"));

        // Kept with the figure: read again, where Kerf would confirm, it is the same unconfirmed figure, with its words.
        Assert.False(Volumes.Of(box).Confirmed);
        Assert.False(Volumes.AreaOf(box).Confirmed);

        // Said in Swarf's words, Kerf's as the detail.
        var said = Assert.Single(KerfWarnings.Said(volume.Warnings, "measure", "volume"));
        Assert.Equal("measurement.accuracy-unconfirmed", said.Code);
        Assert.Equal("Kerf couldn't confirm this volume to 1 part in 1,000,000, so it is shown unconfirmed: Kerf confirms it to no precision, and the figure is its fixed rule's, " +
                     "which can be several per cent out on a curved face.", said.Message);
        Assert.Contains("couldn't be confirmed to", said.Detail, StringComparison.Ordinal);
        Assert.StartsWith("Kerf couldn't confirm this area to 1 part in 1,000,000", Assert.Single(KerfWarnings.Said(area.Warnings, "measure", "area")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_compound_Kerf_cant_confirm_is_Kerfs_own_sum_made_piece_by_piece()
    {
        // Kerf's volume of a compound adds its solids' and shells' alone (CompoundExtensions.VolumeOf): a loose face adds
        // nothing. Integrated whole, coarser, the box and the face read 660.71 "(unconfirmed)", where Kerf says 1000.
        var face = (Kerf.Topology.Shape)new Box(2, 3, 4).Translated(new Kerf.Geometry.Vector3D(20, 0, 0)).Faces().First();
        var box = (Kerf.Topology.Shape)new Box(10, 10, 10).Shape;
        var other = (Kerf.Topology.Shape)new Box(1, 2, 3).Translated(new Kerf.Geometry.Vector3D(-20, 0, 0)).Shape;
        var part = new Part([box, face, other]);
        Volumes.Figure volume = default, area = default;
        Unconfirmable(() => (volume, area) = (Volumes.Of(part), Volumes.AreaOf(part)));
        // Kerf's usual figure read after, not before: from Kerf 0.11.0 a solid keeps the volume measured once (its decision
        // 55101), so one confirmed first would be what the unconfirmable measure reads.
        var usual = part.Volume;
        Assert.Equal(1006, usual, 1e-9);

        Assert.Equal(usual, volume.Value, 1e-9);
        Assert.False(volume.Confirmed);
        // One doubt for each piece Kerf couldn't confirm: the two boxes, not the face.
        Assert.Equal(2, volume.Warnings.Count(Volumes.IsDoubt));
        Assert.Equal(part.Area, area.Value, 1e-9);
        Assert.Equal(3, area.Warnings.Count(Volumes.IsDoubt)); // every face counts to an area
    }

    // Asks until the app's reading gives a figure, within half a minute.
    private static async Task<Volumes.Figure> Landed(Func<Volumes.Figure?> shown)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            if (OnApp(shown) is { } figure)
            {
                return figure;
            }

            Assert.True(DateTime.UtcNow < deadline, "the figure never landed");
            await Task.Delay(10, Token);
        }
    }

    [Fact]
    public async Task The_apps_thread_tries_Kerfs_usual_figure_once_and_never_again_while_it_is_measured_off_it()
    {
        // Every drawing asks (a graph row, the inspector): each asking re-ran Kerf's failing first try on the app's thread,
        // about 19 s each on NIST CTC-02 with PMI, until the figure landed.
        Part box = new Box(10, 10, 10);
        var tries = 0;
        using var release = new ManualResetEventSlim();
        Volumes.UsualStandIns.Add(box, () =>
        {
            if (asApp)
            {
                tries++;
                return ((Kerf.Topology.Shape)box.Shape).Volume; // Kerf's own failure, under its switch
            }

            release.Wait(Token);
            return 1000;
        });

        Unconfirmable(() =>
        {
            Assert.Null(Volumes.Shown(box));
            Assert.Null(Volumes.Shown(box));
            Assert.Null(Volumes.Shown(box));
        });
        Assert.Equal(1, tries);
        release.Set();
        var landed = await Landed(() => Volumes.Shown(box));
        Assert.Equal(1000, landed.Value);
        Assert.True(landed.Confirmed);
        Assert.Equal(1, tries);
    }

    // Kerf's ModelingException carrying one error, as Kerf.Modeling throws it (UndecidedPointTests makes it so too).
    private static ModelingException Thrown(DiagnosticCode code, string words)
    {
        var made = typeof(ModelingException).GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                                                            [typeof(string), typeof(System.Collections.Immutable.ImmutableArray<Diagnostic>), typeof(Exception)]);
        Assert.NotNull(made); // Kerf's constructor as 0.10.0-offline.14 has it: a test of the test, if Kerf changes it
        return (ModelingException)made.Invoke([words, System.Collections.Immutable.ImmutableArray.Create(Diagnostic.Error(code, words)), null]);
    }

    [Theory]
    [InlineData("swarf", "not measured: a fault in Swarf", "Swarf couldn't measure this volume: a fault in Swarf's own code, not in Kerf or your model.")]
    [InlineData("kerf-bug", "not measured: a bug in Kerf", "Kerf couldn't measure this volume: it met a fault of its own, a bug in Kerf, not a problem with your model.")]
    [InlineData("kerf-refused", "not measured: Kerf failed", "Kerf couldn't measure this volume; its words below say why.")]
    public async Task A_measure_off_the_apps_thread_that_fails_is_said_for_what_it_is_never_working_for_ever(string fault, string said, string message)
    {
        // Any failure but Kerf's unconfirmed was lost in the task, and the app said "working…" for ever. Under the one fault
        // rule (KerfFaults, C10), a fault in Swarf's own code (a null reference thrown in Swarf's) is never put on Kerf; a bug
        // in Kerf (engine.fault) is said as one; Kerf's refusal is said as Kerf's.
        Part box = new Box(10, 20, 10 + fault.Length);
        Exception Failing() => fault switch
        {
            "swarf" => new NullReferenceException("The stand-in's own null."),
            "kerf-bug" => Thrown(new DiagnosticCode(KerfFaults.Fault), "Kerf's own words of its fault."),
            _ => Thrown(new DiagnosticCode("measurement.failed"), "Kerf's own words of its refusal."),
        };
        Volumes.UsualStandIns.Add(box, () => asApp ? ((Kerf.Topology.Shape)box.Shape).Volume : throw Failing());
        Volumes.AreaStandIns.Add(box, () => throw Failing());

        Unconfirmable(() => Assert.Null(Volumes.Shown(box)));
        Assert.Null(OnApp(() => Volumes.ShownArea(box)));
        foreach (var figure in new[] { await Landed(() => Volumes.Shown(box)), await Landed(() => Volumes.ShownArea(box)) })
        {
            Assert.True(figure.Failed);
            Assert.False(figure.Confirmed);
            Assert.Equal(said, figure.Said("2000 mm³"));
            var notice = Assert.Single(KerfWarnings.Said(figure.Warnings, "measure", "volume"));
            Assert.Equal(message, notice.Message);
            Assert.Contains(fault == "swarf" ? "The stand-in's own null." : "Kerf's own words", notice.Detail, StringComparison.Ordinal);
        }

        // Said failed again, not asked again; and never kept for work off the app's thread to decide by.
        Assert.True(OnApp(() => Volumes.Shown(box))!.Value.Failed);
        Assert.True(OnApp(() => Volumes.ShownArea(box))!.Value.Failed);
    }

    [Fact]
    public async Task A_step_given_a_solid_Kerf_cant_measure_passes_it_on_and_says_why_its_volume_is_unconfirmed()
    {
        // Every step's result passes WithVolume, whose check that it made a volume read Kerf's usual figure, which threw:
        // the node failed, and an import was refused as a file that "couldn't be read".
        Part box = new Box(10, 10, 10);
        var move = Registry.Default.Find("op.move")!;
        var value = await Task.Run(() => KerfWarnings.Around(() =>
        {
            Value made = null!;
            Unconfirmable(() => made = BuiltIn.WithVolume(move, new PartValue(box)));
            return made;
        }), Token);

        Assert.IsType<PartValue>(value);
        var said = Assert.Single(value.Warnings);
        Assert.Equal("measurement.accuracy-unconfirmed", said.Code);
        Assert.Contains("couldn't be confirmed to", said.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fine_measure_that_fails_is_said_unconfirmed_with_Kerfs_words_not_only_marked()
    {
        // A solid with a face on an offset surface is measured to 1e-10 by the worker; where that fails, Kerf's usual
        // figure is shown unconfirmed, and why was dropped. The stand-in makes Kerf's own 1e-10 measure fail as Kerf does.
        var skin = VolumeWarningsTests.Skin(1.29);
        Volumes.StandIns.Add(skin, () =>
        {
            double fine = 0;
            Unconfirmable(() => fine = Volumes.FigureOrRefusal(((Kerf.Topology.Shape)skin.Shape).IntegrateVolume(new MassOptions { Tolerance = 1e-10 })));
            return fine;
        });

        var figure = await Task.Run(() => Volumes.Of(skin), Token).WaitAsync(TimeSpan.FromSeconds(120), Token);
        Assert.False(figure.Confirmed);
        Assert.Equal(skin.Volume, figure.Value); // Kerf's usual figure, bit for bit
        var doubt = Doubt(figure);
        Assert.Equal(1e-10, ValueOf(doubt, "asked"));
        Assert.Equal(1e-6, ValueOf(doubt, "confirmed"));
        Assert.Equal("Kerf couldn't confirm this volume to 1 part in 10,000,000,000, so it is shown unconfirmed: Kerf confirms it only to 1 part in 1,000,000.",
                     Assert.Single(KerfWarnings.Said(figure.Warnings, "measure", "volume")).Message);
    }
}
