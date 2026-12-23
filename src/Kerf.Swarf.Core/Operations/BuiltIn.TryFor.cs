using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Try for: how long a node may take over work that can go on for minutes, or never end, before it is refused as out of time
/// (<see cref="ErrorValue.RanOutOfTime"/>, C12). One choice, the same wherever it is given (a Loft's proof of a curvature end,
/// an Extrude's overhangs on the way to the next or the last face), so a maker learns it once.
/// </summary>
public static partial class BuiltIn
{
    private const string TryFor = "try-for", TryForUsual = "20-seconds", TryForLonger = "2-minutes";

    // By the choice's key. No "for ever": some of Kerf's work can't be stopped once begun, so a node that never finished would
    // hold its part of the computer until Swarf closed. (Worked out when asked, not a field: the operations, a field of this class
    // in another file, may be made before it.)
    private static (string Key, string Name, double Seconds)[] TryForTimes =>
        [(TryForUsual, "20 seconds", FeatureDepth.ShadowSeconds), (TryForLonger, "2 minutes", 120), ("10-minutes", "10 minutes", 600)];

    // What is timed ("Kerf may take to prove that …"), and the thing made ("loft"), as its help says them.
    // The usual time is the node's own: longer where plain work already takes a good part of 20 seconds on a slow computer (a Patch).
    private static Parameter TryForInput(UsedWhen? when, string timed, string made, string usual = TryForUsual) =>
        ChoiceOf(TryFor, "Try for", [.. TryForTimes.Select(t => new ChoiceOption(t.Key, t.Name))], usual) with
        {
            OnlyWhen = when, Tucked = true,
            Documentation = $"How long {timed}. Most take a moment. One that runs out is refused, never shown unfinished; a busy computer takes " +
                            $"longer, so try for longer if {made} that built is refused, or try the same again when the computer is quiet.",
        };

    private static double SecondsOf(string key) => TryForTimes.Single(t => t.Key == key).Seconds;

    // The time given, in seconds: the usual where the node's choices don't use it.
    private static double TryForSeconds(Inputs i, string usual = TryForUsual) => SecondsOf(i.Given(TryFor) ? i.Choice(TryFor) : usual);

    // The same as C#, or null for the usual time, which the exported code needn't say.
    private static string? TryForSeconds(ExportInputs e, string usual = TryForUsual) =>
        e.Given(TryFor) && SecondsOf(Chosen(e.Literal(TryFor)) ?? usual) is var seconds && seconds != SecondsOf(usual) ? Results.CSharp(seconds) : null;
}
