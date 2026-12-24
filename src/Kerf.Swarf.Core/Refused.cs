// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever that code can refuse or warn: so a refusal in the app and in the exported code is
// one type, with one code and the same words, and the exported code keeps what Swarf would warn of where its caller can
// read it (ExportedSource writes it).
namespace Kerf.Swarf.Core;

// <exported>
/// <summary>What Swarf refuses, thrown where its node would fail (C9): the code Swarf shows, what is wrong, and what to
/// try, as the node says them.</summary>
public sealed class Refused(string code, string said, string tryThis = "") : System.Exception(code + ": " + /*<*/Values.InWords.Plain(/*>*/said/*<*/)/*>*/)
{
    public string Code { get; } = code;

    public string Said { get; } = /*<*/Values.InWords.Plain(/*>*/said/*<*/)/*>*/;

    public string Try { get; } = /*<*/Values.InWords.Plain(/*>*/tryThis/*<*/)/*>*/;
    // <not-exported>

    /// <summary>What it says and what to try as given, each length in them carried as a value (InWords): for its node's error.</summary>
    public (string Said, string Try) Carrying { get; } = (Values.InWords.Checked(said), Values.InWords.Checked(tryThis));
    // </not-exported>

    /// <summary>Kerf's own words, where Kerf refused it: shown under Swarf's, never in their place.</summary>
    public string? Detail { get; init; }

    /// <summary>Whether it was refused only because the time it was given ran out: the same again may work, on a computer less
    /// busy.</summary>
    public bool RanOutOfTime { get; init; }

    /// <summary>Kerf's diagnostics that bear on the refusal beyond its words: where a search or judgement behind it met a
    /// fault in Kerf, Swarf's notice of the step and the fault's own entries (<see cref="KerfFaulted.After"/>), so the
    /// refusal is said with the bug after it (<see cref="KerfFaults"/>).</summary>
    public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Diagnostics { get; init; } = [];

    /// <summary>The refusal, where a value of <typeparamref name="T"/> is wanted: thrown where the node fails, so the code
    /// goes no further, as the graph doesn't.</summary>
    public static T Throw<T>(string code, string said, string tryThis = "") => throw new Refused(code, said, tryThis);
}

/// <summary>
/// The one rule for a bug in Kerf (C10): <c>engine.fault</c>, an exception from inside Kerf's engine that isn't one of OCCT's
/// failures. It is never the maker's size or shape, so no search or judgement of Swarf's over Kerf's results takes it as a
/// figure that doesn't fit, a shape that can't be made, an overlap or a doubt: meeting one ends the work
/// (<see cref="KerfFaulted"/>). Kerf composes a failure that met one after the size asked as the size asked's own, then a
/// notice of the step (<c>fillet.interrupted</c>, <c>modeling.fillet-interrupted</c>; Kerf 0.10.0-offline.14, its decision
/// 12304), then the fault's own entries; Swarf composes its own searches' the same way, with its notice
/// <c>swarf.search-interrupted</c>. Read by code, never by words.
/// </summary>
public static class KerfFaults
{
    /// <summary>Kerf's code for a bug in its engine.</summary>
    public const string Fault = "kerf.engine-fault";

    /// <summary>Swarf's notice that a step of its own search or judgement met a fault in Kerf.</summary>
    public const string Interrupted = "swarf.search-interrupted";

    // The notices, each followed by the fault's own entries: Kerf's two, and Swarf's. Listed, not matched by a pattern, so a
    // new code of Kerf's is never taken for one by its spelling.
    private static readonly string[] Notices = ["fillet.interrupted-by-fault", "modeling.fillet-interrupted", Interrupted];

    /// <summary>Whether a code is the notice that a step after the figure asked met a fault.</summary>
    public static bool IsNotice(string code) => System.Array.IndexOf(Notices, code) >= 0;

