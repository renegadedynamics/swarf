namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Kerf's warnings about work that went ahead despite a problem (D17): kept on the value an operation gives (its error
/// too, if it failed after warning), not dropped. From Kerf 0.11 (its unit ERR, decisions 3031 to 3036) Kerf has no
/// ambient capture: a warning is on the result of the step that raised it and on the object that step made, and every
/// object made from it carries it too; a warning with nowhere to go is thrown, as the failure it would otherwise hide. So a
/// node's value has two kinds: those of results Swarf's code went on with, given here by <see cref="Warned.Kept"/> (which
/// the exported program shares, so one call serves both), and those its value's objects carry that no node has said yet
/// (<see cref="Carried"/>): what a shorthand or an operator raised, and what the node's inputs carried is theirs, said
/// where they were made. Each keeps Kerf's code and shapes, so <see cref="Explain"/> says it in Swarf's words, with Kerf's
/// as the detail.
/// </summary>
public static class KerfWarnings
{
    // The scope a piece of work runs in, and the warnings of the results kept in it (a probe's never reach it: Warned.Trying
    // keeps none).
    private sealed class Scope(bool surface = false)
    {
        // A surface's (Taken): it is given the warnings of every volume read in it too, as it shows those figures.
        public bool Surface { get; } = surface;

        public List<Kerf.Diagnostic> Kept { get; } = [];
    }

    // Every warning a node has said, by Kerf's diagnostic itself: an object carries the warnings of every step before it,
    // the same diagnostics, so a node says only those no node before it said (a Move after a shell says nothing of the
    // shell's). Weak, so a warning goes when nothing holds it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Kerf.Diagnostic, object> Attributed = [];
    private static readonly object SaidMark = new();

    private static readonly AsyncLocal<Scope?> Current = new();

    /// <summary>Whether this flow is in a node's work, or other work that gathers Kerf's warnings to say
    /// (<see cref="Gathered{T}"/>), whose scope captures what Kerf raises.</summary>
    internal static bool InNode => Current.Value is not null;

    /// <summary>Whether a node says this diagnostic of Kerf's: a warning, or an info (Kerf 0.12.0, its decision 3371), which
    /// is said as a note (<see cref="Notice.Note"/>).</summary>
    /// <remarks>
    /// Not two of its infos, from Kerf 0.13.0, which say how it worked and nothing of the part: the tolerance it took where it was
    /// given none, which nearly every fillet, shell and thicken would say, and a loft's round side left in several faces. A
    /// tolerance large enough to lose detail is a warning of its own (<c>modeling.tolerance-large</c>).
    /// </remarks>
    public static bool Said(Kerf.Diagnostic d) => d.Severity is Kerf.Severity.Warning ||
        d.Severity is Kerf.Severity.Info && d.Code.Value is not ("modeling.tolerance-applied" or "modeling.loft-faces-split");

    // Swarf's code gives the warnings of the Kerf results it goes on with to Warned.Kept, which passes them here: set
    // before the first scope is opened, as nothing is kept outside one.
    static KerfWarnings() => Warned.Relay = Keep;

    // The warnings of a result Kerf gave that the work goes on with, kept for the node's value; outside a node's work, or
    // within a probe (Warned.Trying keeps none), kept nowhere. Said once, however often they are given (With).
    private static void Keep(IEnumerable<Kerf.Diagnostic> warnings)
    {
        if (Current.Value is { } scope)
        {
            lock (scope.Kept)
            {
                scope.Kept.AddRange(warnings.Where(Said));
            }
        }
    }

    /// <summary>Runs <paramref name="work"/>, keeping the warnings Kerf gave in it on what it gives: those of the results it
    /// went on with, and those its value's objects carry that no node has said (<see cref="Carried"/>).</summary>
    public static Value Around(Func<Value> work)
    {
        // A node's work within another's (a sketch's solve in its node) says its own; the outer node's value, made from
        // the inner's, carries the same diagnostics, which are said already, so said once. What the node's own work kept
        // is always its own to say, even where another node said the same diagnostic: a figure cached with its warnings
        // gives every node whose decision rests on it the same objects, and each such node must say them.
        var (value, warnings) = Gather(work);
        return With(value, Owned(warnings, Carried(value)));
    }

