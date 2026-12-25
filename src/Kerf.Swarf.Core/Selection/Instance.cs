using Kerf.Modeling;
using Kerf.Topology;
// The exported code holds Expectation in a nested class Selections (CSharpExport): so written here too, it reads the same
// in Swarf and in the exported program.
using Selections = Kerf.Swarf.Core.Selection;

namespace Kerf.Swarf.Core.Selection;

// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9, C14) as a nested class Instance, wherever the program has a selector in a function's or a
// loop's body, or one that remembers nothing: so Swarf and the exported program name an instance in the same words, order
// ways alike and warn with one code and the same words. Between the markers only Kerf, System and LINQ are used, with
// names written in full where the exported file has no using for them.

/// <summary>
/// Which instance of a block the exported program is in (C14): the way Swarf keys a selector's cases by
/// (<see cref="Graphs.Ways"/>), kept as the program runs, and the check of a selection against its case for that way.
/// Swarf's own words for an instance, its order of ways and its not-remembered and cases-full warnings live here, so the
/// app and the exported code share them.
/// </summary>
public static class Instance
{
    // <exported>
    // The way the code is in now, and the same in words, innermost first ("as big calls it in pass 3 of again"); null
    // outside every call and loop. Kept with the flow of the work, not with the thread it is on: a body that a reader's
    // edit runs on another thread (a Task, Parallel) keeps the way it was started in, rather than losing it and being
    // checked against nothing.
    private static readonly System.Threading.AsyncLocal<(string Way, string Named)?> Current = new();

    /// <summary>A call's instance in words, as Swarf names it.</summary>
    public static string CallWords(string call) => $"as {call} calls it";

    /// <summary>A loop's pass in words, as Swarf names it: counted from 1.</summary>
    public static string PassWords(string loop, int pass) => $"in pass {pass + 1} of {loop}";

    // The call about to be entered: set by Call while the call's arguments are worked out, which are the caller's (Swarf
    // works them out in the caller's instance, then enters the call), and taken by Entered as the function's body begins.
    private static readonly System.Threading.AsyncLocal<(string Call, string Name)?> Calling = new();

    /// <summary>Runs a call of a function as the call node <paramref name="call"/> (its id) makes it: its arguments are worked
    /// out where the caller is, and its body, from <see cref="Entered"/>, as this call, so the selections in it are checked
    /// against what Swarf remembers for this call.</summary>
    public static T Call<T>(string call, string name, System.Func<T> make)
    {
        var was = Calling.Value;
        Calling.Value = (call, name);
        try
        {
            return make();
        }
        finally
        {
            Calling.Value = was;
        }
    }

    /// <summary>The first line of a function whose body checks selections: from here to the body's end the code is in the
    /// call that <see cref="Call"/> is making, or in no instance Swarf knows where the function is called otherwise.</summary>
    public static System.IDisposable Entered()
    {
        var was = Current.Value;
        var calling = Calling.Value;
        Calling.Value = null;
        Current.Value = calling is not { } call ? null
            : was is { } at ? ($"{at.Way}/{call.Call}", $"{CallWords(call.Name)} {at.Named}")
            : (call.Call, CallWords(call.Name));
        return new Left(was);
    }

    /// <summary>Enters a pass of the loop <paramref name="loop"/> (its id), until the result is disposed at the pass's end, so
    /// the selections in its body are checked against what Swarf remembers for this pass.</summary>
    public static System.IDisposable Pass(string loop, string name, int pass)
    {
        var was = Current.Value;
        var segment = $"{loop}#{pass.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        Current.Value = was is { } at ? ($"{at.Way}/{segment}", $"{PassWords(name, pass)} {at.Named}") : (segment, PassWords(name, pass));
        return new Left(was);
    }

    private sealed class Left((string Way, string Named)? was) : System.IDisposable
    {
        public void Dispose() => Current.Value = was;
    }

