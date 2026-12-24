using System.Globalization;
using System.Runtime.CompilerServices;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>How sure the shape is that a figure was read from, surest first: Kerf's own classes (<see cref="AssuranceClass"/>), never
/// said as more than Kerf says.</summary>
public enum Sureness
{
    /// <summary>Exact by how it is made: nothing was fitted, and nothing had to be found.</summary>
    Exact,

    /// <summary>Every figure behind it is shown to be no more than was said.</summary>
    Proved,

    /// <summary>Looked at closely all along and found true, which isn't a proof.</summary>
    Measured,

    /// <summary>Kerf doesn't say. No sign that anything is wrong, and never said as if it were sure.</summary>
    NotKnown,
}

/// <summary>What a close check of one shape came to: Kerf's audit of it, or why there is none.</summary>
/// <param name="Assurance">What Kerf found, or null where it couldn't look.</param>
/// <param name="Warnings">What it warned of as it looked.</param>
/// <param name="Failed">Why there is no answer, in words, or null.</param>
public sealed record Checked(ShapeAssurance? Assurance, IReadOnlyList<Diagnostic> Warnings, string? Failed = null)
{
    /// <summary>Whether something Kerf stated of the shape was found not to be so, or the shape isn't valid: a warning, not a doubt.</summary>
    public bool Refuted => Warnings.Any(w => w.Code == ModelingDiagnostics.AssuranceUnderstated || w.Code == ModelingDiagnostics.AssuranceInvalid);
}

/// <summary>
/// How sure Kerf is of a shape, in a maker's words (step 28 of docs/kerf-features.md): what a volume, an area, a length or a distance read from
/// it can be trusted to. What Kerf stated as it made the shape costs nothing to read (<see cref="Of(IEnumerable{ModelShape})"/>); the close check
/// that can prove more is asked for (<see cref="CloseChecks"/>), as it can take as long as making the shape did.
/// </summary>
/// <param name="Class">The least sure of the shapes it is of.</param>
/// <param name="Closely">Whether every one of them has been checked closely, so that <see cref="Class"/> is what was found and not what was stated.</param>
public sealed record HowSure(Sureness Class, bool Closely)
{
    /// <summary>What a close check found wrong, in words, their lengths carried (<see cref="InWords"/>); none as a rule.</summary>
    public IReadOnlyList<string> Wrong { get; private init; } = [];

    /// <summary>Why a close check gave no answer, where it gave none.</summary>
    public string? Failed { get; private init; }

    // Of the edges looked at closely: how many, how many proved, and the furthest any is from its faces, by proof or by measure.
    private int Edges { get; init; }
    private int Proved { get; init; }
    private double Furthest { get; init; }

    /// <summary>Its class in a word or two, as a label says it.</summary>
    public string Word => WordOf(Class);

    /// <summary>A class in a word or two.</summary>
    public static string WordOf(Sureness sureness) => sureness switch
    {
        Sureness.Exact => "exact",
        Sureness.Proved => "proved",
        Sureness.Measured => "measured, not proved",
        _ => "not known",
    };

    /// <summary>Kerf's class as Swarf's; one Swarf doesn't know is never taken for sure.</summary>
    public static Sureness From(AssuranceClass kerfs) => kerfs switch
    {
        AssuranceClass.Exact => Sureness.Exact,
        AssuranceClass.Proved => Sureness.Proved,
        AssuranceClass.Measured => Sureness.Measured,
        _ => Sureness.NotKnown,
    };

    /// <summary>How sure Kerf is of some shapes together, by what is known now: what the close check of each found, where it has had one, else what Kerf
    /// stated as it was made. The least sure of them is what is said. Null of no shapes.</summary>
    public static HowSure? Of(IEnumerable<ModelShape> shapes)
    {
        var all = shapes.Distinct(ReferenceEqualityComparer.Instance).Cast<ModelShape>().Select(s => (Shape: s, Found: CloseChecks.Found(s))).ToList();
        if (all.Count == 0)
        {
            return null;
        }

        var edges = all.SelectMany(a => a.Found?.Assurance?.Edges.AsEnumerable() ?? []).Where(e => e.Distance.IsStated).ToList();
        return new HowSure(all.Max(a => a.Found is { } found ? Class(found) : From(a.Shape.Assurance.Class)), all.All(a => a.Found is not null))
        {
            Wrong = [.. all.SelectMany(a => a.Found is { } found ? WrongIn(found) : [])],
            Failed = all.Select(a => a.Found?.Failed).FirstOrDefault(f => f is not null),
            Edges = edges.Count,
            Proved = edges.Count(e => e.Distance.IsBound),
            Furthest = edges.Count == 0 ? 0 : edges.Max(e => e.Distance.Value),
        };

        // One that couldn't be looked at is known no better than not at all.
        static Sureness Class(Checked found) => found.Assurance is { } a && !found.Refuted ? From(a.Class) : Sureness.NotKnown;
    }