    /// <summary>
    /// The warnings Kerf's objects in <paramref name="value"/> carry (from Kerf 0.11 an object carries the warnings of every
    /// step that made it and its inputs, its decision 3032): a solid's, a sketch's, a surface's, a curve's, and those of every value in a
    /// list or a group, each once.
    /// </summary>
    internal static IReadOnlyList<Kerf.Diagnostic> Carried(Value value)
    {
        var carried = new List<Kerf.Diagnostic>();
        var seen = new HashSet<Kerf.Diagnostic>(ReferenceEqualityComparer.Instance);
        void Add(IEnumerable<Kerf.Diagnostic> warnings)
        {
            foreach (var w in warnings)
            {
                if (Said(w) && seen.Add(w))
                {
                    carried.Add(w);
                }
            }
        }

        var pending = new Stack<Value>([value]);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case PartValue p:
                    Add(p.Part.Warnings);
                    break;
                case SketchValue s:
                    Add(s.Sketch.Warnings);
                    break;
                case SurfaceValue f:
                    Add(f.Shown.Warnings);
                    break;
                case PlacedValue placed:
                    pending.Push(placed.Placed);
                    break;
                case AssemblyValue assembly:
                    foreach (var part in assembly.Parts)
                    {
                        pending.Push(part.Placed);
                    }

                    break;
                case CurveValue c:
                    foreach (var segment in c.Segments)
                    {
                        Add(segment.Warnings);
                    }

                    break;
                case ListValue l:
                    foreach (var item in l.Items)
                    {
                        pending.Push(item);
                    }

                    break;
                case GroupValue g:
                    foreach (var named in g.Named.Values)
                    {
                        pending.Push(named);
                    }

                    if (g.Shape is { } shape)
                    {
                        pending.Push(shape);
                    }

                    break;
            }
        }

        return carried;
    }

    // A node's warnings, each once, now said: all it kept itself, and of what its value's objects carry, those no node
    // has said yet, so a node after it that only carries them doesn't say them again.
    private static IReadOnlyList<Kerf.Diagnostic> Owned(IEnumerable<Kerf.Diagnostic> kept, IEnumerable<Kerf.Diagnostic> carried)
    {
        var owned = new List<Kerf.Diagnostic>();
        var seen = new HashSet<Kerf.Diagnostic>(ReferenceEqualityComparer.Instance);
        foreach (var w in kept)
        {
            if (seen.Add(w))
            {
                owned.Add(w);
            }
        }

        foreach (var w in carried)
        {
            if (seen.Add(w) && !Attributed.TryGetValue(w, out _))
            {
                owned.Add(w);
            }
        }

        foreach (var w in owned)
        {
            Attributed.AddOrUpdate(w, SaidMark);
        }

        return owned;
    }

    /// <summary>
    /// Runs <paramref name="work"/> as a node's work is run (<see cref="Around"/>), for work outside a node that must say
    /// what Kerf warned in it (Make editable): what it gives, and every warning Kerf raised in it or gave on a result it went
    /// on with (<see cref="Warned.Kept"/>), but a probe's, for the caller to say.
    /// </summary>
    public static (T Value, IReadOnlyList<Kerf.Diagnostic> Warnings) Gathered<T>(Func<T> work)
    {
        // Within a node's work (or other gathering), Kerf's scope there captures what the shorthands raise here too, and
        // the node would say them as well as this caller: twice. The caller's are given as nobody's else, so refused here.
        if (Current.Value is not null)
        {
            throw new InvalidOperationException("KerfWarnings.Gathered is for work outside a node's: within one, what Kerf raises is the node's, and would be said twice.");
        }

        return Gather(work);
    }

    /// <summary>
    /// Runs a call of Kerf's made outside a node's work (a surface: the print face, Measure, Check fit, an export, the
    /// inspector, the assistants), and gives what it gave with every warning Kerf raised in it, gave on a result it went on
    /// with (<see cref="Warned.Kept"/>), or carried on a volume it read (<see cref="Operations.Volumes.Figure.Warnings"/>),
    /// but a probe's: for the surface to say (<see cref="Said"/>). The one way a surface calls Kerf's measuring and checking.
    /// </summary>
    /// <remarks>
    /// Within a node's work, or within another surface's taking (Check fit's measure of a print face), no second capture is
    /// opened and nothing is given: what Kerf raises is the outer scope's already, and given here too it would be said twice.
    /// From Kerf 0.11 there is no capture of Kerf's to open: what is given is what was kept, as Kerf puts each warning on a
    /// result or an object, or throws it.
    /// </remarks>
    public static Taken<T> Taken<T>(Func<T> work)
    {
        if (Current.Value is not null)
        {
            return new Taken<T>(Raising(work), []);
        }

        var (value, warnings) = Gather(() => Raising(work), surface: true);
        return new Taken<T>(value, warnings);
    }

    // The work, and what a test raises in it as a Kerf call would (KerfSeam.Raising): into whatever scope is open.
    private static T Raising<T>(Func<T> work)
    {
        var value = work();
        if (KerfSeam.Raised is { Count: > 0 } raised)
        {
            Keep(raised);
        }

        return value;
    }

    // Taken is synchronous only: what asynchronous work does after its task is returned would be outside the capture, and
    // lost. Refused where it is written, as a probe is.
    private const string TakenNotAsync = "Taken captures Kerf's warnings only while its work runs, on this flow: take each synchronous step instead.";

    [Obsolete(TakenNotAsync, error: true)]
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Taken<Task> Taken(Func<Task> work) => throw new NotSupportedException(TakenNotAsync);

    [Obsolete(TakenNotAsync, error: true)]
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Taken<Task<T>> Taken<T>(Func<Task<T>> work) => throw new NotSupportedException(TakenNotAsync);

    [Obsolete(TakenNotAsync, error: true)]
    public static Taken<ValueTask<T>> Taken<T>(Func<ValueTask<T>> work) => throw new NotSupportedException(TakenNotAsync);

    /// <summary>
    /// A node's own work, as the evaluator runs it (<see cref="Around"/>), never inside a scope it inherited. A node's work
    /// is begun only by the evaluator, outside any node, so a scope of Swarf's already open here came with whoever started
    /// the computation (a scheduler running it inline, or a task carrying the starter's flow): it is set aside for the
    /// work, which opens a scope of its own at the root, so the node says its warnings once, on its own value. The
    /// starter's own capture of Kerf's still hears what Kerf raises in the node (over-loud, never lost); what is kept on
    /// results stays the node's alone. Nothing else of the flow is set aside: a node needs the test seams and Kerf's other
    /// flowing settings.
    /// </summary>
    /// <remarks>
    /// Never thrown on: a node's correct result is never lost to a fault of where it was started. It is told to
    /// <see cref="Inherited"/> (the tests', which fails the test) and to the trace. A capture of Kerf's open where the work
    /// began (the set-aside scope's own, or a bare one, not Swarf's, so not seen here) stays the parent of the node's own,
    /// and hears what Kerf raises in it too: over-loud, never lost.
    /// </remarks>
    public static Value ForNode(Func<Value> work)
    {
        var inherited = Current.Value;
        if (inherited is null)
        {
            return Around(work);
        }

        const string said = "A node's work began inside another's warning scope, which it would have inherited; it was set aside.";
        System.Diagnostics.Trace.TraceWarning(said);
        Inherited?.Invoke(said);
        Current.Value = null;
        try
        {
            return Around(work);
        }
        finally
        {
            Current.Value = inherited;
        }
    }

    /// <summary>Told when a node's work began inside a scope it would have inherited (<see cref="ForNode"/>): null in the app;
    /// the tests arm it, for every test, to fail the test that does it, as no path Swarf has should.</summary>
    internal static Action<string>? Inherited { get; set; }

    /// <summary>A figure's warnings (a volume's), read in a surface's taking: given it, as it shows the figure. In a node's
    /// work nothing is given: a node is given them only where its own decision reads them (Volumes.ForDecision).</summary>
    internal static void Figure(IReadOnlyList<Kerf.Diagnostic> warnings)
    {
        if (warnings.Count > 0 && Current.Value is { Surface: true } scope)
        {
            lock (scope.Kept)
            {
                scope.Kept.AddRange(warnings);
            }
        }
    }

    /// <summary>
    /// Kerf's warnings as a surface says them (<see cref="Said(IEnumerable{ValueTuple{Kerf.Diagnostic, string}}, string, string, IEnumerable{Notice})"/>),
    /// where the surface can't tell where each arose.
    /// </summary>
    public static IReadOnlyList<Notice> Said(IEnumerable<Kerf.Diagnostic> warnings, string operation, string? noun = null, IEnumerable<Notice>? already = null) =>
        Said(warnings.Select(w => (w, (string?)null)), operation, noun, already);

    /// <summary>
    /// Kerf's warnings as a surface says them, each with where it arose (a pair's names, a body's), where the surface knows:
    /// the same words under the same code are one notice, counted by how many times Kerf raised them (each raise is one of
    /// Kerf's diagnostics, the same object in every scope that heard it, so a figure read three times is still one) and
    /// naming every place they arose and every shape Kerf named, as a node's value says a repeat ("said once, counted").
    /// None already said among <paramref name="already"/> (the same Kerf words as a notice's detail). Each is said for
    /// <paramref name="operation"/> by <see cref="Explain"/> where it knows the code, and otherwise plainly with Kerf's code
    /// and words, never dropped.
    /// </summary>
    /// <remarks>
    /// The count rests on one raise being one diagnostic. It would count too many if Kerf both carried a warning on a result
    /// and raised a copy of it, downgraded, into the scopes (as Warn's newer record may), and that result's warnings were
    /// passed on through <see cref="Warned.Kept"/> within the taking: the two are different objects. It would count too few
    /// if Kerf reused one diagnostic object for separate raises. Neither is reachable today.
    /// </remarks>
    public static IReadOnlyList<Notice> Said(IEnumerable<(Kerf.Diagnostic Warning, string? At)> warnings, string operation, string? noun = null,
                                             IEnumerable<Notice>? already = null)
    {
        var said = (already ?? []).Select(n => InWords.OfKerf(n.Detail)).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var fresh = warnings.Where(w => Said(w.Warning) && ErrorValue.Words(w.Warning.Message) is { } words && !said.Contains(words))
                            .GroupBy(w => (w.Warning.Code.Value, w.Warning.Message))
                            .Select(g => Notice.From(g.First().Warning) with
                            {
                                Count = g.Select(w => w.Warning).Distinct(ReferenceEqualityComparer.Instance).Count(),
                                Where = [.. g.SelectMany(w => (IEnumerable<Place>)[.. w.At is { } at ? [new Place(at)] : Array.Empty<Place>(), .. Place.Of(w.Warning.Shapes)])
                                             .DistinctBy(p => (p.Kind, p.Description))],
                            })
                            .ToList();
        return Explain.Notices(operation, null, null, fresh, noun);
    }

    private static (T Value, IReadOnlyList<Kerf.Diagnostic> Warnings) Gather<T>(Func<T> work, bool surface = false)
    {
        var outer = Current.Value;
        var scope = new Scope(surface);
        Current.Value = scope;
        T value;
        try
        {
            value = work();
        }
        finally
        {
            Current.Value = outer;
        }

        lock (scope.Kept)
        {
            return (value, [.. scope.Kept]);
        }
    }

    /// <summary>
    /// A call Swarf makes only to find something out and then throws away (trying a selector's steps one at a time to
    /// name the one that fails): whatever Kerf warns in it isn't about the node's result, so it isn't kept.
    /// </summary>
    public static T Probe<T>(Func<T> work) => Warned.Trying(work);

    // A probe is a trial (Warned.Trying), so synchronous only, for the same reason: what asynchronous work does after the
    // probe returns would be counted as the node's. Refused where it is written, as Warned.Trying refuses it.
    private const string NotAsync = "A probe keeps no warnings only while its work runs, on this thread: probe each synchronous step instead.";

    [Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Task Probe(Func<Task> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Task<T> Probe<T>(Func<Task<T>> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static ValueTask Probe(Func<ValueTask> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static ValueTask<T> Probe<T>(Func<ValueTask<T>> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static IAsyncEnumerable<T> Probe<T>(Func<IAsyncEnumerable<T>> work) => throw new NotSupportedException(NotAsync);

    private static bool MayHaveGaps(Kerf.Diagnostic warning) => warning.Code.Value == "boolean.made-again-closed" && warning.Severity == Kerf.Severity.Warning;

    private static double Gaps(Kerf.Diagnostic warning) => warning.Values.Where(v => v.Name == "gaps-left").Select(v => v.Value).FirstOrDefault();

    /// <summary>
    /// The value with Kerf's raised warnings added: one that is already a warning of the value's (Kerf gives a result's
    /// warning both ways) is the same warning, not another; one raised several times is one warning, counted. The same is
    /// told by Kerf's words, not its code, as a value's own notices may carry a warning in Swarf's words under another code
    /// with Kerf's as the detail.
    /// </summary>
    public static Value With(Value value, IReadOnlyList<Kerf.Diagnostic> raised)
    {
        // Where Swarf's own warning says what one of Kerf's does, Kerf's isn't said beside it.
        if (value.Warnings.Count > 0 && value.Warnings.SelectMany(w => Warned.Instead(w.Code)).ToHashSet(StringComparer.Ordinal) is { Count: > 0 } better)
        {
            value = value.Warnings.Any(w => better.Contains(w.Code)) ? value with { Warnings = [.. value.Warnings.Where(w => !better.Contains(w.Code))] } : value;
            raised = [.. raised.Where(w => !better.Contains(w.Code.Value))];
        }

        if (raised.Count == 0)
        {
            return value;
        }

        var already = value.Warnings.Select(w => w.Detail).OfType<string>().GroupBy(d => d, StringComparer.Ordinal)
                           .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var more = new List<(Kerf.Diagnostic Warning, int Count)>();
        foreach (var warning in raised)
        {
            var words = warning.Message;
            if (words is not null && already.TryGetValue(words, out var left) && left > 0)
            {
                already[words] = left - 1;
                continue;
            }

            var at = more.FindIndex(m => m.Warning.Code == warning.Code && m.Warning.Message == words);
            // Several steps of one node that may each have left tiny gaps say one thing of what it made: the most of them.
            if (at < 0 && MayHaveGaps(warning) && more.FindIndex(m => MayHaveGaps(m.Warning)) is >= 0 and var other)
            {
                more[other] = Gaps(warning) > Gaps(more[other].Warning) ? (warning, 1) : more[other];
                continue;
            }

            if (at >= 0)
            {
                more[at] = (more[at].Warning, more[at].Count + 1);
            }
            else if (ErrorValue.Words(words) is not null)
            {
                more.Add((warning, 1));
            }
        }

        return more.Count == 0 ? value : value with
        {
            Warnings = [.. value.Warnings, .. more.Select(m => Notice.From(m.Warning) with { Count = m.Count })],
        };
    }
}

/// <summary>What a call of Kerf's outside a node's work gave (<see cref="KerfWarnings.Taken{T}"/>), with every warning
/// Kerf raised in it, for the surface that made it to say; none where it was taken inside a node's or another's.</summary>
public readonly record struct Taken<T>(T Value, IReadOnlyList<Kerf.Diagnostic> Warnings);

/// <summary>
/// A node's work begun inside a warning scope it would have inherited (<see cref="KerfWarnings.ForNode"/>): thrown only by
/// the tests' guard (the app sets the scope aside and goes on), so a store that is strict lets it through to the test that
/// caused it rather than making it an error on the nodes.
/// </summary>
public sealed class InheritedScopeException(string message) : InvalidOperationException(message);