    /// <summary>What a selector in a function's or a loop's body remembers, by way: what it selected for each call and pass,
    /// and, where it holds the most a selector keeps, the last way it holds.</summary>
    public sealed class Cases(string what, string? fullAfter = null, bool axis = false) : System.Collections.Generic.Dictionary<string, Selections.Expectation>(System.StringComparer.Ordinal)
    {
        /// <summary>"edges" or "faces".</summary>
        public string What => what;

        /// <summary>Whether an axis is taken from what it selects, so that which way its line runs is checked too.</summary>
        public bool Axis => axis;

        /// <summary>The last way kept, where the selector holds the most it keeps: an instance after it can't be checked.</summary>
        public string? FullAfter => fullAfter;
    }

    /// <summary>The warning on a selection whose selector remembers nothing for it (D6, C14).</summary>
    public const string NotRemembered = "swarf.selection-not-remembered";

    /// <summary>The warning on an instance beyond the most cases a selector keeps (C14).</summary>
    public const string CasesFull = "swarf.selection-cases-full";

    /// <summary>The most cases one selector keeps.</summary>
    public const int Most = 8192;

    /// <summary>Swarf's words for a selection whose selector remembers nothing for it.</summary>
    public static string NotRememberedWords(string what) =>
        what == "places"
            ? "Where this was taken when it was made isn't recorded, so it can't warn if that changes."
            : $"What these {what} were when the selector was made isn't recorded, so it can't warn if they change.";

    /// <summary>Swarf's words for an instance beyond the most cases a selector keeps, naming it.</summary>
    public static string CasesFullWords(string named) =>
        $"This selector remembers {Most.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} cases, the most it keeps, so this one ({named}) can't be checked against anything.";

    /// <summary>
    /// A selection in a function's or a loop's body checked against what its selector remembers for the instance the code is
    /// in, as Swarf checks it: where it differs, Swarf's warning; where nothing is remembered for it, or the code is in no
    /// instance Swarf knows (a body run from outside the model's own calls), the warning that it can't be checked, never a
    /// check against another instance's case. Each warning names the instance. The selection is given back as it is; one
    /// of nothing is refused, as Swarf refuses it (swarf.selects-nothing).
    /// </summary>
    public static ShapeList<T> Checked<T>(ShapeList<T> selection, ModelShape shape, Cases cases) where T : IShape
    {
        if (selection.Count == 0)
        {
            throw Selections.NothingSelected.Of(cases.What);
        }

        Check(() => Selections.Expectation.Of(selection, shape), cases);
        return selection;
    }

    /// <summary>What a node's rule took in a function's or a loop's body, checked as a selection there is.</summary>
    public static void CheckedPlaces(string kind, System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D> places, int chosen,
                                     System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Kerf.Geometry.Point3D>> others,
                                     (System.Collections.Generic.IReadOnlyList<(Edge Edge, bool Down)> Run, double Into, System.Collections.Generic.IReadOnlyList<(int Edge, double Part)> On, System.Func<double, Kerf.Geometry.Point3D> At) course,
                                     (System.Collections.Generic.IReadOnlyList<double[]> All, int Chosen, Kerf.Geometry.Vector3D? Near)? among,
                                     ModelShape? shape, ModelShape? of, Cases cases) =>
        Check(() => Selections.Expectation.OfPlaces(kind, places, chosen, others, course, among, shape, of), cases, among is null && kind is ("made" or "made-start"));

    // Something worked out now against what is remembered of it for the instance the code is in; where there was nothing to
    // choose there, it isn't missed that nothing is remembered.
    private static void Check(System.Func<Selections.Expectation> now, Cases cases, bool nothingChosen = false)
    {
        if (nothingChosen && (Current.Value is not { } here || !cases.ContainsKey(here.Way)))
        {
            return;
        }

        if (Current.Value is not { } at)
        {
            Warned.Add(NotRemembered, $"Outside the model's own calls and passes, so Swarf remembers nothing for it: {NotRememberedWords(cases.What)}");
        }
        else if (cases.TryGetValue(at.Way, out var then))
        {
            if (then.Differences(now(), cases.What, cases.Axis) is { } difference)
            {
                Warned.Add(Selections.Expectation.SelectionChanged, $"{Capital(at.Named)}: {difference}");
            }
        }
        else if (cases.FullAfter is { } last && Compare(at.Way, last) > 0)
        {
            Warned.Add(CasesFull, CasesFullWords(at.Named));
        }
        else
        {
            Warned.Add(NotRemembered, $"{Capital(at.Named)}: {NotRememberedWords(cases.What)}");
        }
    }

