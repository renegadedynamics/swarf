using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>What an export does about proof (<see cref="CloseChecks"/>): a plain export asks for none, and says nothing of it.</summary>
public enum Proof
{
    /// <summary>Not asked for.</summary>
    NotAsked,

    /// <summary>The model is checked closely, and the file is written whatever comes of it, saying which.</summary>
    Said,

    /// <summary>The model is checked closely, and nothing is written unless it is proved.</summary>
    Required,
}

/// <summary>
/// How sure the figures of a node's result are (<see cref="HowSure"/>), and which steps leave them no surer: one place for the inspector, Measure,
/// Check fit, an export and the assistants, so they say the same of the same shape.
/// </summary>
public static class Sure
{
    /// <summary>The words the question is asked in, wherever a figure is shown.</summary>
    public const string Question = "How sure?";

    /// <summary>What the figures of a node's result are read from; nothing while it isn't worked out or has failed, as it then has none.</summary>
    public static Figured Figured(AppState s, NodeId node) =>
        s.ResultOf(node) is { } value && OffValue.Shown(value) is not ErrorValue ? Core.Operations.Figured.Of(value) : Core.Operations.Figured.Nothing;

    /// <summary>What the figures measured on a shape are read from, where the view shows it as a node's result: the result itself, so that what is
    /// measured is as sure as the inspector says it is; else the shape alone (what a selector was given, which may be no node's).</summary>
    public static Figured Figured(AppState s, NodeId node, ModelShape shown) =>
        OffValue.Shown(s.ResultOf(node)) is { } value && ReferenceEquals(Shown.ShapeOf(value), shown) ? Core.Operations.Figured.Of(value) : Core.Operations.Figured.Of(shown);

    /// <summary>How sure the figures of a node's result are; null where it has none.</summary>
    public static HowSure? Of(AppState s, NodeId node) => HowSure.Of(Figured(s, node));

    /// <summary>The steps a node's result really is made from: as <see cref="Selectors.MadeFrom"/>, but of a step that is off only what it hands on, as
    /// a suppressed cut's tool is no part of what it gives.</summary>
    private static HashSet<NodeId> Feeding(AppState s, NodeId node)
    {
        var feeding = new HashSet<NodeId>();
        var next = node;
        while (s.ResultOf(next) is OffValue && feeding.Add(next))
        {
            if (s.Graph.Find(next)?.Node is not { } off || HandingOn.BaseOf(s.Graph, Registry.Default, off) is not { } handed ||
                HandingOn.Resolve(s.Graph, handed.Reference) is not { } reached)
            {
                return feeding;
            }

            next = reached.Target;
        }

        // Of what uses a step that is off, the same again, a step at a time.
        foreach (var id in Selectors.MadeFrom(s.Graph, next, id => s.ResultOf(id) is not OffValue))
        {
            if (s.ResultOf(id) is not OffValue)
            {
                feeding.Add(id);
            }
            else if (!feeding.Contains(id))
            {
                feeding.UnionWith(Feeding(s, id));
            }
        }

        return feeding;
    }

    /// <summary>The names of the steps a node's result is made from, itself among them, that have a warning of any kind, in the order they stand: a
    /// step warned of may be wrong whatever Kerf says of its edges, so nothing reassuring is said beside it.</summary>
    public static IReadOnlyList<string> Warned(AppState s, NodeId node)
    {
        var from = Feeding(s, node);
        // Where it was raised, not at each step that carries it on.
        return [.. s.Graph.AllNodes().Where(n => from.Contains(n.Id) && s.ResultOf(n.Id) is { } value && value.Warnings.Any(w => !w.Note && (w.RaisedAt is not { } at || at == n.Id || !from.Contains(at))))
                    .Select(n => Telling.Name(s.Graph, n.Id)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The names of the steps that leave a node's result no surer than <paramref name="least"/>, in the order they stand: those whose own
    /// result is no surer, made from results that are, and those that say so of themselves. None where it can't be told.</summary>
    public static IReadOnlyList<string> Because(AppState s, NodeId node, Sureness least)
    {
        if (least is Sureness.Exact or Sureness.Proved)
        {
            return [];
        }

        bool Holds(NodeId id) => Figured(s, id).Shapes.Any(shape => HowSure.From(shape.Assurance.Class) == least);
        var from = Feeding(s, node);
        var held = from.Where(Holds).ToHashSet();
        var first = held.Where(id => !Selectors.MadeFrom(s.Graph, id).Any(other => other != id && held.Contains(other)));
        // One made from such a shape adds a doubt of its own where the step itself says no more: a second fillet, not a move.
        var stated = held.SelectMany(id => Figured(s, id).Shapes.Select(shape => (Id: id, shape.Assurance))).ToList();
        var own = stated.Where(a => HowSure.From(a.Assurance.StepClass) == least && a.Assurance.Inputs.Length > 0 &&
                                    !stated.Any(b => b.Id != a.Id && ReferenceEquals(b.Assurance, a.Assurance))).Select(a => a.Id);
        var named = first.Concat(own).ToHashSet();
        return [.. s.Graph.AllNodes().Where(n => named.Contains(n.Id)).Select(n => Telling.Name(s.Graph, n.Id)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>How sure a node's figures are, in the document's unit, or null where it has no shape to say it of.</summary>
    public static string? Said(AppState s, NodeId node) => InWords.In(Carried(s, node), s.Graph.Settings);

    /// <summary>The same with its lengths carried (<see cref="InWords"/>), for a message that is said in the document's unit later.</summary>
    public static string? Carried(AppState s, NodeId node) =>
        Of(s, node) is { } sure
            ? sure.Said(Because(s, node, (sure.Rest ?? sure).Class), Warned(s, node)) + string.Concat(sure.Wrong.Select(w => $" WRONG: {w}.")) : null;
}