    /// <summary>Whether a code is part of Kerf's report of a bug: the fault, or the notice before it.</summary>
    public static bool IsBug(string code) => code == Fault || IsNotice(code);

    /// <summary>Whether Kerf's diagnostics hold a fault.</summary>
    public static bool Holds(System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> diagnostics) =>
        System.Linq.Enumerable.Any(diagnostics, d => d.Code.Value == Fault);

    /// <summary>A Kerf result a search or judgement reads, held to the rule: where it holds a fault, the work ends there
    /// (<paramref name="tried"/>, what was being tried; <paramref name="asked"/>, whether it was the figure asked itself).</summary>
    public static void Check(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> diagnostics, string tried, bool asked = false)
    {
        if (Holds(diagnostics))
        {
            throw new KerfFaulted(tried, diagnostics, asked);
        }
    }

    /// <summary>A trial that failed: false, one that doesn't build, unless it met a fault in Kerf, which ends the search.
    /// Given the trial's diagnostics, never its result, so the result stays the trial's own.</summary>
    public static bool Unbuilt(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> diagnostics, string tried)
    {
        Check(diagnostics, tried);
        return false;
    }

    /// <summary>Whether an exception is a bug in Kerf, so never to be read as a size or a shape (<see cref="Whose"/>).</summary>
    public static bool IsKerfBug(System.Exception e) => Whose(e) == FaultOf.KerfBug;

    /// <summary>
    /// Whose fault an exception is: the one answer to the question for all of Swarf (C10).
    /// <list type="bullet">
    /// <item><see cref="FaultOf.KerfBug"/>: a fault already met (<see cref="KerfFaulted"/>), what Kerf itself calls its bug
    /// (<see cref="KerfMarks.Bug"/>: its failure holding <c>kerf.engine-fault</c>, or an exception it marked), or an
    /// exception of a bug's kind (<see cref="KerfMarks.BugKind"/>: a null reference, a bad cast, an index or argument out of
    /// range, a division by zero) thrown inside Kerf and not marked by Kerf.</item>
    /// <item><see cref="FaultOf.KerfRefused"/>: Kerf's own failure (its <c>ModelingException</c>, <see cref="KerfMarks.Refusal"/>),
    /// an argument error Kerf calls the caller's (<see cref="KerfMarks.Argument"/>: a size out of range, refused before any
    /// geometry, Kerf 0.12's <c>Whose.Caller</c>), or any other exception thrown inside Kerf: a refusal of what it was
    /// asked, which a search may read as a size or a shape.</item>
    /// <item><see cref="FaultOf.Swarf"/>: anything thrown in Swarf's own code, a null reference among them, which is
    /// never put on Kerf nor read as a size or a shape.</item>
    /// <item><see cref="FaultOf.Unknown"/>: thrown where this build can't read the frames that would say whose it is: a
    /// build that drops frames (the web app compiled ahead of time keeps no frame of a method that threw, only of the one
    /// that caught), a frame whose method it can't name before any of Kerf's or Swarf's, or no frames kept at all.</item>
    /// </list>
    /// What Kerf marks is told by the exception alone, in every build. Otherwise where it was thrown is the innermost frame
    /// of Kerf's or Swarf's code (a frame of .NET's own, a LINQ call or a collection, belongs to whoever called it); an
    /// exception rethrown across a task keeps its first frames. With every frame read and none of either (an exception
    /// never thrown, or thrown in .NET's code alone), it is Swarf's: putting it on Kerf would need evidence there isn't. A
    /// frame that can't be read is never passed over, and a build that drops frames is never read: either may hide Kerf's.
    /// One hole no build can see: a small method of Kerf's the runtime has inlined into Swarf's caller leaves no frame of
    /// its own, so what it throws, unmarked, reads as Swarf's (C10; a reason for the request that Kerf mark its bugs).
    /// </summary>
    public static FaultOf Whose(System.Exception e)
    {
        if (e is KerfFaulted)
        {
            return FaultOf.KerfBug;
        }

        if (e is global::Kerf.Modeling.ModelingException m)
        {
            return Holds(m.Diagnostics) ? FaultOf.KerfBug : FaultOf.KerfRefused;
        }

        // Kerf's own verdict first (Diagnostic.Whose, Kerf 0.11's decision 3035), then the kernel's argument errors, which
        // are of its own types: each told without the frames.
        if (KerfMarks.Bug(e))
        {
            return FaultOf.KerfBug;
        }

        if (KerfMarks.Refusal(e))
        {
            return FaultOf.KerfRefused;
        }

        return ThrownIn(e) switch
        {
            FaultOf.Swarf => FaultOf.Swarf,
            FaultOf.Unknown => FaultOf.Unknown,
            _ => KerfMarks.BugKind(e) ? FaultOf.KerfBug : FaultOf.KerfRefused,
        };
    }