    /// <summary>What a Joint frame remembers for each call and pass, by Swarf's way to it, as <see cref="Cases"/> holds a selector's.</summary>
    public sealed class FrameCases(string what, string? fullAfter = null) : System.Collections.Generic.Dictionary<string, FrameMemory.Held>(System.StringComparer.Ordinal)
    {
        /// <summary>"places".</summary>
        public string What => what;

        /// <summary>The last way kept, where it holds the most that are kept.</summary>
        public string? FullAfter => fullAfter;
    }

    /// <summary>A Joint frame in a function's or a loop's body checked against what its node remembers for the instance the code is in.</summary>
    public static void CheckedFrame(FrameMemory.Held now, FrameCases cases)
    {
        if (Current.Value is not { } at)
        {
            Warned.Add(NotRemembered, $"Outside the model's own calls and passes, so Swarf remembers nothing for it: {NotRememberedWords(cases.What)}");
        }
        else if (cases.TryGetValue(at.Way, out var then))
        {
            if (FrameMemory.Differences(then, now) is { } difference)
            {
                Warned.Add(FrameMemory.Changed, $"{Capital(at.Named)}: {difference}");
            }
        }
        else if (cases.FullAfter is { } last && Compare(at.Way, last) > 0)
        {
            Warned.Add(CasesFull, CasesFullWords(at.Named));
        }
        else
        {
            Warned.Add(NotRemembered, $"{Capital(at.Named)}: {NotRememberedWords(cases.What)}");
        }
    }

    /// <summary>What a node took, outside every function and loop, where it remembers nothing: Swarf's warning,
    /// unless there was nothing to choose.</summary>
    /// <param name="kind">What it took (<see cref="Selections.Expectation.Places"/>).</param>
    /// <param name="among">Whether it was one of several.</param>
    public static void NoPlacesRemembered(string kind, bool among = false)
    {
        if (among || kind != "made")
        {
            Warned.Add(NotRemembered, NotRememberedWords("places"));
        }
    }

    /// <summary>A selection outside every function and loop whose selector remembers nothing: Swarf's warning, as Swarf
    /// gives it, and the selection given back as it is; one of nothing refused, as Swarf refuses it.</summary>
    public static ShapeList<T> NothingRemembered<T>(ShapeList<T> selection, string what) where T : IShape
    {
        if (selection.Count == 0)
        {
            throw Selections.NothingSelected.Of(what);
        }

        Warned.Add(NotRemembered, NotRememberedWords(what));
        return selection;
    }

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    /// <summary>Swarf's order of ways: segment by segment, a loop's passes by their number, anything else ordinally, and a
    /// way before every way it leads to.</summary>
    public static int Compare(string x, string y)
    {
        var (a, b) = (x.Split('/'), y.Split('/'));
        for (var i = 0; i < System.Math.Min(a.Length, b.Length); i++)
        {
            var c = Segment(a[i], b[i]);
            if (c != 0)
            {
                return c;
            }
        }

        return a.Length.CompareTo(b.Length);
    }

    private static int Segment(string a, string b)
    {
        var (ha, hb) = (a.IndexOf('#', System.StringComparison.Ordinal), b.IndexOf('#', System.StringComparison.Ordinal));
        if (ha >= 0 && hb >= 0 && string.CompareOrdinal(a, 0, b, 0, System.Math.Max(ha, hb)) == 0 && ha == hb &&
            int.TryParse(a.AsSpan(ha + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pa) &&
            int.TryParse(b.AsSpan(hb + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pb))
        {
            return pa.CompareTo(pb);
        }

        return string.CompareOrdinal(a, b);
    }
    // </exported>
}
