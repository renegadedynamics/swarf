using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

// ----- What the oracle knows of a model, apart from Swarf

/// <summary>A model's parameters: its numbers by name and its switches (a feature suppressed, a step moved). An edit
/// says what they are after it, and the oracle reads only these, never a Swarf result.</summary>
internal sealed record P(ImmutableSortedDictionary<string, double> Numbers, ImmutableSortedSet<string> Flags)
{
    public static P Of(params (string Name, double Value)[] numbers) =>
        new(numbers.ToImmutableSortedDictionary(n => n.Name, n => n.Value, StringComparer.Ordinal), ImmutableSortedSet.Create<string>(StringComparer.Ordinal));

    public double this[string name] => Numbers.TryGetValue(name, out var x) ? x : throw new KeyNotFoundException($"No parameter {name}.");

    public P With(string name, double value) =>
        Numbers.ContainsKey(name) ? this with { Numbers = Numbers.SetItem(name, value) } : throw new KeyNotFoundException($"No parameter {name}.");

    public P Flag(string flag) => this with { Flags = Flags.Add(flag) };

    public bool Has(string flag) => Flags.Contains(flag);
}

/// <summary>An edge or a face as the oracle sees it: Kerf's own geometry type, the box round it and its length or area,
/// read straight from Kerf's shape.</summary>
internal sealed record El(GeometryKind Type, double[] Min, double[] Max, double Measure)
{
    public const double Tolerance = 1e-3;

    public static El Of(Edge e)
    {
        var b = e.Bounds().Value;
        return new El(e.GeometryKind, [b.Minimum.X, b.Minimum.Y, b.Minimum.Z], [b.Maximum.X, b.Maximum.Y, b.Maximum.Z], e.Length);
    }

    public static El Of(Face f)
    {
        var b = f.Bounds().Value;
        return new El(f.GeometryKind, [b.Minimum.X, b.Minimum.Y, b.Minimum.Z], [b.Maximum.X, b.Maximum.Y, b.Maximum.Z], f.Area);
    }

    public double Centre(int axis) => (Min[axis] + Max[axis]) / 2;

    /// <summary>Whether it lies flat at <paramref name="at"/> along an axis (0 is X): its whole box there.</summary>
    public bool FlatAt(int axis, double at) => Near(Min[axis], at) && Near(Max[axis], at);

    /// <summary>Whether it runs along an axis: its box a point across the other two.</summary>
    public bool Along(int axis) => Enumerable.Range(0, 3).Where(a => a != axis).All(a => Near(Min[a], Max[a]));

    /// <summary>Whether its box spans exactly from <paramref name="from"/> to <paramref name="to"/> along an axis.</summary>
    public bool Spans(int axis, double from, double to) => Near(Min[axis], Math.Min(from, to)) && Near(Max[axis], Math.Max(from, to));

    /// <summary>Whether its box lies wholly within <paramref name="from"/> to <paramref name="to"/> along an axis.</summary>
    public bool Within(int axis, double from, double to) => Min[axis] > Math.Min(from, to) - Tolerance && Max[axis] < Math.Max(from, to) + Tolerance;

    /// <summary>Whether its box touches <paramref name="at"/> along an axis.</summary>
    public bool Touches(int axis, double at) => Near(Min[axis], at) || Near(Max[axis], at);

    public bool CentredAt(double x, double y, double z) => Near(Centre(0), x) && Near(Centre(1), y) && Near(Centre(2), z);

    public bool MeasureIs(double x) => Math.Abs(Measure - x) <= Tolerance * Math.Max(1, Math.Abs(x));

    public static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;

    public override string ToString()
    {
        static string F(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
        return $"{Type} centred ({F(Centre(0))}, {F(Centre(1))}, {F(Centre(2))}) size ({F(Max[0] - Min[0])}, {F(Max[1] - Min[1])}, {F(Max[2] - Min[2])}) measure {F(Measure)}";
    }
}

/// <summary>
/// What a selector is meant to select, said from the model's geometry and its parameters alone: how many elements, and
/// a test each must pass. The test must be tight: on the model built at those parameters exactly <see cref="Count"/>
/// elements pass it, which the fresh build checks. <see cref="IsGone"/> where what was meant no longer exists (its
/// feature suppressed or deleted): nothing can then be right, and the step must say so.
/// </summary>
internal sealed record Intent(int Count, Func<El, bool> Is, string Words)
{
    public static Intent Gone(string words) => new(-1, _ => false, words);

    public bool IsGone => Count < 0;
}

/// <summary>An early edit, made as the app makes it, and the model's parameters after it.</summary>
/// <param name="Label">What it does, in words.</param>
/// <param name="Kind">dimension, segment, reorder, suppress, plane, flip or delete.</param>
/// <param name="From">The step the edit is made at, for its words; every step of the model is judged.</param>
/// <param name="Apply">The edit, on the graph as the app holds it (every selector filled).</param>
/// <param name="After">The parameters after it.</param>
internal sealed record Edit(string Label, string Kind, string From, Func<Graph, Graph> Apply, P After);

/// <summary>A model of the suite: built from its parameters, its intents said from them, and its early edits.</summary>
internal abstract class EarlyModel
{
    public abstract string Name { get; }

