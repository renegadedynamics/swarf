// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever it joins, cuts or intersects sketches: the sketch's half of Booleans.cs, apart so a
// program of solids carries none of it.
using Kerf.Modeling;

namespace Kerf.Swarf.Core.Operations;

/// <summary>Swarf's checks of a join, a cut or an intersection of sketches (D13), by area, as <see cref="Booleans"/>'s of
/// solids: the nodes ask these for their words, and the exported code runs them.</summary>
public static class SketchBooleans
{
    // <exported>
    /// <summary>Whether a Boolean's sketch is empty: no faces, or no area.</summary>
    public static bool IsEmpty(Sketch sketch) => sketch.Faces().Count == 0 || Booleans.Same(sketch.Area, 0);

    /// <summary>What an item of a list of sketch tools did that a maker wouldn't mean, by area: as for solids.</summary>
    public static (Booleans.Finding Finding, bool Error)? Missed(string id, Sketch before, Sketch after, int n, string hint)
    {
        var item = $"Item {n} of the tool (numbered from 0)";
        return id == "op.intersect" && IsEmpty(after) ? (Booleans.NoneLeft(n, hint), true)
            : !Booleans.Same(after.Area, before.Area) ? null
            : id switch
            {
                "op.cut" => (new Booleans.Finding("swarf.cut-missed", $"{item} cut nothing: it doesn't touch what is left of the target.", hint), false),
                "op.join" => (new Booleans.Finding("swarf.join-nothing", $"{item} adds nothing: it lies wholly inside the target and what is joined to it before it.", hint), false),
                _ => (new Booleans.Finding("swarf.intersect-nothing", $"{item} changes nothing: it holds all of what is left of the target.", hint), false),
            };
    }

    /// <summary>What a whole Boolean of sketches did that a maker wouldn't mean, by area: a cut, a join or an
    /// intersection that changed nothing. Null for none.</summary>
    public static Booleans.Finding? Warning(string id, Sketch target, Sketch sketch, string hint) => !Booleans.Same(sketch.Area, target.Area) ? null : id switch
    {
        "op.cut" => new Booleans.Finding("swarf.cut-nothing", "The tool doesn't touch the target: nothing was cut.", hint),
        "op.join" => new Booleans.Finding("swarf.join-nothing", "The tool lies wholly inside the target: joining it adds nothing.", hint),
        _ => new Booleans.Finding("swarf.intersect-nothing", "The tool holds the whole target: intersecting them keeps all of the target, so nothing changes.", hint),
    };

    /// <summary>The tool joined to the target sketch, as the Join node joins sketches: a sketch, or a list of them.</summary>
    public static Sketch Join(Sketch target, object tool) => Combined("op.join", target, Booleans.Tools<Sketch>(tool, "Join"), tool is not Sketch);

    /// <summary>The tool cut from the target sketch.</summary>
    public static Sketch Cut(Sketch target, object tool) => Combined("op.cut", target, Booleans.Tools<Sketch>(tool, "Cut"), tool is not Sketch);

    /// <summary>What two sketches share: none is refused.</summary>
    public static Sketch Intersect(Sketch target, object tool) => Combined("op.intersect", target, Booleans.Tools<Sketch>(tool, "Intersect"), tool is not Sketch);

    /// <summary>The target and its tools combined in turn, as the node combines sketches: refused where it is empty, and
    /// what it did that a maker wouldn't mean kept as a warning.</summary>
    public static Sketch Combined(string id, Sketch target, System.Collections.Generic.List<Sketch> tools, bool listed)
    {
        var hint = Booleans.Hint("tool");
        if (tools.Count == 0)
        {
            var (empty, error) = Booleans.EmptyList(id);
            if (error)
            {
                throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
            }

            Warned.Add(empty.Code, empty.Said);
            return target;
        }

        var sketch = target;
        var said = new System.Collections.Generic.List<Booleans.Finding>();
        for (var n = 0; n < tools.Count; n++)
        {
            var next = Warned.Kept(id switch { "op.join" => sketch.Add(tools[n]), "op.cut" => sketch.Subtract(tools[n]), _ => sketch.Intersect(tools[n]) }).Value;
            if (listed && Missed(id, sketch, next, n, hint) is var (finding, error))
            {
                if (error)
                {
                    throw new Refused(finding.Code, finding.Said, finding.Try ?? "");
                }

                said.Add(finding);
            }

            sketch = next;
        }

        if (IsEmpty(sketch))
        {
            var empty = Booleans.Empty(id, "tool", "target", hint);
            throw new Refused(empty.Code, empty.Said, empty.Try ?? "");
        }

        if (said.Count == 0 && Warning(id, target, sketch, hint) is { } warning)
        {
            said.Add(warning);
        }

        foreach (var finding in said)
        {
            Warned.Add(finding.Code, finding.Said);
        }

        return sketch;
    }
    // </exported>
}
