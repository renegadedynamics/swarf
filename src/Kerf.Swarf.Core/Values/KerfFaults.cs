namespace Kerf.Swarf.Core.Values;

/// <summary>
/// How Kerf says it met a bug of its own (C10), by its codes alone: <c>engine.fault</c>, an exception from inside Kerf's
/// engine that isn't one of OCCT's failures; and the notices that a later step met one (Kerf 0.10.0-offline.14, its
/// decision 12304): <c>fillet.interrupted</c> in the kernel, <c>modeling.fillet-interrupted</c> in Kerf.Modeling. Kerf's
/// failure is then composed in this order: the size asked's own failure, the notice, the fault's own entries. Swarf's own
/// searches for a figure that fits compose theirs the same way, with Swarf's notice, <c>swarf.search-interrupted</c>
/// (a two-length chamfer's, <c>FeatureDepth.Chamfered</c>).
/// </summary>
/// <remarks>
/// A fault is a bug in Kerf, never the maker's size or shape, so it is never said as "try a smaller radius": a failure
/// holding one says so, and that it is worth reporting. <c>Diagnostic.IsKernelBug</c> is Kerf's test of an exception;
/// Swarf sees only the diagnostics, so it reads the codes.
/// </remarks>
public static class KerfFaults
{
    /// <summary>Kerf's code for a bug in its engine.</summary>
    public const string Fault = "engine.fault";

    // The notices, each followed by the fault's own entries: Kerf's two, and Swarf's. They are listed, not matched by a
    // pattern, so a new code of Kerf's is never taken for one by its spelling.
    private static readonly string[] Notices = ["fillet.interrupted", "modeling.fillet-interrupted", "swarf.search-interrupted"];

    /// <summary>Whether a code is the notice that a step after the size asked met a bug.</summary>
    public static bool IsNotice(string code) => Notices.Contains(code, StringComparer.Ordinal);

    /// <summary>Whether a code is part of Kerf's report of a bug: the fault, or the notice before it.</summary>
    public static bool IsBug(string code) => code == Fault || IsNotice(code);
}