    public abstract P Start { get; }

    /// <summary>The graph at these parameters, every top-level node and every model edge named, each name once.</summary>
    public abstract Graph Build(P p);

    /// <summary>What each selector is meant to select at these parameters, by "node:path" (a model edge's node is
    /// "sketch/edge"). A selector with no intent is a failure of the suite, not a pass.</summary>
    public abstract IReadOnlyDictionary<string, Intent> Intents(P p);

    public abstract IEnumerable<Edit> Edits();

    /// <summary>The text of a sketch at these parameters, for an edit that rewrites it as the sketch's text box does.</summary>
    public virtual string SketchText(string sketch, P p) => throw new InvalidOperationException($"{Name} has no sketch {sketch} to rewrite.");

    /// <summary>
    /// For a model of loops or functions (C14: each pass and call its own), the same part written out step by step, whose
    /// fresh build is the oracle: what each step of this model gives is that model's step <see cref="FreshName"/> names.
    /// Its selections inside a loop or a function are judged per instance, by intents keyed
    /// <c>name:path@instance</c> (a call by its name, a pass as <c>loop#k</c>).
    /// </summary>
    public virtual EarlyModel? Unrolled => null;

    /// <summary>The step of <see cref="Unrolled"/> whose result this model's step gives, at these parameters.</summary>
    public virtual string FreshName(string step, P p) => step;

    // ----- Edits, as the app makes them

    private static Node Named(Graph g, string name) => g.Named(name) ?? throw new InvalidOperationException($"No node {name}.");

    /// <summary>A number changed where the maker types it: a node's argument, or a sketch's dimension (its "value").
    /// The number written there must be the parameter's, or the edit and the oracle would be of different models.</summary>
    protected Edit Dimension(string label, string node, string argument, string parameter, double to, string? from = null, string kind = "dimension") =>
        new(label, kind, from ?? node, g =>
        {
            var n = Named(g, node);
            var literal = n.Arguments.GetValueOrDefault(argument) as Literal ?? throw new InvalidOperationException($"{node}.{argument} isn't a number written in.");
            var was = (NumberValue)literal.Value;
            Assert.True(Math.Abs(was.Number - Start[parameter]) < 1e-9, $"{Name}: {node}.{argument} is {was.Number}, not {parameter} = {Start[parameter]}.");
            return g.Replace(n.WithArgument(argument, new Literal(new NumberValue(to, was.Dimension))));
        }, Start.With(parameter, to));

    /// <summary>An extrusion turned the other way: its distance negated, as the inspector's flip does.</summary>
    protected Edit Flip(string label, string node, string parameter) =>
        Dimension(label, node, "distance", parameter, -Start[parameter], kind: "flip");

    /// <summary>A sketch rewritten as its text box rewrites it (a segment or a circle added or taken away).</summary>
    protected Edit Segment(string label, string sketch, P after) =>
        new(label, "segment", sketch, g =>
        {
            var (now, problem) = SketchNodes.WithText(Named(g, sketch), SketchText(sketch, after));
            return g.Replace(now ?? throw new InvalidOperationException($"{sketch}'s new text doesn't read: {problem}"));
        }, after);

    /// <summary>A step suppressed (D2): its parameters say so as <c>off:</c> and its name.</summary>
    protected Edit Suppress(string label, string node) =>
        new(label, "suppress", node, g => Suppressed(g, node), Start.Flag("off:" + node));

    /// <summary>A node deleted as the app deletes it (D2): its users handed its base where the kind fits, every other
    /// use left missing and saying what it was. Its parameters say so as <c>gone:</c> and its name.</summary>
    protected Edit Delete(string label, string node, string next) =>
        new(label, "delete", next, g => Deleted(g, node), Start.Flag("gone:" + node));

    /// <summary>A node spliced (Shift and a drag) before another: taken out of its chain and put in there. Its parameters
    /// say so as <c>splice:</c>, its name, <c>:</c> and the other's.</summary>
    protected Edit Splice(string label, string node, string before) =>
        new(label, "reorder", before, g => Spliced(g, node, before), Start.Flag($"splice:{node}:{before}"));

    /// <summary>Whether a step is there and on at these parameters.</summary>
    public static bool Kept(P p, string node) => !p.Has("off:" + node) && !p.Has("gone:" + node);

    /// <summary>The graph at these parameters as a maker would have it: built, then every step suppressed, deleted or
    /// spliced as its parameters say, in the app's own way, so the fresh build and the edit agree on which step uses
    /// which; what each selects is the fresh build's own business.</summary>
    public Graph Built(P p)
    {
        var g = Build(p);
        foreach (var flag in p.Flags)
        {
            var parts = flag.Split(':');
            g = parts[0] switch
            {
                "off" => Suppressed(g, parts[1]),
                "gone" => Deleted(g, parts[1]),
                "splice" => Spliced(g, parts[1], parts[2]),
                _ => g,
            };
        }

        return g;
    }

    private static Graph Suppressed(Graph g, string node) => g.Replace(Named(g, node) with { Suppressed = true });

