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

    // Swarf's own: listed, not matched by a pattern, so a new code is never taken for a fault by its spelling. A failure of
    // Kerf's that isn't a bug (Volumes.KerfFailed, a refusal) is not among them.
    private static readonly string[] Swarfs = [OperationFailed, EvaluatorFailed, Internal, Operations.Volumes.SwarfFault];

    /// <summary>Whether a code is Swarf's own fault.</summary>
    public static bool IsSwarfs(string code) => Array.IndexOf(Swarfs, code) >= 0;

    /// <summary>Whether a code says a fault: Swarf's own, or part of Kerf's report of a bug (<see cref="KerfFaults.IsBug"/>).</summary>
    public static bool IsFault(string code) => IsSwarfs(code) || KerfFaults.IsBug(code);

    /// <summary>Whether an error is a fault: its own code, or any code Kerf gave with it (a refusal of the size asked that
    /// went on to meet a bug in Kerf is said with the bug, and the bug is reported). A "not run" is never one: the fault is
    /// its cause's, offered there.</summary>
    public static bool Of(ErrorValue error) => !error.IsNotRun && (IsFault(error.Code) || error.KerfCodes.Any(IsFault));

    /// <summary>Whether a warning is a fault: a check after the node built that met a bug in Kerf (a grave warning), or a
    /// fault in Swarf's own work on it.</summary>
    public static bool Of(Notice warning) => IsFault(warning.Code);
}