    /// <summary>
    /// Where a search or judgement over Kerf's results caught an exception: a bug in Kerf ends the work as the fault it is
    /// (<see cref="Of"/>); a fault in Swarf's own code, or one whose fault can't be told, goes on as it was thrown, to the
    /// safety net that says it as a fault in Swarf or Kerf; only Kerf's refusal returns, for the caller to read as it reads
    /// a failure.
    /// </summary>
    public static void Sort(System.Exception e, string tried, bool asked = false)
    {
        switch (Whose(e))
        {
            case FaultOf.KerfBug:
                throw Of(e, tried, asked);
            case FaultOf.Swarf or FaultOf.Unknown:
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
                break;
        }
    }

    /// <summary>
    /// What a catch around a call into Kerf (the kernel or Kerf.Modeling) has caught, by Kerf's own marks and
    /// <see cref="Whose"/>, never by its .NET type: Kerf throws the same refusal as one type in one release and another in
    /// the next (an approximation it wouldn't keep unwatched was an <c>InvalidOperationException</c> until Kerf
    /// 0.10.0-offline.21, then an <c>ArithmeticException</c>), so a catch that names types loses Kerf's refusals quietly when
    /// Kerf changes them. Cancellation and running out of memory are never Kerf's to sort: they pass, as everywhere.
    /// </summary>
    public static KerfThrew Threw(System.Exception e) =>
        e is System.OperationCanceledException or System.OutOfMemoryException ? KerfThrew.NotKerfs
        : Whose(e) switch
        {
            FaultOf.KerfRefused => KerfThrew.Refusal,
            FaultOf.KerfBug => KerfThrew.Bug,
            _ => KerfThrew.NotKerfs,
        };

    /// <summary>
    /// <see cref="Threw(System.Exception)"/> at a catch that took <paramref name="e"/>'s type before (<paramref name="asWas"/>):
    /// there an argument exception Kerf doesn't mark, which only its frames would call a bug, stays the refusal the catch
    /// took it as. Kerf.Sketching and Kerf.Modeling refuse sizes with plain argument exceptions (a negative length is an
    /// <c>ArgumentOutOfRangeException</c> thrown inside Kerf.Sketching), so the frames alone are no evidence of a bug where
    /// the catch was written for Kerf's refusals of that type. Only argument exceptions: Kerf refuses nothing with a null
    /// reference, a bad cast, an index or a division, so those thrown inside Kerf are Kerf's bug at every catch. What Kerf
    /// marks is told by its marks alone.
    /// </summary>
    public static KerfThrew Threw(System.Exception e, bool asWas)
    {
        var threw = Threw(e);
        return threw == KerfThrew.Bug && asWas && e is System.ArgumentException && !Marked(e) ? KerfThrew.Refusal : threw;
    }

    // Whether Kerf marked it as its own: a fault already met, Kerf.Modeling's failure, or the kernel's failure or argument
    // error (Whose reads these before any frame).
    private static bool Marked(System.Exception e) => e is KerfFaulted || KerfMarks.Marked(e);