    // Kerf's warnings of a close check that say something is wrong, in a maker's words; that some edges weren't proved is said with the class.
    private static IEnumerable<string> WrongIn(Checked found)
    {
        foreach (var warning in found.Warnings)
        {
            if (warning.Code == ModelingDiagnostics.AssuranceInvalid)
            {
                yield return "Kerf's own check finds that the shape isn't valid, so no figure of it can be trusted";
            }
            else if (warning.Code == ModelingDiagnostics.AssuranceUnderstated)
            {
                yield return Number(warning, "found") is { } off && Number(warning, "stated") is { } stated
                    ? $"part of it is {Small(off, up: null)} from where it should be, where it was made to be within {Small(stated, up: true)}"
                    : "part of it is further from where it should be than it was made to be";
            }
        }
    }

    private static double? Number(Diagnostic warning, string name) => warning.TryGetValue(name, out var value) && double.IsFinite(value) ? value : null;

    // A tolerance's size, which four places would say is nothing: two figures, to a millionth of a millimetre at the least, and a most rounded up,
    // so it is never said to be less than it is.
    private static string Small(double mm, bool? up)
    {
        var places = Math.Clamp(1 - (int)Math.Floor(Math.Log10(Math.Max(Math.Abs(mm), 1e-6))), 0, 6);
        var said = up is { } way ? Checks.Rounded(mm, places, way) : Math.Round(mm, places);
        return $"{InWords.Figure(mm, said.ToString("0.######", CultureInfo.InvariantCulture), places, up)} mm";
    }

    /// <summary>
    /// The class and what it means, in a sentence or two, for a maker who asked, its lengths carried (<see cref="InWords"/>).
    /// </summary>
    /// <param name="because">The names of the steps that leave it no surer than it is, where they are known.</param>
    public string Said(IReadOnlyList<string>? because = null)
    {
        var steps = because is { Count: > 0 } ? Listed(because) : null;
        var edges = Furthest == 0 ? "" : Small(Furthest, up: true);
        return Failed is { } failed ? $"Not known: it couldn't be checked closely. {failed}" : Class switch
        {
            Sureness.Exact => "Exact: nothing in the shape was fitted or measured.",
            Sureness.Proved => $"Proved: Kerf has shown that every edge lies on its faces{(edges.Length == 0 ? "" : $", to within {edges}")}.",
            Sureness.Measured when Closely && edges.Length > 0 && Proved < Edges =>
                $"Measured, not proved: {Proved} of its {Edges} edges are proved to lie on their faces. The rest were measured all along, and none was found more than {edges} off.",
            Sureness.Measured => $"Measured, not proved: Kerf measured the shape closely as it was made{(steps is null ? "" : $", in {steps},")} and found it within its tolerance.",
            _ => $"Not known: Kerf doesn't say how true a shape {(steps is null ? "made this way" : $"{steps} makes")} is. That is no sign that anything is wrong." +
                 (Closely && edges.Length > 0 && Wrong.Count == 0 ? $" Checked closely, its edges {(Proved == Edges ? "are proved to" : "were measured to")} lie on their faces, to within {edges}." : ""),
        };
    }

    /// <summary>What a volume or an area adds to the shape's own class: that it is added up over the faces.</summary>
    public static string AddedUp => "Volumes and areas are added up over the faces, to about a millionth.";

    // The first three by name, and how many more.
    private static string Listed(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        2 => $"{names[0]} or {names[1]}",
        3 => $"{names[0]}, {names[1]} or {names[2]}",
        _ => $"{names[0]}, {names[1]}, {names[2]} or {names.Count - 3} more",
    };
}

/// <summary>
/// The close checks of shapes (Kerf's <see cref="ModelShape.Verify"/>), made only when asked for, off the asker's thread, one at a time and
/// stoppable: a check costs about what making the shape did. What was found is kept with the shape, weakly, and no document holds it.
/// </summary>
public static class CloseChecks
{
    private sealed class Entry
    {
        public Checked? Found { get; set; }
        public CancellationTokenSource? Running { get; set; }
    }

