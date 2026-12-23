namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A test's way to give every Kerf distance and mesh Swarf takes (<see cref="Operations.Distances.Between"/>,
/// <see cref="Export.SolidMesh.Of"/>) a warning Kerf rarely gives, so each path is shown to say it: a warning Kerf can raise
/// on any watched result (its <c>geometry.conversion-inexact</c>), which no ordinary case meets. Scoped to the calling flow,
/// so tests running together don't see each other's; nothing is added outside one. A Boolean's
/// (<see cref="Operations.Intersections.Common"/>, and a node's question, <see cref="Operations.Checks.Ask"/>) is forced on
/// its own (<see cref="Booleans"/>), so a test can warn the intersection alone and leave the distance that led to it plain.
/// </summary>
internal static class KerfSeam
{
    private static readonly AsyncLocal<IReadOnlyList<Diagnostic>?> Extra = new();

    private static readonly AsyncLocal<(Func<Kerf.Topology.Shape, Kerf.Topology.Shape, bool>? Which, IReadOnlyList<Diagnostic> Warnings)?> OnBooleans = new();

    /// <summary>Adds <paramref name="warnings"/> to every successful intersection taken through its entry point, or to those
    /// of the shapes <paramref name="which"/> picks, until disposed.</summary>
    internal static IDisposable Booleans(Func<Kerf.Topology.Shape, Kerf.Topology.Shape, bool>? which, params Diagnostic[] warnings)
    {
        var before = OnBooleans.Value;
        OnBooleans.Value = (which, warnings);
        return new Restore(() => OnBooleans.Value = before);
    }

    /// <summary>The intersection of <paramref name="a"/> and <paramref name="b"/> with any warnings the seam adds to it.</summary>
    internal static Result<T> WithBoolean<T>(Result<T> result, Kerf.Topology.Shape a, Kerf.Topology.Shape b) =>
        OnBooleans.Value is { } seam && (seam.Which?.Invoke(a, b) ?? true) && result.TryGetValue(out var value)
            ? Result<T>.Success(value, [.. result.Diagnostics, .. seam.Warnings])
            : result;

    private static readonly AsyncLocal<IReadOnlyList<Diagnostic>?> OnQuestions = new();

    /// <summary>Adds <paramref name="warnings"/> to every successful result a node asks a question of other than a Boolean's
    /// (<see cref="Operations.Checks.Ask{T}(Result{T}, out bool, string[])"/>: a taper's offsets, Through's prism), until
    /// disposed.</summary>
    internal static IDisposable Questions(params Diagnostic[] warnings)
    {
        var before = OnQuestions.Value;
        OnQuestions.Value = warnings;
        return new Restore(() => OnQuestions.Value = before);
    }

    /// <summary>The question's result with any warnings the seam adds to it.</summary>
    internal static Result<T> WithQuestion<T>(Result<T> result) =>
        OnQuestions.Value is { Count: > 0 } seam && result.TryGetValue(out var value) ? Result<T>.Success(value, [.. result.Diagnostics, .. seam]) : result;

    /// <summary>Adds <paramref name="warnings"/> to every successful result taken through the entry points until disposed.</summary>
    internal static IDisposable Adding(params Diagnostic[] warnings)
    {
        var before = Extra.Value;
        Extra.Value = [.. before ?? [], .. warnings];
        return new Restore(() => Extra.Value = before);
    }

    /// <summary>The warnings the seam adds, for an entry point that has no result to add them to (none outside a test's
    /// scope).</summary>
    internal static IReadOnlyList<Diagnostic> Added => Extra.Value ?? [];

    /// <summary>The result with any warnings the seam adds (none outside a test's scope).</summary>
    internal static Result<T> With<T>(Result<T> result) =>
        Extra.Value is { Count: > 0 } extra && result.TryGetValue(out var value) ? Result<T>.Success(value, [.. result.Diagnostics, .. extra]) : result;

    private static readonly AsyncLocal<Plant?> Planting = new();

    // A plant and how many results it has seen at each site.
    private sealed class Plant(Func<string, int, IReadOnlyList<Diagnostic>?> which)
    {
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

        public IReadOnlyList<Diagnostic>? At(string site)
        {
            lock (_seen)
            {
                var n = _seen[site] = _seen.GetValueOrDefault(site) + 1;
                return which(site, n);
            }
        }
    }

    /// <summary>
    /// Plants Kerf's failure where a test needs one, no input being known to make Kerf fault: each Kerf result a search or
    /// judgement of Swarf's reads, at its site ("taper" the build of a taper, "taper-face" a face of it tapered alone,
    /// "question" an offset or other question asked, "boolean" a Boolean asked, "chamfer" a chamfer of two figures and its
    /// trials, "thread-cut", "thread-chamfer" and "nut-cut" those cuts, "selector" a selector's steps applied, "step-read" a STEP file read), is given to <paramref name="which"/> with how many that site has seen (from 1); the diagnostics it gives
    /// (Kerf's fault among them, as Kerf gives it) replace the result as a failure, null leaving it. Until disposed.
    /// </summary>
    internal static IDisposable Faults(Func<string, int, IReadOnlyList<Diagnostic>?> which)
    {
        var before = Planting.Value;
        Planting.Value = new Plant(which);
        return new Restore(() => Planting.Value = before);
    }

    /// <summary>The result as Kerf gave it, or the failure planted at this site; or, where a test plants a throw there
    /// (<see cref="Throwing"/>), what its thrower throws, as a call into Kerf at the site would throw it.</summary>
    internal static Result<T> Planted<T>(string site, Result<T> result)
    {
        if (Throwers.Value is { } thrower && thrower.Site == site)
        {
            thrower.Throw();
        }

        return Planting.Value?.At(site) is { } planted ? Result<T>.Failure([.. planted]) : result;
    }

    private static readonly AsyncLocal<(string Site, Action Throw)?> Throwers = new();

    /// <summary>Has every result read at <paramref name="site"/> throw what <paramref name="thrower"/> throws, until disposed:
    /// so a test shows whose fault a search or judgement there says it is (KerfFaults.Whose) by where the throw is made.</summary>
    internal static IDisposable Throwing(string site, Action thrower)
    {
        var before = Throwers.Value;
        Throwers.Value = (site, thrower);
        return new Restore(() => Throwers.Value = before);
    }

    private static readonly AsyncLocal<IReadOnlyList<Diagnostic>?> OnTaking = new();

    /// <summary>Raises <paramref name="warnings"/>, as a Kerf call inside it would raise them (a box, a turn), in every
    /// surface's taking (<see cref="KerfWarnings.Taken{T}"/>) until disposed: Kerf's measures of boxes and turns raise
    /// nothing today, so a test that a surface takes and says what they would raise has them raised so.</summary>
    internal static IDisposable Raising(params Diagnostic[] warnings)
    {
        var before = OnTaking.Value;
        OnTaking.Value = [.. before ?? [], .. warnings];
        return new Restore(() => OnTaking.Value = before);
    }

    /// <summary>The warnings <see cref="Raising"/> has raised in a taking (none outside a test's scope).</summary>
    internal static IReadOnlyList<Diagnostic> Raised => OnTaking.Value ?? [];

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
