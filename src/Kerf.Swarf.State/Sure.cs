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

    /// <summary>The shapes a value's figures are read from: a solid, a sketch, a surface or a curve; an assembly's, a list's and a group's each. A
    /// mesh has none, as its figures are its triangles' own and are said to be.</summary>
    public static IReadOnlyList<ModelShape> Shapes(Value? value) => value switch
    {
        PartValue part when !MeshValue.IsMesh(part.Part) => [part.Part],
        SketchValue sketch when sketch.Sketch.Edges().Count > 0 => [sketch.Sketch],
        SurfaceValue surface => [surface.Shown],
        CurveValue curve => [.. curve.Segments],
        AssemblyValue assembly => [.. assembly.Every.SelectMany(p => Shapes(p.Part.Placed.Shape))],
        PlacedValue placed => Shapes(placed.Shape),
        ListValue list => [.. list.Items.SelectMany(Shapes)],
        GroupValue group => Shapes(group.Shape),
        _ => [],
    };

    /// <summary>The shapes a shape shown stands for: itself, or each of those shown together (<see cref="Shown"/>), a mesh left out.</summary>
    public static IReadOnlyList<ModelShape> Shapes(ModelShape shown) =>
        MeshValue.IsMesh(shown) ? []
        : shown is Assembly { Children.Count: > 0 } together && !SurfaceValue.IsSurface(shown) ? [.. together.Children.SelectMany(Shapes)]
        : [shown];

    /// <summary>Whether a value is or holds an imported mesh, which nothing can be proved of.</summary>
    public static bool HoldsMesh(Value? value) => value switch
    {
        MeshValue => true,
        PartValue part => MeshValue.IsMesh(part.Part),
        AssemblyValue assembly => assembly.Every.Any(p => HoldsMesh(p.Part.Placed.Shape)),
        PlacedValue placed => HoldsMesh(placed.Shape),
        ListValue list => list.Items.Any(HoldsMesh),
        GroupValue group => HoldsMesh(group.Shape),
        _ => false,
    };

    /// <summary>The names of the steps that leave a node's result no surer than <paramref name="least"/>, in the order they stand: those whose own
    /// result is no surer, made from results that are, and those that say so of themselves. None where it can't be told.</summary>
    public static IReadOnlyList<string> Because(AppState s, NodeId node, Sureness least)
    {
        if (least is Sureness.Exact or Sureness.Proved)
        {
            return [];
        }

        bool Holds(NodeId id) => Shapes(s.ResultOf(id)).Any(shape => HowSure.From(shape.Assurance.Class) == least);
        var from = Selectors.MadeFrom(s.Graph, node);
        var held = from.Where(Holds).ToHashSet();
        var first = held.Where(id => !Selectors.MadeFrom(s.Graph, id).Any(other => other != id && held.Contains(other)));
        // One made from such a shape adds a doubt of its own where the step itself says no more: a second fillet, not a move.
        var stated = held.SelectMany(id => Shapes(s.ResultOf(id)).Select(shape => (Id: id, shape.Assurance))).ToList();
        var own = stated.Where(a => HowSure.From(a.Assurance.StepClass) == least && a.Assurance.Inputs.Length > 0 &&
                                    !stated.Any(b => b.Id != a.Id && ReferenceEquals(b.Assurance, a.Assurance))).Select(a => a.Id);
        var named = first.Concat(own).ToHashSet();
        return [.. s.Graph.AllNodes().Where(n => named.Contains(n.Id)).Select(n => Telling.Name(s.Graph, n.Id)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>How sure a node's figures are, in the document's unit, or null where it has no shape to say it of.</summary>
    public static string? Said(AppState s, NodeId node) => InWords.In(Carried(s, node), s.Graph.Settings);

    /// <summary>The same with its lengths carried (<see cref="InWords"/>), for a message that is said in the document's unit later.</summary>
    public static string? Carried(AppState s, NodeId node) =>
        HowSure.Of(Shapes(s.ResultOf(node))) is { } sure
            ? sure.Said(Because(s, node, sure.Class)) + string.Concat(sure.Wrong.Select(w => $" WRONG: {w}.")) : null;
}
