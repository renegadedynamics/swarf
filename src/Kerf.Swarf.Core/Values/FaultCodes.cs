namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Which of a node's problems are faults, Swarf's own or a bug in Kerf, as against a refusal, which is the model's problem
/// (C23, C10). Only a fault is offered Report a problem…: the owner's ruling of 2 December 2026 puts it under each fault
/// that is Swarf's or a bug in Kerf, and never under a refusal ("Kerf refused: the fillet is larger than the edge").
/// Read by code, never by words.
/// </summary>
public static class FaultCodes
{
    /// <summary>An operation threw in a way Swarf doesn't expect (the evaluator's last catch, or a literal's).</summary>
    public const string OperationFailed = "swarf.operation-failed";

    /// <summary>A fault in Swarf's own code while the store worked a result out (AppStore's boundary).</summary>
    public const string EvaluatorFailed = "swarf.evaluator-failed";

    /// <summary>A node that should never be run alone was (a sketch's nodes are worked out with their sketch).</summary>
    public const string Internal = "swarf.internal";

    /// <summary>Making a drawing editable met an exception on the way (Kerf failed inside Swarf's own work on it).</summary>
    public const string EditableFailed = "swarf.editable-failed";

    /// <summary>A change refused because it would have left a graph Swarf couldn't save (AppStore's check).</summary>
    public const string UnsaveableChange = "swarf.unsaveable-change";

    /// <summary>A save refused because Swarf would refuse what it wrote, or counted its depth two ways (GraphFile).</summary>
    public const string UnsaveableGraph = "swarf.unsaveable-graph";

    /// <summary>A move whose step didn't move the node (Moves).</summary>
    public const string MoveStuck = "swarf.move-stuck";

    /// <summary>A graph holding one id twice, which no file can hold (Commands.HeldTwice).</summary>
    public const string HeldTwice = "swarf.held-twice";

    /// <summary>Finding the rule a choice's picks make failed, so they are kept by number (Choose).</summary>
    public const string RuleNotFound = "swarf.rule-not-found";

    /// <summary>An exported mesh came out inside out (BodyMeshes).</summary>
    public const string MeshInverted = "swarf.mesh-inverted";

    /// <summary>An outline's edge of a kind of curve Swarf can't write (Outlines): a gap in Swarf, reported as a fault is.</summary>
    public const string CurveUnknown = "swarf.export-curve-unknown";

    // Swarf's own: listed, not matched by a pattern, so a new code is never taken for a fault by its spelling. A failure of
    // Kerf's that isn't a bug (Volumes.KerfFailed, a refusal) is not among them.
    private static readonly string[] Swarfs =
    [
        OperationFailed, EvaluatorFailed, Internal, Operations.Volumes.SwarfFault, Imports.EditableDrawing.DiffersCode, EditableFailed, UnsaveableChange,
        UnsaveableGraph, MoveStuck, HeldTwice, RuleNotFound, MeshInverted, CurveUnknown,
    ];

    /// <summary>Kerf made a mesh's solid that isn't valid (its <c>result.invalid</c> from MakeMeshSolids), or failed to
    /// make one without saying why: a bug in Kerf, said in Swarf's words (MeshSolids), so offered Report a problem….</summary>
    public const string MeshSolidWrong = "swarf.mesh-solid-wrong";

    // Kerf's bugs said under a code of Swarf's own, its words a report of Kerf's fault: listed, as Swarf's own are.
    private static readonly string[] KerfBugs = [MeshSolidWrong];

    // Where Swarf can't tell whose fault it is, or whether it is one (FaultOf.Unknown): not Swarf's own, nor Kerf's report
    // of a bug, but offered Report a problem… as either may be its cause.
    private static readonly string[] Untold = [Operations.Volumes.UnknownFault];

    // A code as a message carries it, in brackets after the words: "… please report it. (swarf.move-stuck)".
    private static readonly System.Text.RegularExpressions.Regex Bracketed = new(@"\(([a-z]+(?:\.[a-z0-9-]+)+)\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The fault a message says, by the code it carries in brackets (every message from a fault that reaches the
    /// banner as words, a refusal of the store or an export's, carries its code so); null for one that says none. Read by
    /// the code, never by the words.</summary>
    public static string? In(string message) =>
        Bracketed.Matches(message).Select(m => m.Groups[1].Value).FirstOrDefault(IsFault);

    /// <summary>Whether a code is Swarf's own fault.</summary>
    public static bool IsSwarfs(string code) => Array.IndexOf(Swarfs, code) >= 0;

    /// <summary>Whether a code says a fault: Swarf's own, part of Kerf's report of a bug (<see cref="KerfFaults.IsBug"/>), or
    /// one whose fault can't be told (a fault in either, or Kerf's refusal), which is offered Report a problem… in case.</summary>
    public static bool IsFault(string code) => IsSwarfs(code) || KerfFaults.IsBug(code) || Array.IndexOf(KerfBugs, code) >= 0 || Array.IndexOf(Untold, code) >= 0;

    /// <summary>Whether an error is a fault: its own code, or any code Kerf gave with it (a refusal of the size asked that
    /// went on to meet a bug in Kerf is said with the bug, and the bug is reported). A "not run" is never one: the fault is
    /// its cause's, offered there.</summary>
    public static bool Of(ErrorValue error) => !error.IsNotRun && (IsFault(error.Code) || error.KerfCodes.Any(IsFault));

    /// <summary>Whether a warning is a fault: a check after the node built that met a bug in Kerf (a grave warning), or a
    /// fault in Swarf's own work on it.</summary>
    public static bool Of(Notice warning) => IsFault(warning.Code);
}