    private static readonly ConditionalWeakTable<ModelShape, Entry> Kept = [];
    private static readonly SemaphoreSlim One = new(1, 1);

    /// <summary>Raised, on the thread that did the work, when a check asked for has an answer or was stopped.</summary>
    public static event Action? Landed;

    /// <summary>What a shape's close check found, or null where it has had none.</summary>
    public static Checked? Found(ModelShape shape)
    {
        lock (Kept)
        {
            return Kept.TryGetValue(shape, out var entry) ? entry.Found : null;
        }
    }

    /// <summary>Whether a shape is being checked, or waits its turn.</summary>
    public static bool Running(ModelShape shape)
    {
        lock (Kept)
        {
            return Kept.TryGetValue(shape, out var entry) && entry.Running is not null;
        }
    }

    /// <summary>Asks for shapes to be checked off this thread; <see cref="Landed"/> says when each is. One already checked, or being checked, isn't
    /// begun again.</summary>
    public static void Ask(IEnumerable<ModelShape> shapes)
    {
        foreach (var shape in shapes)
        {
            CancellationTokenSource stop;
            lock (Kept)
            {
                var entry = Kept.GetOrCreateValue(shape);
                if (entry.Found is not null || entry.Running is not null)
                {
                    continue;
                }

                entry.Running = stop = new CancellationTokenSource();
            }

            // In no flow of the asker's, whose warnings and cancellation aren't this work's (as Volumes does).
            var suppressed = ExecutionContext.IsFlowSuppressed();
            var flow = suppressed ? default : ExecutionContext.SuppressFlow();
            try
            {
                _ = Task.Run(() => Work(shape, stop), CancellationToken.None);
            }
            finally
            {
                if (!suppressed)
                {
                    flow.Undo();
                }
            }
        }
    }

    /// <summary>Stops the checks of shapes: nothing is kept of one stopped, and it can be asked for again.</summary>
    public static void Stop(IEnumerable<ModelShape> shapes)
    {
        foreach (var shape in shapes)
        {
            CancellationTokenSource? running;
            lock (Kept)
            {
                running = Kept.TryGetValue(shape, out var entry) ? entry.Running : null;
            }

            running?.Cancel();
        }
    }

    /// <summary>For tests: what a check would have found, as no shape Kerf makes is found wrong to order.</summary>
    internal static void Keep(ModelShape shape, Checked found)
    {
        lock (Kept)
        {
            Kept.GetOrCreateValue(shape).Found = found;
        }
    }

    private static async Task Work(ModelShape shape, CancellationTokenSource stop)
    {
        try
        {
            await One.WaitAsync(stop.Token).ConfigureAwait(false);
            try
            {
                Check(shape, stop.Token);
            }
            finally
            {
                One.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped: nothing is known of it, as before it was asked for.
        }
        finally
        {
            lock (Kept)
            {
                Kept.GetOrCreateValue(shape).Running = null;
            }

            foreach (var heard in Landed?.GetInvocationList() ?? [])
            {
                try
                {
                    ((Action)heard)();
                }
                catch (Exception)
                {
                    // A listener's own fault: the rest must still hear, or they would say "checking" for ever.
                }
            }
        }
    }

    /// <summary>
    /// Checks a shape closely here, on this thread, and keeps what was found: for an export and the assistants, already off the app's thread.
    /// Throws where it is cancelled, and nothing is kept.
    /// </summary>
    public static Checked Check(ModelShape shape, CancellationToken cancellationToken)
    {
        if (Found(shape) is { } kept)
        {
            return kept;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Checked found;
        using (Kerf.Cancellation.Use(cancellationToken))
        {
            try
            {
                // A cancelled check is never taken for an answer, however Kerf gives it.
                var audit = shape.Verify();
                cancellationToken.ThrowIfCancellationRequested();
                found = audit.TryGetValue(out var assurance)
                    ? new Checked(assurance, [.. audit.Diagnostics])
                    : new Checked(null, [], $"Kerf: {audit.Error?.Message}");
            }
            catch (Exception e) when (e is not OperationCanceledException && KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException))
            {
                cancellationToken.ThrowIfCancellationRequested();
                found = new Checked(null, [], KerfFaults.IsKerfBug(e)
                    ? $"Kerf met a fault of its own, a bug in Kerf, not a problem with your model. ({KerfFaults.Fault})"
                    : $"Kerf: {e.Message}");
            }
        }

        Keep(shape, found);
        return found;
    }
}
