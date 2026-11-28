// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever that code can refuse or warn: so a refusal in the app and in the exported code is
// one type, with one code and the same words, and the exported code keeps what Swarf would warn of where its caller can
// read it (ExportedSource writes it).
namespace Kerf.Swarf.Core;

// <exported>
/// <summary>What Swarf refuses, thrown where its node would fail (C9): the code Swarf shows, what is wrong, and what to
/// try, as the node says them.</summary>
public sealed class Refused(string code, string said, string tryThis = "") : System.Exception(code + ": " + said)
{
    public string Code { get; } = code;

    public string Said { get; } = said;

    public string Try { get; } = tryThis;

    /// <summary>Kerf's own words, where Kerf refused it: shown under Swarf's, never in their place.</summary>
    public string? Detail { get; init; }

    /// <summary>The refusal, where a value of <typeparamref name="T"/> is wanted: thrown where the node fails, so the code
    /// goes no further, as the graph doesn't.</summary>
    public static T Throw<T>(string code, string said, string tryThis = "") => throw new Refused(code, said, tryThis);
}

/// <summary>Something Swarf would warn of: its code and its words, as Swarf shows them. The code goes on, as Swarf does.</summary>
public sealed record Warning(string Code, string Said);

/// <summary>
/// What Swarf would warn of, kept as the exported code runs (C9): exported code has no banner, so each warning its
/// checks meet is kept here, in the order met, for whoever ran it to read (<c>Model.Warned.Said</c>). Build begins
/// afresh; a warning met outside a Build (Swarf's own run of the same code) is kept nowhere.
/// </summary>
public static class Warned
{
    [System.ThreadStatic]
    private static System.Collections.Generic.List<Warning>? s_said;

    // How deep in a trial this thread's work is: its own, so a trial on one thread doesn't hide another's warnings (a
    // trial runs on the thread that asks it).
    [System.ThreadStatic]
    private static int s_trialDepth;

    /// <summary>Whether this thread's work is a trial (<see cref="Trying"/>), whose warnings and doubts aren't the node's.</summary>
    public static bool InTrial => s_trialDepth > 0;

    /// <summary>What was warned of in the last Build on this thread, in order.</summary>
    public static System.Collections.Generic.IReadOnlyList<Warning> Said => s_said ?? [];

    /// <summary>Begins afresh, as Build does first.</summary>
    public static void Begin() => s_said = [];

    /// <summary>Keeps a warning, within a Build.</summary>
    public static void Add(string code, string said) => s_said?.Add(new Warning(code, said));

    /// <summary>
    /// Where Kerf's warnings on a result the code goes on with are passed besides: in Swarf, to the node whose work this
    /// is (set once as Swarf starts); in the exported code, nowhere further.
    /// </summary>
    public static System.Action<System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic>>? Relay { get; set; }

    /// <summary>
    /// A result of Kerf's whose warnings are kept, as it is: Kerf gives a warning on its result alone (Kerf 0.10.0), so
    /// code that goes on with the result keeps them here, under Kerf's code and words, as Swarf would show them, and in
    /// Swarf on the node's value. A failure's are the caller's to say with it; within <see cref="Trying"/>, none are kept.
    /// </summary>
    public static global::Kerf.Result<T> Kept<T>(global::Kerf.Result<T> result)
    {
        if (result.IsSuccess)
        {
            Keep(result.Diagnostics);
        }

        return result;
    }