    /// <summary>
    /// The filter of a catch around a call into Kerf (C10): Kerf's refusal and Kerf's bug, whatever type Kerf throws them
    /// as, and anything else only where the catch caught it before (<paramref name="asWas"/>, its old filter by type), so
    /// what isn't Kerf's is caught or let go as it always was. What was caught (<paramref name="threw"/>,
    /// <see cref="Threw(System.Exception, bool)"/>) goes to <see cref="Caught"/> in the catch.
    /// </summary>
    public static bool Catches(System.Exception e, bool asWas, out KerfThrew threw)
    {
        threw = Threw(e, asWas);
        return asWas || threw != KerfThrew.NotKerfs;
    }

    /// <summary>The filter alone, for a catch that sorts what it caught itself (<see cref="Catches(System.Exception, bool, out KerfThrew)"/>).</summary>
    public static bool Catches(System.Exception e, bool asWas) => Catches(e, asWas, out _);

    /// <summary>
    /// In a catch around a call into Kerf, given what its filter found (<see cref="Catches(System.Exception, bool, out KerfThrew)"/>):
    /// a bug in Kerf ends the work, thrown as the fault it is (<see cref="KerfFaulted"/>, <paramref name="tried"/> what was
    /// being done), so it is said as Kerf's and never read as a shape or a size; otherwise <paramref name="threw"/>, for the
    /// catch to say Kerf's refusal in Swarf's words, and to do with anything else what it always did.
    /// </summary>
    public static KerfThrew Caught(System.Exception e, KerfThrew threw, string tried, bool asked = false)
    {
        if (threw == KerfThrew.Bug)
        {
            if (e is KerfFaulted)
            {
                // A fault already met further in: on as it was, with where it was met.
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
            }

            throw Of(e, tried, asked);
        }

        return threw;
    }

    // Whose code threw it, by the innermost frame of Kerf's or Swarf's code: FaultOf.Swarf, FaultOf.KerfRefused for Kerf's
    // (its kind sorts a bug from a refusal), or FaultOf.Unknown where the frames can't say.
    private static FaultOf ThrownIn(System.Exception e)
    {
        // A build that drops the frames that threw can't tell a thrown exception from one never thrown: nothing is read.
        if (!KeepsFrames)
        {
            return FaultOf.Unknown;
        }

        var frames = new System.Diagnostics.StackTrace(e).GetFrames();
        if (frames.Length == 0)
        {
            // Never thrown, it was made by whoever holds it; thrown with no frame kept, where isn't known.
            return string.IsNullOrEmpty(e.StackTrace) ? FaultOf.Swarf : FaultOf.Unknown;
        }

        foreach (var frame in frames)
        {
            if (!Read(frame, out var type))
            {
                return FaultOf.Unknown;
            }

            if (type is null)
            {
                continue;
            }

            if (type.StartsWith("Kerf.Swarf.", System.StringComparison.Ordinal))
            {
                return FaultOf.Swarf;
            }

            if (type.StartsWith("Kerf.", System.StringComparison.Ordinal))
            {
                return FaultOf.KerfRefused;
            }
        }

        return FaultOf.Swarf;
    }

    // Whether this build keeps the frame of a method that threw. The web app compiled ahead of time doesn't: its trace holds
    // only the frames that caught, so the innermost frame read would be Swarf's catch, and a bug in Kerf put on Swarf.
    // Found out once, by throwing from a method that can't be inlined and looking for it, rather than by asking which
    // runtime this is, so a build that drops frames for any reason is caught.
    private static bool KeepsFrames
    {
        get
        {
            // <not-exported>
            if (FramesDropped.Value)
            {
                return false;
            }

            // </not-exported>
            return FramesKept.Value;
        }
    }