    private static Graph Deleted(Graph g, string node) =>
        (Deleting.Plan(g, Registry.Default, Named(g, node).Id) ?? throw new InvalidOperationException($"{node} can't be deleted.")).After;

    private Graph Spliced(Graph g, string node, string before)
    {
        var moved = Moves.Splice(Commands.Opened(g, "early.swarf"), Named(g, node).Id, null, null, Named(g, before).Id, "there");
        Assert.True(moved.Refused is null, $"{Name}: splicing {node} before {before} was refused: {moved.Refused}");
        return moved.State.Graph;
    }

    /// <summary>A sketch put on another face: its plane given a new selector, owed what it selects as any new one is.</summary>
    protected Edit Plane(string label, string sketch, string of, string steps, string flag) =>
        new(label, "plane", sketch, g =>
            g.Replace(Named(g, sketch).WithArgument("plane", new Selector(Selects.Faces, new NodeReference(Named(g, of).Id), SelectorSteps.Parse(steps), null))),
            Start.Flag(flag));
}

/// <summary>What became of one step after an edit.</summary>
internal sealed record Judged(string Step, string Class, string Route, string Detail);

/// <summary>What became of a model's steps after each edit, and what the suite found wrong with itself.</summary>
internal sealed record EarlyReport(string Model, int Steps, List<(Edit Edit, List<Judged> Steps, double Ms)> Edits, List<string> Problems);

/// <summary>
/// The early edits run: each model built, filled and evaluated as the app holds it, each edit made, and every step from
/// the edit on judged (a) still right, (b) said, or (c) silently wrong, against the oracle: the model's intents and the
/// model built afresh at the edit's parameters with every selection chosen from the intents by geometry, by number,
/// never through Swarf's own rules.
/// </summary>
internal static class EarlyEdits
{
    public const string A = "a";
    public const string Needed = "b-needed";
    public const string Unneeded = "b-unneeded";
    public const string NotRun = "b-not-run";
    public const string Travelling = "b-travelling";
    public const string Silent = "c";
    public const string SilentBelowAWarning = "c-below-a-warning";

    /// <summary>A step is judged by the selectors it holds; one written inside another's steps (an Of step's faces) is
    /// part of that one's rule, not a choice of its own.</summary>
    private static bool IsAChoice(string path) => !path.Contains("/steps/", StringComparison.Ordinal);

    /// <summary>A step's own nodes: it, and the nodes in its blocks (a sketch's model edges), with the key the intents
    /// know each by.</summary>
    internal static IEnumerable<(Node Node, string Key)> Own(Node step)
    {
        yield return (step, step.Name ?? step.Id.ToString());
        foreach (var inner in step.Blocks.SelectMany(b => b.Nodes))
        {
            foreach (var (node, key) in Own(inner))
            {
                yield return (node, $"{step.Name}/{key}");
            }
        }
    }

    /// <summary>
    /// The steps judged again as the maker would leave them: every step whose selection changed, and which the oracle judges
    /// right, remembered there (its warning is a nuisance, and Remember is what the maker does with one), the model worked
    /// out again, and every step judged anew. A step wrong for a reason of its own, said only by a warning carried from one
    /// of those right steps, then says nothing, and is silently wrong (the review of round 1: a harmless change travelling
    /// to it hid it); so is any wrong step that says nothing once they are remembered. A wrong step must be said by its own
    /// warning, a carrier from a step judged wrong, or not running.
    /// </summary>
    internal static async Task<List<Judged>> AsTheMakerRemembers(EarlyModel model, Edit edit, Graph edited, SoakHarness.Outcome now,
        IReadOnlyDictionary<string, Value> meant, List<Judged> judged, Evaluator evaluator, List<Task> abandoned, List<string> problems)
    {
        var right = judged.Where(j => j.Class is A or Unneeded).Select(j => j.Step).ToHashSet(StringComparer.Ordinal);
        var remembered = edited;
        foreach (var step in edited.Nodes.Where(n => right.Contains(n.Name ?? n.Id.ToString())))
        {
            foreach (var (node, _) in Own(step))
            {
                foreach (var (path, _) in SelectorPlace.In(node))
                {
                    if (now.Raw.GetValueOrDefault(new SelectorPlace(node.Id, path)) is SelectionValue { Now: { } selected } selection &&
                        selection.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && w.RaisedAt is null))
                    {
                        remembered = remembered.Replace(SelectorPlace.With(remembered[node.Id], path, r => r with { Expect = selected }));
                    }
                }
            }
        }

        // Each pass and call under a right step, likewise (C14).
        foreach (var step in edited.Nodes.Where(n => right.Contains(n.Name ?? n.Id.ToString())))
        {
            foreach (var (place, value) in Instances(edited, step, now))
            {
                if (value is SelectionValue { Now: { } selected } selection && selection.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && w.RaisedAt is null))
                {
                    remembered = remembered.Replace(SelectorPlace.With(remembered.Find(place.Node)!.Node, place.Path,
                        r => r.WithCases(r.Cases.With(place.Way!, new Core.Selection.CaseEntry(selected)))));
                }
            }
        }