    /// <summary>
    /// Kerf's warnings on a result the code goes on with, kept as <see cref="Kept"/> keeps them: for a result made once and
    /// used again (a thread's sleeve, cut once for every hole of its kind), so each use says what Kerf warned of making it.
    /// </summary>
    public static void Keep(System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> diagnostics)
    {
        var warnings = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(diagnostics, d => d.Severity == global::Kerf.Severity.Warning));
        if (warnings.Count > 0 && s_trialDepth == 0)
        {
            foreach (var w in warnings)
            {
                Add(w.Code.Value, w.Message);
            }

            Relay?.Invoke(warnings);
        }
    }

    /// <summary>
    /// As <see cref="Keep"/>, but each warning added to <see cref="Said"/> once however often it is met (a check that
    /// measures the same distance again): what is already said there with the same code and words isn't said again. Every
    /// one is still passed to <see cref="Relay"/>, whose node keeps each once itself, so what this thread said in an earlier
    /// Build can never keep a warning from the node.
    /// </summary>
    public static void KeepOnce(System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> diagnostics)
    {
        var warnings = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(diagnostics, d => d.Severity == global::Kerf.Severity.Warning));
        if (warnings.Count == 0 || s_trialDepth > 0)
        {
            return;
        }

        foreach (var w in warnings)
        {
            if (s_said is { } said && !System.Linq.Enumerable.Any(said, k => k.Code == w.Code.Value && k.Said == w.Message))
            {
                said.Add(new Warning(w.Code.Value, w.Message));
            }
        }

        Relay?.Invoke(warnings);
    }

    /// <summary>
    /// Work tried only to find something out, its answer used but what it built thrown away (a figure to advise, confirmed
    /// by building it): what Kerf warns in it isn't about what the code goes on to give, so <see cref="Kept"/> keeps none.
    /// The work must be done, all of it, on this thread before it returns.
    /// </summary>
    public static T Trying<T>(System.Func<T> work)
    {
        // The trial is marked by a count on this thread alone, as the exported code may not carry what would follow work
        // to other threads, so only synchronous work is in it: whatever a task's continuation, another thread, or a lazy
        // sequence does after this returns is outside the trial, and what Kerf warns in it would be kept as the node's.
        // Swarf's own build refuses work typed as giving a task, at compile time (the overloads below, which the exported
        // code, compiled in Swarf first, isn't given). What gives a task as a wider type (object, or a T named outright) is
        // refused here, in every build, as the answer comes back: a task, a value task, one configured for awaiting, or an
        // awaiter. Work that starts a task and doesn't give it back, or gives one inside something else (a tuple, an array,
        // a Lazy), can't be told from synchronous work, and isn't caught.
        s_trialDepth++;
        try
        {
            var answer = work();
            // A value type's own type is known without boxing it; an object's is asked only where it holds a value type.
            if (answer is System.Threading.Tasks.Task || (typeof(T).IsValueType ? Unfinished(typeof(T)) : answer is System.ValueType && Unfinished(answer.GetType())))
            {
                throw new System.InvalidOperationException("Warned.Trying was given work that goes on after it returns (" + (answer?.GetType() ?? typeof(T)).Name +
                                                           "), so what Kerf warns in the rest of it would be kept: try each synchronous step instead.");
            }

            return answer;
        }
        finally
        {
            s_trialDepth--;
        }
    }

    // <not-exported>
    // Asynchronous work can't be tried: it goes on after Trying has returned and its count has fallen, so Kerf's warnings in
    // the rest of it would be kept. Refused where it is written, not found later as a warning that should not be there.
    private const string NotAsync = "Warned.Trying keeps no warnings only while its work runs, on this thread: try each synchronous step instead.";

    [System.Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static System.Threading.Tasks.Task Trying(System.Func<System.Threading.Tasks.Task> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static System.Threading.Tasks.Task<T> Trying<T>(System.Func<System.Threading.Tasks.Task<T>> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Threading.Tasks.ValueTask Trying(System.Func<System.Threading.Tasks.ValueTask> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Threading.Tasks.ValueTask<T> Trying<T>(System.Func<System.Threading.Tasks.ValueTask<T>> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Collections.Generic.IAsyncEnumerable<T> Trying<T>(System.Func<System.Collections.Generic.IAsyncEnumerable<T>> work) =>
        throw new System.NotSupportedException(NotAsync);
    // </not-exported>

    // A value type that goes on after Trying returns: a value task, or a task or a value task configured for awaiting, or
    // its awaiter.
    private static bool Unfinished(System.Type type) =>
        type == typeof(System.Threading.Tasks.ValueTask) || type == typeof(System.Runtime.CompilerServices.ConfiguredTaskAwaitable) ||
        type == typeof(System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable) || type == typeof(System.Runtime.CompilerServices.TaskAwaiter) ||
        type == typeof(System.Runtime.CompilerServices.ValueTaskAwaiter) ||
        (type.IsGenericType && type.GetGenericTypeDefinition() is var open &&
         (open == typeof(System.Threading.Tasks.ValueTask<>) || open == typeof(System.Runtime.CompilerServices.ConfiguredTaskAwaitable<>) ||
          open == typeof(System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable<>) || open == typeof(System.Runtime.CompilerServices.TaskAwaiter<>) ||
          open == typeof(System.Runtime.CompilerServices.ValueTaskAwaiter<>)));
}
// </exported>
