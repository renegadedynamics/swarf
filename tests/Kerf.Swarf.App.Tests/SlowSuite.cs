namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The slow suite: cases of a sweep left out of the ordinary run, because each takes from 15 seconds to more than two
/// minutes of Kerf's work on threads and what they guard is held in the ordinary run by a faster test or by the cases of
/// the same sweep kept beside them. <c>SWARF_SLOW_SUITE=1</c> runs them as well (as <c>KERF_THREAD_SWEEP=1</c> does
/// Kerf's thread sweep). A case left out isn't found at all, rather than skipped, so the ordinary run's total falls by
/// exactly the number left out. Each sweep that leaves cases out says which, and why, beside its cases.
/// </summary>
internal static class SlowSuite
{
    public const string Switch = "SWARF_SLOW_SUITE";

    /// <summary>Whether the slow cases are run too.</summary>
    public static bool On => Environment.GetEnvironmentVariable(Switch) == "1";
}
