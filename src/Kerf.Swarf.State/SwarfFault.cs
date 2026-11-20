namespace Kerf.Swarf.State;

/// <summary>Where in the store's work a fault in Swarf's own code was met: which says what it left changed.</summary>
public enum FaultDuring
{
    /// <summary>A command threw before anything was changed: the state is the same object it was, with no undo step.</summary>
    Command,

    /// <summary>A change was made, and something just after it threw (showing it, or settling what came of it): the change
    /// stands, but what's shown may not be up to date.</summary>
    AfterChange,

    /// <summary>The store's own work between commands threw: results arriving, or what a selector remembers being given
    /// to it. The maker's model is as they left it; what's shown may not be up to date.</summary>
    Results,

    /// <summary>Anything else in the app that threw in answer to the maker: a view's handler, a timer, a task. Reported by
    /// the app's last line of defence, not the store.</summary>
    Elsewhere,
}

/// <summary>
/// A fault in Swarf's own code, caught at a boundary (C23: a fault is said, never swallowed, and the maker's work is
/// kept): what was thrown, where in the store's work, and when.
/// </summary>
public sealed record SwarfFault(Exception Exception, FaultDuring During, DateTimeOffset At)
{
    /// <summary>The technical detail, for a report: the exception's type, its message, and where it came from (its stack,
    /// and any inner exception's). Never the words a maker reads as the message itself.</summary>
    public string Detail => Exception.ToString();

    /// <summary>What may never be caught and carried on from: out of memory leaves nothing sound to carry on with.</summary>
    public static bool Fatal(Exception exception) => exception is OutOfMemoryException;
}

/// <summary>
/// Thrown to a caller that answers someone else (an assistant's tool call) when the command it ran met a fault in
/// Swarf: after the fault has been said to the maker, so its reply can say what was and wasn't changed, with the detail.
/// </summary>
public sealed class SwarfFaultException(SwarfFault fault) : Exception(Words(fault), fault.Exception)
{
    public SwarfFault Fault { get; } = fault;

    // For an assistant, which reads the whole of it: what happened to the model first, then the detail.
    private static string Words(SwarfFault fault)
    {
        var what = fault.During == FaultDuring.Command
            ? "Swarf failed while making that change, because of a fault in Swarf itself, not in the request: nothing was changed, and the model is as it was before it."
            : "Swarf failed just after making that change, because of a fault in Swarf itself, not in the request: the change was made, but what Swarf shows of it may not be up to date.";
        var where = fault.Exception.StackTrace?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return $"{what} Detail:{fault.Exception.GetType().FullName}: {fault.Exception.Message}{(where is null ? "" : $" ({where})")}";
    }
}
