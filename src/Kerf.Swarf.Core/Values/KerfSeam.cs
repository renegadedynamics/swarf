namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A test's way to give every Kerf distance and mesh Swarf takes (<see cref="Operations.Distances.Between"/>,
/// <see cref="Export.SolidMesh.Of"/>) a warning Kerf rarely gives, so each path is shown to say it: a warning Kerf can raise
/// on any watched result (its <c>geometry.conversion-inexact</c>), which no ordinary case meets. Scoped to the calling flow,
/// so tests running together don't see each other's; nothing is added outside one.
/// </summary>
internal static class KerfSeam
{
    private static readonly AsyncLocal<IReadOnlyList<Diagnostic>?> Extra = new();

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

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