    private static readonly System.Lazy<bool> FramesKept = new(() =>
    {
        try
        {
            ThrowToSeeTheFrames();
        }
        catch (System.InvalidOperationException e)
        {
            foreach (var frame in new System.Diagnostics.StackTrace(e).GetFrames())
            {
                if (System.Diagnostics.DiagnosticMethodInfo.Create(frame) is { Name: nameof(ThrowToSeeTheFrames) } method &&
                    method.DeclaringTypeName == typeof(KerfFaults).FullName)
                {
                    return true;
                }
            }
        }

        return false;
    });

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ThrowToSeeTheFrames() => throw new System.InvalidOperationException("Thrown to see whether this build keeps the frame that threw.");

    // The full name of the type whose method a frame is in (null for a method of no type), or false where the frame can't
    // be read. By DiagnosticMethodInfo, which trimming keeps working, not StackFrame.GetMethod, which it may break (IL2026:
    // the trimmed web app's build refused it, and a GetMethod giving null put every exception on Swarf). A frame either
    // can't name is false, never passed over, as it may be Kerf's.
    private static bool Read(System.Diagnostics.StackFrame frame, out string? type)
    {
        var method =
            // <not-exported>
            FrameReader.Value is { } reader ? reader(frame) :
            // </not-exported>
            System.Diagnostics.DiagnosticMethodInfo.Create(frame);
        type = method?.DeclaringTypeName;
        return method is not null;
    }

    // <not-exported>
    // For tests only: the frames read by another reader in place of DiagnosticMethodInfo.Create (one that can't name some
    // frames, as a trimmed build may not), or dropped, as the web app compiled ahead of time drops the frames that threw,
    // so a test shows what such a build says (FaultOfTests; tools/trim-check runs the real builds).
    private static readonly System.Threading.AsyncLocal<System.Func<System.Diagnostics.StackFrame, System.Diagnostics.DiagnosticMethodInfo?>?> FrameReader = new();

    private static readonly System.Threading.AsyncLocal<bool> FramesDropped = new();

    internal static System.IDisposable ReadingFrames(System.Func<System.Diagnostics.StackFrame, System.Diagnostics.DiagnosticMethodInfo?> reader)
    {
        FrameReader.Value = reader;
        return new Restored(() => FrameReader.Value = null);
    }

    internal static System.IDisposable DroppingFrames()
    {
        FramesDropped.Value = true;
        return new Restored(() => FramesDropped.Value = false);
    }

    private sealed class Restored(System.Action restore) : System.IDisposable
    {
        public void Dispose() => restore();
    }

    // </not-exported>
    /// <summary>A bug in Kerf (<see cref="IsKerfBug"/>) as the fault it is, to end the work with.</summary>
    public static KerfFaulted Of(System.Exception e, string tried, bool asked = false) =>
        e as KerfFaulted ?? new KerfFaulted(tried, e is global::Kerf.Modeling.ModelingException m ? m.Diagnostics : [KerfMarks.DiagnosticOf(e)], asked, e);
}

/// <summary>
/// What Kerf itself says of an exception (from Kerf 0.11, its decision 3035: <c>Diagnostic.Whose</c>, which replaced
/// <c>IsKernelFailure</c>, <c>IsKernelArgumentError</c>, <c>IsKernelBug</c> and <c>FromException</c>), and the one mark
/// Whose leaves out that Swarf reads: the kernel's argument errors. Kerf calls those the caller's, a precondition it could
/// have checked (decision 3034); in Swarf the argument is the maker's size, so Kerf refusing it is a refusal, as it was.
/// </summary>
public static class KerfMarks
{
    /// <summary>Kerf's refusal: by its own verdict, its failure thrown where no result could be returned; or an argument
    /// error Kerf calls the caller's (<see cref="Argument"/>), which in Swarf is the model's size or shape, so Kerf refusing
    /// what the model asked of it.</summary>
    public static bool Refusal(System.Exception e) =>
        Unwrapped(e) is KerfRefused { Fault: false } || global::Kerf.Diagnostic.Whose(e) is global::Kerf.Whose.Refusal or global::Kerf.Whose.Caller;