        if (ReferenceEquals(remembered, edited))
        {
            return judged;
        }

        var again = await SoakHarness.Evaluate(evaluator, remembered, abandoned, Limit);
        if (again.Fault is not null)
        {
            problems.Add($"{edit.Label}, the right selections remembered: {again.Fault}");
            return judged;
        }

        var after = Judge(model, edit.After, remembered, again, meant).ToDictionary(j => j.Step, StringComparer.Ordinal);
        return
        [
            .. judged.Select(j => after.TryGetValue(j.Step, out var a) && a.Class.StartsWith(Silent, StringComparison.Ordinal) && !j.Class.StartsWith(Silent, StringComparison.Ordinal)
                ? j with { Class = a.Class, Route = $"silent once the right selections above are remembered (it was {j.Class}{(j.Route.Length > 0 ? ", " + j.Route : "")})" }
                : j),
        ];
    }

    /// <summary>The variable that sets, in seconds, how long one evaluation of the early edits may run.</summary>
    public const string LimitSwitch = "SWARF_EARLY_LIMIT";

    /// <summary>
    /// How long one evaluation may run before it is given up and the suite fails, naming it. Generous on purpose: the
    /// suite judges what a step gives, never how fast, so a loaded machine must not turn a slow evaluation into a
    /// failure. Ten minutes is ten times the slowest model's whole run today (the knob's, about 50 s) and the test
    /// runner's own hang limit; <see cref="LimitSwitch"/> overrides it.
    /// </summary>
    public static TimeSpan Limit => LimitFrom(Environment.GetEnvironmentVariable(LimitSwitch));

    internal static TimeSpan LimitFrom(string? seconds) =>
        double.TryParse(seconds, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? TimeSpan.FromSeconds(s) : TimeSpan.FromMinutes(10);

    public static async Task<EarlyReport> Run(EarlyModel model, CancellationToken token)
    {
        var problems = new List<string>();
        var abandoned = new List<Task>();
        var evaluator = new Evaluator(scheduler: Evaluator.OneThread);
        var start = await Selectors.Filled(model.Build(model.Start), evaluator, token);
        var baseline = await SoakHarness.Evaluate(evaluator, start, abandoned, Limit);
        var report = new EarlyReport(model.Name, start.Nodes.Count, [], problems);
        if (baseline.Fault is not null)
        {
            problems.Add($"as built: {baseline.Fault}");
            return report;
        }

        // The model must be clean as built and its oracle right about it: else no step after an edit can be judged.
        foreach (var node in start.AllNodes())
        {
            if (baseline.Values.GetValueOrDefault(node.Id) is { } v && (v is ErrorValue || v.Warnings.Count > 0))
            {
                problems.Add($"as built, {node.Name ?? node.Operation} isn't clean: {SoakHarness.Summary(v)}");
            }
        }

        var fresh = new Evaluator(scheduler: Evaluator.OneThread);
        var (built, oracle) = await Fresh(model, model.Start, fresh, token);
        problems.AddRange(oracle.Select(o => $"as built: {o}"));
        foreach (var step in Judge(model, model.Start, start, baseline, built))
        {
            if (step.Class != A)
            {
                problems.Add($"as built, the oracle says {step.Step} is {step.Class}: {step.Detail}");
            }
        }

        foreach (var edit in model.Edits())
        {
            Graph edited;
            try
            {
                edited = await Selectors.Filled(edit.Apply(start), evaluator, token);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                problems.Add($"{edit.Label}: the edit couldn't be made: {e.GetType().Name}: {e.Message}");
                continue;
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var now = await SoakHarness.Evaluate(evaluator, edited, abandoned, Limit);
            var ms = clock.Elapsed.TotalMilliseconds;
            if (now.Fault is not null)
            {
                problems.Add($"{edit.Label}: {now.Fault}");
                continue;
            }

            var (meant, said) = await Fresh(model, edit.After, fresh, token);
            problems.AddRange(said.Select(o => $"{edit.Label}: {o}"));
            // Every step is judged, those above the edit too: they must all be (a), as nothing they use changed.
            var judged = Judge(model, edit.After, edited, now, meant);
            judged = await AsTheMakerRemembers(model, edit, edited, now, meant, judged, evaluator, abandoned, problems);
            report.Edits.Add((edit, judged, ms));
        }

        if (abandoned.Count > 0)
        {
            problems.Add($"{abandoned.Count} evaluations ran past {Limit.TotalSeconds} s");
        }

        return report;
    }

    /// <summary>
    /// Every step of the model, judged. Right: each of its selections is what its intent says, and its
    /// result is the fresh build's. Loud: an error, its own or not run for one above, or a warning (the model was clean
    /// as built, so every warning is new). A warning raised to travel (<c>Notice.RaisedAt</c>, C24) and carried here, grave
    /// or not, is one the maker sees on this step for a problem above: it says the step is made from something that may
    /// be wrong, and where (since 2 December 2026, when a changed selection began to travel; before, only a grave one
    /// counted). A step wrong and showing nothing is silently wrong, whatever is said above it: the maker looking at it
    /// sees nothing wrong.
    /// </summary>
    public static List<Judged> Judge(EarlyModel model, P p, Graph graph, SoakHarness.Outcome outcome, IReadOnlyDictionary<string, Value> fresh)
    {
        var intents = model.Intents(p);
        var judged = new List<Judged>();
        var loudAbove = new List<string>();
        foreach (var step in graph.Nodes)
        {
            var name = step.Name ?? step.Id.ToString();
            if (step.Suppressed)
            {
                continue;
            }

            var wrong = new List<string>();
            var own = Own(step).ToList();
            foreach (var (node, key) in own)
            {
                foreach (var (path, _) in SelectorPlace.In(node).Where(s => IsAChoice(s.Path) && Ways.Container(graph, node.Id) is null))
                {
                    if (!intents.TryGetValue($"{key}:{path}", out var intent))
                    {
                        wrong.Add($"UNCOVERED: no intent for {key}:{path}");
                        continue;
                    }

                    var selected = outcome.Raw.GetValueOrDefault(new SelectorPlace(node.Id, path));
                    if (Differs(intent, selected) is { } differs)
                    {
                        wrong.Add($"{key}:{path} meant {intent.Words}; {differs}");
                    }
                }
            }

            // Each pass and call under the step, judged by its own intent (C14).
            foreach (var (place, selected) in Instances(graph, step, outcome))
            {
                var key = $"{graph.Find(place.Node)!.Node.Name}:{place.Path}@{Label(graph, place.Way!)}";
                if (!intents.TryGetValue(key, out var intent))
                {
                    wrong.Add($"UNCOVERED: no intent for {key}");
                    continue;
                }

                if (Differs(intent, selected) is { } differs)
                {
                    wrong.Add($"{key} meant {intent.Words}; {differs}");
                }
            }

            var value = outcome.Values.GetValueOrDefault(step.Id);
            if (!fresh.TryGetValue(name, out var meant))
            {
                wrong.Add("not in the fresh build");
            }
            else if (Result(value) is var r && Result(meant) is var m && r != m)
            {
                wrong.Add($"result {r}, fresh {m}");
            }
            else if (Placed(value, meant) is { } placed)
            {
                wrong.Add($"result {Result(value)}, as the fresh build's in counts and size, but {placed}");
            }

            var ids = own.Select(o => o.Node.Id).Concat(Bodies(graph, step)).ToHashSet();
            var ownWords = value switch
            {
                ErrorValue { IsNotRun: false } e => [$"{e.Code}: {e.Message}"],
                _ => (value?.Warnings ?? []).Where(w => w.RaisedAt is not { } at || ids.Contains(at)).Select(w => $"{w.Code}: {w.Message}").ToList(),
            };
            var notRun = value is ErrorValue { IsNotRun: true };
            var carried = (value?.Warnings ?? []).Where(w => w.RaisedAt is { } at && !ids.Contains(at)).ToList();
            var travelling = carried.Select(w => $"{w.Code}{(w.Grave ? " (grave)" : "")}").ToList();
            var uncovered = wrong.Any(w => w.StartsWith("UNCOVERED", StringComparison.Ordinal));

            string cls, route = "", detail = string.Join("; ", wrong);
            if (uncovered)
            {
                cls = "uncovered";
            }
            else if (wrong.Count == 0 && value is ErrorValue { IsNotRun: false })
            {
                // Right in that the model built afresh at these numbers fails here too: the step can't be made, and says so.
                (cls, route, detail) = (Needed, "its own, as the fresh build", string.Join(" / ", ownWords));
            }
            else if (wrong.Count == 0 && notRun)
            {
                (cls, route) = (NotRun, "not run, as in the fresh build");
            }
            else if (wrong.Count == 0)
            {
                // Right, and anything it says, its own or carried here, is a nuisance to the maker.
                (cls, route, detail) = ownWords.Count > 0 || travelling.Count > 0
                    ? (Unneeded, ownWords.Count > 0 ? "its own" : "travelling", string.Join(" / ", ownWords.Concat(travelling)))
                    : (A, "", "");
            }
            else if (ownWords.Count > 0)
            {
                (cls, route) = (Needed, "its own");
                detail = string.Join(" / ", ownWords) + " | " + detail;
            }
            else if (notRun)
            {
                (cls, route) = (NotRun, "not run");
            }
            else if (travelling.Count > 0)
            {
                (cls, route) = (Travelling, string.Join(", ", travelling));
            }
            else
            {
                cls = loudAbove.Count > 0 ? SilentBelowAWarning : Silent;
                route = loudAbove.Count > 0 ? "said above, at " + string.Join(", ", loudAbove) : "";
            }

            if (ownWords.Count > 0)
            {
                loudAbove.Add(name);
            }

            judged.Add(new Judged(name, cls, route, detail));
        }

        return judged;
    }

    // What a step's passes and calls selected, each by its place and way: the selectors inside its loop's body or its
    // function's (and in calls and loops within them), as the run told them.
    internal static IEnumerable<(SelectorPlace Place, Value Value)> Instances(Graph graph, Node step, SoakHarness.Outcome outcome) =>
        outcome.Raw.Where(r => r.Key.Way is { } way && IsAChoice(r.Key.Path) && Ways.Segments(way)[0] is var first &&
                               (first == step.Id.Value || Ways.AsPass(first)?.Loop == step.Id) && graph.Find(r.Key.Node) is not null)
            .OrderBy(r => r.Key.Way, Core.Selection.CaseMap.WayOrder.Instance).Select(r => (r.Key, r.Value));

    // The nodes of the function a call step calls, and those it calls: its own, as what they raise is the step's.
    private static IEnumerable<NodeId> Bodies(Graph graph, Node step) =>
        graph.Function(step.Operation) is { } f ? new Graph(f.Body).AllNodes().Select(n => n.Id) : [];

    /// <summary>A way in an intent's words: each call by its name, each pass as the loop's name, "#" and the pass.</summary>
    internal static string Label(Graph graph, string way) =>
        string.Join("/", Ways.Segments(way).Select(s => Ways.AsPass(s) is { } p ? $"{graph.Find(p.Loop)?.Node.Name}#{p.Pass}" : graph.Find(new NodeId(s))?.Node.Name ?? s));

    /// <summary>Why a selection isn't what its intent says, or null where it is.</summary>
    internal static string? Differs(Intent intent, Value? selected)
    {
        if (intent.IsGone)
        {
            return $"it is gone, and the selector gave {(selected is null ? "nothing" : SoakHarness.Summary(selected))}";
        }

        var elements = Elements(selected);
        if (elements is null)
        {
            return $"the selector gave {(selected is null ? "nothing" : SoakHarness.Summary(selected))}";
        }

        var stray = elements.Where(e => !intent.Is(e)).ToList();
        if (elements.Count == intent.Count && stray.Count == 0)
        {
            return null;
        }

        return (elements.Count == intent.Count ? $"it selects {elements.Count}, but" : $"it selects {elements.Count}, not {intent.Count}") +
               (stray.Count == 0 ? "" : $"{(elements.Count == intent.Count ? "" : ",")} among them {string.Join(", ", stray.Take(3))}");
    }

    private static List<El>? Elements(Value? value) => value switch
    {
        EdgesValue e => [.. e.Edges.Select(El.Of)],
        FacesValue f => [.. f.Faces.Select(El.Of)],
        _ => null,
    };

    /// <summary>A result as the oracle compares it: its kind, size and measures, rounded well above Kerf's noise and
    /// well below any change a maker makes.</summary>
    internal static string Result(Value? value)
    {
        static string R(double x) => (Math.Round(x, 4) + 0.0).ToString("0.####", CultureInfo.InvariantCulture);
        static string Box(ModelShape s)
        {
            if (s.Faces().Count == 0 && s.Edges().Count == 0)
            {
                return "[]";
            }

            var b = s.Bounds().Value;
            return $"[{R(b.Minimum.X)},{R(b.Minimum.Y)},{R(b.Minimum.Z)}..{R(b.Maximum.X)},{R(b.Maximum.Y)},{R(b.Maximum.Z)}]";
        }

        return value switch
        {
            null => "none",
            PartValue p => $"part s{p.Part.Solids().Count} f{p.Part.Faces().Count} e{p.Part.Edges().Count} v{R(p.Part.Volume)} {Box(p.Part)}",
            SketchValue k => $"sketch f{k.Sketch.Faces().Count} e{k.Sketch.Edges().Count} a{R(k.Sketch.Area)} {Box(k.Sketch)}",
            ErrorValue e => $"error {e.Code}",
            OffValue o => $"off, handing on {Result(o.Passed)}",
            SelectionValue s => $"{s.Kind} n{s.Count}",
            _ => value.Kind.ToString(),
        };
    }

    /// <summary>
    /// Where a result's faces and edges are, against the fresh build's: each face as its geometry type, the centre and
    /// size of its box, its area, and for a face of revolution its axis (the point on it nearest the origin, and its
    /// direction, made one way round) and its radius; each edge as its type, box and length. Compared as sets, places to
    /// the oracle's 10⁻³ mm and measures to 10⁻³ of themselves (<see cref="Allowed"/>), so a feature moved inside a part, which leaves its counts, volume and
    /// overall box alone, is found. Null where they agree, or where neither is a shape; else what differs first.
    /// </summary>
    internal static string? Placed(Value? value, Value? meant)
    {
        var (a, b) = (ShapeOf(value), ShapeOf(meant));
        if (a is null || b is null)
        {
            return null;
        }

        var (x, y) = (Signature(a), Signature(b));
        foreach (var kind in x.Select(s => s.Kind).Concat(y.Select(s => s.Kind)).Distinct().Order(StringComparer.Ordinal))
        {
            var mine = x.Where(s => s.Kind == kind).Select(s => s.Values).ToList();
            var theirs = y.Where(s => s.Kind == kind).Select(s => s.Values).ToList();
            if (mine.Count != theirs.Count)
            {
                return $"{mine.Count} of {kind}, where the fresh build has {theirs.Count}";
            }

            // Each of the fresh build's matched to one of this result's within the tolerance; the first left over is
            // what differs. Sorted first, so the usual case matches in one pass.
            var left = mine.OrderBy(Key, StringComparer.Ordinal).ToList();
            foreach (var want in theirs.OrderBy(Key, StringComparer.Ordinal))
            {
                var at = left.FindIndex(v => Close(v, want));
                if (at < 0)
                {
                    return $"no {kind} {Words(want)} as the fresh build has";
                }

                left.RemoveAt(at);
            }
        }

        return null;

        static string Key(double[] v) => string.Join(",", v.Select(z => (Math.Round(z, 2) + 0.0).ToString("0.00", CultureInfo.InvariantCulture)));
        static bool Close(double[] v, double[] w) => v.Length == w.Length && Enumerable.Range(0, v.Length).All(i => Math.Abs(v[i] - w[i]) <= Allowed(i, w[i]));
        static string Words(double[] v) => "(" + string.Join(", ", v.Select(z => (Math.Round(z, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture))) + ")";
    }

    /// <summary>
    /// How far a signature's component may differ from the fresh build's. Places and sizes (a box's centre and size, a
    /// point on an axis, an axis's direction) to 10⁻³ mm absolutely, however far the part is from the origin: a
    /// tolerance that grew with the coordinate let a hole on a part 1 m out move 1 mm unseen. Measures (an area, a
    /// length, a radius, at <see cref="MeasureAt"/>) to 10⁻³ of themselves, as a big face's area carries more rounding.
    /// </summary>
    internal static double Allowed(int component, double meant) =>
        MeasureAt.Contains(component) ? El.Tolerance * Math.Max(1, Math.Abs(meant)) : El.Tolerance;

    /// <summary>Where the measures are in a signature: an edge's length or a face's area, then a face of revolution's
    /// radius.</summary>
    internal static readonly int[] MeasureAt = [6, 13];

    /// <summary>A direction made one way round: its largest component positive, so noise in a component near nothing
    /// (10⁻⁷ where it should be 0) never turns it over.</summary>
    internal static (double X, double Y, double Z) OneWayRound(double x, double y, double z)
    {
        var largest = Math.Abs(x) >= Math.Abs(y) && Math.Abs(x) >= Math.Abs(z) ? x : Math.Abs(y) >= Math.Abs(z) ? y : z;
        return largest < 0 ? (-x, -y, -z) : (x, y, z);
    }

    private static ModelShape? ShapeOf(Value? value) => value switch
    {
        PartValue p => p.Part,
        SketchValue s => s.Sketch,
        OffValue o => ShapeOf(o.Passed),
        _ => null,
    };

    // A shape's signature, worked out once for each shape: unchanged steps hand the same shape to every edit.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelShape, List<(string Kind, double[] Values)>> Signatures = new();

    internal static List<(string Kind, double[] Values)> Signature(ModelShape shape) => Signatures.GetValue(shape, s =>
    {
        var signature = new List<(string, double[])>();
        foreach (var f in s.Faces())
        {
            var b = f.Bounds().Value;
            double[] place = [(b.Minimum.X + b.Maximum.X) / 2, (b.Minimum.Y + b.Maximum.Y) / 2, (b.Minimum.Z + b.Maximum.Z) / 2, b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z, f.Area];
            if (f.AxisOfRotation is { } axis)
            {
                var (d, o) = (axis.Direction, axis.Origin);
                var (dx, dy, dz) = OneWayRound(d.X, d.Y, d.Z);

                var along = o.X * dx + o.Y * dy + o.Z * dz;
                place = [.. place, o.X - along * dx, o.Y - along * dy, o.Z - along * dz, dx, dy, dz, f.Radius ?? 0];
            }

            signature.Add(($"face {f.GeometryKind}", place));
        }

        foreach (var e in s.Edges())
        {
            var b = e.Bounds().Value;
            signature.Add(($"edge {e.GeometryKind}", [(b.Minimum.X + b.Maximum.X) / 2, (b.Minimum.Y + b.Maximum.Y) / 2, (b.Minimum.Z + b.Maximum.Z) / 2, b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z, e.Length]));
        }

        return signature;
    });

    /// <summary>
    /// The model built afresh at <paramref name="p"/>, as a maker who built it at those numbers means it: every selector
    /// replaced by the elements its intent picks out of the shape it is of, by number (the one step that only counts
    /// into Kerf's own list), so no rule of Swarf's, nor what any selector remembers, decides what is chosen. A gone
    /// intent is a selector with no rule. Results by step name; and what the oracle couldn't do.
    /// </summary>
    public static async Task<(IReadOnlyDictionary<string, Value> Values, List<string> Problems)> Fresh(EarlyModel model, P p, Evaluator evaluator, CancellationToken token)
    {
        if (model.Unrolled is { } unrolled)
        {
            // The same part written out step by step, built afresh as any model is; each step here judged against its own.
            var (values, said) = await Fresh(unrolled, p, evaluator, token);
            var mapped = new Dictionary<string, Value>(StringComparer.Ordinal);
            foreach (var node in model.Built(p).Nodes)
            {
                if (node.Name is { } name && values.TryGetValue(model.FreshName(name, p), out var v))
                {
                    mapped[name] = v;
                }
            }

            return (mapped, said);
        }

        var problems = new List<string>();
        var graph = model.Built(p);
        var intents = model.Intents(p);
        var order = graph.Nodes.Select(n => n.Id).ToList();
        foreach (var top in graph.Nodes.ToList())
        {
            foreach (var (node, key) in Own(graph[top.Id]).ToList())
            {
                foreach (var (path, selector) in SelectorPlace.In(node).Where(s => IsAChoice(s.Path)).ToList())
                {
                    if (path.Contains('/', StringComparison.Ordinal))
                    {
                        problems.Add($"{key}:{path}: the fresh build replaces only a selector written straight into an argument");
                        continue;
                    }

                    if (!intents.TryGetValue($"{key}:{path}", out var intent))
                    {
                        problems.Add($"UNCOVERED: no intent for {key}:{path}");
                        continue;
                    }

                    Selector chosen;
                    if (intent.IsGone)
                    {
                        chosen = new Selector(selector.Selects, selector.Of, null, null);
                    }
                    else
                    {
                        var at = selector.Of is NodeReference r ? order.IndexOf(r.Node) : -1;
                        if (at < 0 || selector.Of is not NodeReference of)
                        {
                            problems.Add($"{key}:{path}: the fresh build takes a selector of a step");
                            continue;
                        }

                        var before = graph with { Nodes = Schematiq.Collections.SchematiqList.Create(graph.Nodes.Take(at + 1)) };
                        var values = await evaluator.Evaluate(before, token);
                        var given = values.GetValueOrDefault(of.Node);
                        var shape = given switch
                        {
                            PartValue x => (ModelShape)x.Part,
                            SketchValue x => x.Sketch,
                            OffValue { Passed: PartValue x } => x.Part,
                            OffValue { Passed: SketchValue x } => x.Sketch,
                            _ => null,
                        };
                        if (shape is null)
                        {
                            if (given is ErrorValue or OffValue { Passed: ErrorValue })
                            {
                                // The model built at these numbers fails above this step too: nothing to choose from, and
                                // the step's result is that failure, which is what the edited model is judged against.
                                continue;
                            }

                            // Anything else would leave the selector's own rule to choose, which the oracle must never do.
                            problems.Add($"ORACLE: {key}:{path}: its shape at these numbers is {Result(given)}, which the fresh build can't choose from");
                            continue;
                        }

                        var all = selector.Selects == Selects.Edges ? shape.Edges().Select(El.Of).ToList() : shape.Faces().Select(El.Of).ToList();
                        var picked = Enumerable.Range(0, all.Count).Where(i => intent.Is(all[i])).ToList();
                        if (picked.Count != intent.Count)
                        {
                            problems.Add($"ORACLE: {key}:{path} meant {intent.Words}: {picked.Count} elements pass its test, not {intent.Count}");
                            continue;
                        }

                        chosen = new Selector(selector.Selects, selector.Of, SelectorSteps.Numbered(picked), null);
                    }

                    graph = graph.Replace(graph[node.Id].WithArgument(path, chosen));
                }
            }
        }

        graph = await Selectors.Filled(graph, evaluator, token);
        var results = await evaluator.Evaluate(graph, token);
        var named = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes)
        {
            if (node.Name is { } name && results.TryGetValue(node.Id, out var v))
            {
                // Picking by number always warns, by design; the fresh build's results are compared, not its words.
                named[name] = v with { Warnings = [] };
            }
        }

        return (named, problems);
    }

    /// <summary>The report written out: a table of each model's steps by class, and every step not (a) in words.</summary>
    public static string Written(EarlyReport report)
    {
        var s = new StringBuilder();
        var all = report.Edits.SelectMany(e => e.Steps).ToList();
        s.Append(CultureInfo.InvariantCulture, $"## {report.Model} ({report.Steps} steps, {report.Edits.Count} edits, {all.Count} steps judged)\n\n");
        var totals = string.Join(" | ", new[] { A, Needed, Unneeded, NotRun, Travelling, Silent, SilentBelowAWarning }.Select(c => all.Count(j => j.Class == c)));
        s.Append(CultureInfo.InvariantCulture, $"TOTAL | {report.Model} | {report.Steps} | {report.Edits.Count} | {totals}\n\n");
        foreach (var problem in report.Problems)
        {
            s.Append(CultureInfo.InvariantCulture, $"- PROBLEM: {problem}\n");
        }

        foreach (var (edit, steps, ms) in report.Edits)
        {
            var counts = steps.GroupBy(j => j.Class).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}");
            s.Append(CultureInfo.InvariantCulture, $"- {edit.Kind}: {edit.Label} ({ms:0} ms): {string.Join(", ", counts)}\n");
            foreach (var j in steps.Where(j => j.Class != A))
            {
                s.Append(CultureInfo.InvariantCulture, $"  - {j.Step}: {j.Class}{(j.Route.Length > 0 ? $" ({j.Route})" : "")}: {j.Detail}\n");
            }
        }

        return s.Append('\n').ToString();
    }
}
