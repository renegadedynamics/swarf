using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>Name a point: a name on a corner of any sketch, for a loft to join its sections by.</summary>
public static partial class BuiltIn
{
    /// <summary>
    /// A name on a corner of a sketch that isn't drawn in Swarf, or was changed after it was drawn (step 12c of
    /// docs/kerf-features.md): a Text's, an imported drawing's, a scaled or rounded one's. The corner is where picked edges
    /// meet, so it is remembered and checked as every picked selection is (C14), never held as a position. A drawn sketch's
    /// own points are better named inside it, by their ids (<see cref="SketchNodes.NameKind"/>).
    /// </summary>
    private static Operation NamePoint() => new()
    {
        Id = "sketch.name-point", DisplayName = "Name a point", Category = "Sketches", Icon = "circle-dot", NameStem = "named",
        Documentation = "Names a corner of a sketch, for a Loft whose Join corners is At named points: it runs from the point of a name on one " +
                        "section to the point of the same name on the next. For a sketch that isn't drawn point by point: text, an imported " +
                        "drawing, a scaled or rounded sketch, which has lost the names it had. In a drawn sketch, name the point there instead.",
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch one of whose corners is named. It is otherwise unchanged." },
            new Parameter("corner", "Corner", ValueKind.Edges)
            {
                Picking = "that meet at the corner",
                Documentation = "The corner to name, by the two edges of the sketch that meet there. They are remembered, and it warns if they come " +
                                "to be other edges.",
                WhenMissing = "Choose A selector for its Corner, then click the two edges of the sketch that meet there.",
            },
            new Parameter("name", "Name", ValueKind.Text)
            {
                Default = new TextValue("a"),
                Documentation = "The point's name: up to 32 letters, digits, - and _, starting with a letter. Give the point it joins on the next " +
                                "section the same one. A sketch has each name once.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.Leads("sketch", carriesOn: "sketch"),
        Evaluate = i =>
        {
            try
            {
                var corner = (EdgesValue)i["corner"];
                return new SketchValue(PointNames.NamedCorner(i.Sketch("sketch"), corner.Edges, ((TextValue)i["name"]).Text)) { Frame = (i["sketch"] as SketchValue)?.Frame };
            }
            catch (Refused refused)
            {
                return Refusal(refused);
            }
        },
        Export = e => $"PointNames.NamedCorner({e["sketch"]}, {e["corner"]}, {e["name"]})",
    };
}