    /// <summary>A bug in Kerf: by its own verdict, its failure holding <c>kerf.engine-fault</c>, an engine failure escaping
    /// it, or an exception it marked, an index past the end of its own collections among them (Kerf 0.12, its decision
    /// 3369).</summary>
    public static bool Bug(System.Exception e) =>
        Unwrapped(e) is KerfRefused { Fault: true } || global::Kerf.Diagnostic.Whose(e) == global::Kerf.Whose.Bug;

    /// <summary>An argument error Kerf threw and calls the caller's (Kerf 0.12's <c>Whose.Caller</c>, its decision 3368,
    /// asked for by Swarf's requests 70, 80 and 81): told by Kerf, trim-safe and the same ahead of time, where Swarf
    /// matched Kerf's internal type names before. .NET's own argument errors, whoever threw them, are never one.</summary>
    public static bool Argument(System.Exception e) => global::Kerf.Diagnostic.Whose(e) == global::Kerf.Whose.Caller;

    /// <summary>Whether Kerf marked the exception as its own, by any of the above.</summary>
    public static bool Marked(System.Exception e) => Refusal(e) || Bug(e) || Argument(e);

    /// <summary>An exception of a kind that, thrown inside Kerf and unmarked, is a bug: the kinds Kerf's own engine catches as
    /// OCCT catches signals.</summary>
    public static bool BugKind(System.Exception e) =>
        Unwrapped(e) is System.NullReferenceException or System.InvalidCastException or System.IndexOutOfRangeException
            or System.ArgumentOutOfRangeException or System.DivideByZeroException;

    /// <summary>The exception as one of Kerf's diagnostics: its failure's error where it is Kerf's failure; otherwise an error
    /// carrying its type and words, under <c>kerf.invalid-argument</c> for the kernel's argument error not of a bug's kind and
    /// <c>kerf.engine-fault</c> for anything else.</summary>
    public static global::Kerf.Diagnostic DiagnosticOf(System.Exception e)
    {
        var inner = Unwrapped(e);
        if (inner is global::Kerf.ResultFailureException failure)
        {
            return failure.Error;
        }

        if (inner is KerfRefused refused)
        {
            return refused.Error;
        }

        var code = Argument(inner) ? global::Kerf.DiagnosticCode.InvalidArgument : global::Kerf.DiagnosticCode.EngineFault;
        return global::Kerf.Diagnostic.Error(code, $"{inner.GetType().Name}: {inner.Message}");
    }

    // What a wrapper holds (a reflected call's, a task's of one), as Kerf's Whose reads it.
    private static System.Exception Unwrapped(System.Exception e)
    {
        while (e is System.Reflection.TargetInvocationException or System.AggregateException { InnerExceptions.Count: 1 } && e.InnerException is { } inner)
        {
            e = inner;
        }

        return e;
    }
}

/// <summary>
/// A failed result of Kerf's that the code can't go on without, thrown with Kerf's own error (<see cref="Warned.Value"/>):
/// Kerf's refusal, or its bug where the error is <c>kerf.engine-fault</c>, as Kerf's own failure thrown is
/// (<see cref="KerfMarks"/>). From Kerf 0.11 reading a failed result's value throws an exception Kerf doesn't mark (its
/// decision 3034), which would be said as a failure Swarf doesn't expect.
/// </summary>
public sealed class KerfRefused(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> diagnostics)
    : System.InvalidOperationException(System.Linq.Enumerable.First(diagnostics, d => d.IsError).ToString())
{
    /// <summary>Kerf's diagnostics on the failure, its error among them.</summary>
    public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Diagnostics { get; } = diagnostics;

    /// <summary>Kerf's error.</summary>
    public global::Kerf.Diagnostic Error => System.Linq.Enumerable.First(Diagnostics, d => d.IsError);

    /// <summary>Whether the error is Kerf's own fault (<c>kerf.engine-fault</c>).</summary>
    public bool Fault => Error.Code == global::Kerf.DiagnosticCode.EngineFault;
}

/// <summary>Whose fault an exception is (<see cref="KerfFaults.Whose"/>).</summary>
public enum FaultOf
{
    /// <summary>A bug in Kerf.</summary>
    KerfBug,

    /// <summary>Kerf's refusal of what it was asked.</summary>
    KerfRefused,

    /// <summary>A fault in Swarf's own code.</summary>
    Swarf,

    /// <summary>Whose it is can't be told: thrown where this build can't read the frames that would say (the web app
    /// compiled ahead of time, which keeps no frame of the method that threw, only of the one that caught; a trimmed build
    /// that kept no name for a frame's method; or no frames at all). It may be a fault in Swarf or in Kerf, or Kerf
    /// refusing what it was asked: never guessed as any, and never read as a size or a shape.</summary>
    Unknown,
}

/// <summary>What a catch around a call into Kerf has caught (<see cref="KerfFaults.Threw"/>).</summary>
public enum KerfThrew
{
    /// <summary>Kerf's refusal of what it was asked: said in Swarf's words.</summary>
    Refusal,

    /// <summary>A bug in Kerf: said as Kerf's.</summary>
    Bug,

    /// <summary>Not Kerf's (Swarf's own, or whose can't be told): the catch does what it always did.</summary>
    NotKerfs,
}

/// <summary>
/// A fault in Kerf met in Swarf's own work over Kerf's results (<see cref="KerfFaults"/>): it ends the work, and goes to
/// where the node's failure is made. <see cref="Asked"/>: the figure asked itself met it, so the failure is the bug, said as
/// Kerf's diagnostics give it; otherwise a step after it did (<see cref="Tried"/>), and the failure is the figure asked's own,
/// then Swarf's notice of the step, then the fault (<see cref="Composed"/>, <see cref="After"/>).
/// </summary>
public sealed class KerfFaulted(string tried, System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> diagnostics, bool asked, System.Exception? inner = null)
    : System.Exception($"Kerf met a fault (a bug) while Swarf tried {tried}.", inner)
{
    /// <summary>What was being tried when the fault was met: "a chamfer of 2 and 0.01 mm, to find the most that fits".</summary>
    public string Tried { get; } = tried;

    /// <summary>Whether the figure asked itself met the fault, rather than a step after it.</summary>
    public bool Asked { get; } = asked;

    /// <summary>Kerf's diagnostics where the fault was met, as Kerf gave them, the fault's own entries among them.</summary>
    public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Diagnostics { get; } = diagnostics;

    /// <summary>Swarf's notice of the step that met the fault.</summary>
    public global::Kerf.Diagnostic Notice =>
        global::Kerf.Diagnostic.Error(new global::Kerf.DiagnosticCode(KerfFaults.Interrupted), $"While Swarf tried {Tried}, Kerf met a fault (a bug); its details follow.");

    /// <summary>The fault's own entries.</summary>
    public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Faults =>
        [.. System.Linq.Enumerable.Where(Diagnostics, d => d.Code.Value == KerfFaults.Fault)];

    /// <summary>The failure as Kerf composes its own: where the figure asked met the fault, Kerf's diagnostics as they are;
    /// else the figure asked's own failure (<paramref name="own"/>, Kerf's diagnostics of it, or none), Swarf's notice, the
    /// fault's own entries.</summary>
    public System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> Composed(System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> own) =>
        Asked ? Diagnostics : [.. own, Notice, .. Faults];

    /// <summary>What a check made after the node built says where it met this fault: what isn't known, and why (the owner's
    /// ruling of 1 December 2026: the node keeps its result, with this as seriously as an error).</summary>
    public string Unknown(string noun, string unknown) => $"A check on this {noun} met a bug in Kerf, so {unknown} isn't known. Report Kerf's fault.";

    /// <summary>What to try about such a check.</summary>
    public const string UnknownTry = "Please report it, with the file: Kerf's words below are for the report. Until then, look it over yourself in the view.";

    /// <summary>The figure asked's own failure as Swarf refuses it, with the notice and the fault after it, where a step
    /// after it met the fault; where the figure asked did, the fault itself, as nothing shows the figure was at fault.</summary>
    public System.Exception After(Refused own) => Asked ? this
        : new Refused(own.Code, own./*<*/Carrying./*>*/Said, own./*<*/Carrying./*>*/Try) { Detail = own.Detail, Diagnostics = [.. own.Diagnostics, Notice, .. Faults] };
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
    // What this Build has said: kept with the flow of the work, not with the thread it is on, as the way Instance keeps is,
    // so a body a reader's edit runs on another thread (a Task, Parallel) says its warnings to the Build that started it.
    // Locked as it is added to, as such bodies may add at once.
    private static readonly System.Threading.AsyncLocal<System.Collections.Generic.List<Warning>?> Current = new();

    // How deep in a trial this thread's work is: its own, so a trial on one thread doesn't hide another's warnings (a
    // trial runs on the thread that asks it).
    [System.ThreadStatic]
    private static int s_trialDepth;

    /// <summary>Whether this thread's work is a trial (<see cref="Trying"/>), whose warnings and doubts aren't the node's.</summary>
    public static bool InTrial => s_trialDepth > 0;

    /// <summary>What was warned of in the last Build begun in this flow of work, in order.</summary>
    public static System.Collections.Generic.IReadOnlyList<Warning> Said
    {
        get
        {
            if (Current.Value is not { } said)
            {
                return [];
            }

            lock (said)
            {
                return [.. said];
            }
        }
    }

    /// <summary>Begins afresh, as Build does first.</summary>
    public static void Begin() => Current.Value = [];

    /// <summary>Keeps a warning, within a Build.</summary>
    public static void Add(string code, string said)
    {
        if (Current.Value is { } kept)
        {
            lock (kept)
            {
                kept.RemoveAll(k => System.Array.IndexOf(Instead(code), k.Code) >= 0);
                kept.Add(new Warning(code, /*<*/Values.InWords.Plain(/*>*/said/*<*/)/*>*/));
            }
        }
    }

    /// <summary>The warnings of Kerf's that one of Swarf's own says already, and better, as it is measured on the solid shown:
    /// said once, in Swarf's words. Where Swarf says nothing, Kerf's is said.</summary>
    public static string[] Instead(string code) => code switch
    {
        "swarf.sweep-strays" => ["modeling.sweep-overshoot"],
        "swarf.sweep-crease" => ["modeling.sweep-creases"],
        "swarf.sweep-rail-leans" => ["modeling.sweep-tilted"],
        "swarf.sweep-rail-spins" => ["modeling.sweep-turns-over"],
        "swarf.thicken-corner-open" or "swarf.thicken-corner-past" => ["modeling.thicken-corner-not-joined"],
        _ => [],
    };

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
    /// The value of a result of Kerf's the code can't go on without, its warnings kept (<see cref="Kept"/>); a failure thrown
    /// with Kerf's own error, as Kerf's refusal (<see cref="KerfRefused"/>), never as a failure Swarf doesn't expect.
    /// </summary>
    public static T Value<T>(global::Kerf.Result<T> result) =>
        Kept(result).TryGetValue(out var value) ? value : throw new KerfRefused(result.Diagnostics);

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
            if (Current.Value is { } said)
            {
                lock (said)
                {
                    if (!System.Linq.Enumerable.Any(said, k => k.Code == w.Code.Value && k.Said == w.Message))
                    {
                        said.Add(new Warning(w.Code.Value, w.Message));
                    }
                }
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
