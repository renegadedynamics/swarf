using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Sketch mode (C20, docs/constrained-sketches.md part 3): drawing a sketch in the view. The drawing's text
/// stays the source: every tool, constraint, dimension and deletion is an edit to it, one undo step, so what's drawn
/// here reads and saves as text, and an assistant can do the same.
/// </summary>
public sealed record SketchMode(NodeId Node, SketchTool Tool, IReadOnlyList<SketchClick> Clicks, IReadOnlyList<string> Selected, bool Construction)
{
    /// <summary>The plane the sketch is drawn on, as sketch mode last knew it (D11 of docs/format-4.md): kept while the
    /// results are of an older graph, so the drawing plane, the marks and every click stay where the sketch is rather than
    /// falling back to a guess (<see cref="SketchCommands.Frame"/>). Null until it is first known.</summary>
    public global::Kerf.Geometry.Frame3D? Frame { get; init; }

    /// <summary>A dimension's value being typed over in the view (double-click it, or Enter with it selected), or none.</summary>
    public SketchEdit? Editing { get; init; }

    /// <summary>What sketch mode has to say that the hint can't: why a constraint wasn't added, what's free. Said in the
    /// bar above the view until the next thing done there.</summary>
    public SketchSaid? Said { get; init; }

    /// <summary>A size being typed while a shape is drawn (a line's length; a rectangle's width, then its height; a
    /// circle's diameter; an arc's radius), shown beside the pointer, or none.</summary>
    public SketchSize? Size { get; init; }

    /// <summary>Sizes typed for the shape being drawn that wait for its last click to be held by their dimensions (an
    /// arc's radius, typed after its centre): the dimension's kind, and the value as typed.</summary>
    public IReadOnlyList<(string Kind, Argument Value)> Held { get; init; } = [];

    /// <summary>Whether the view shows which ways what's selected is still free to move: set by the bar's count of what's
    /// free, and let go of when the selection changes.</summary>
    public bool ShowingFree { get; init; }

    /// <summary>How many sides the Polygon tool draws (3 to 64), typed or stepped before its centre is placed; kept from one
    /// polygon to the next.</summary>
    public int Sides { get; init; } = 6;

    /// <summary>Whether the Polygon tool draws round its circle (its sides touch it: the size is across the flats), rather
    /// than in it (its corners on it: the size is across the corners).</summary>
    public bool Circumscribed { get; init; }

    /// <summary>What an editing tool works on, chosen before its clicks: the entities Mirror copies (what was selected when
    /// it was chosen), or the two lines of the corner Fillet rounds.</summary>
    public IReadOnlyList<string> Chosen { get; init; } = [];

    /// <summary>How many a pattern makes, what it copies included (1 to 1000), typed or stepped in the bar; kept from one
    /// pattern to the next.</summary>
    public int Count { get; init; } = 3;

    /// <summary>The offset's distance typed in the bar, in millimetres; none, it is how far the click is.</summary>
    public double? Distance { get; init; }

    /// <summary>Whether the Offset tool rounds the corners the offset opens, rather than meeting them sharp.</summary>
    public bool RoundCorners { get; init; }

    /// <summary>What to do next, in words, its length in millimetres.</summary>
    public string Hint => InWords.Plain(Hinted);

    /// <summary>The same as given, its length carried (<see cref="InWords"/>): for the view's hint, which says it in the
    /// document's unit.</summary>
    public string Hinted => (Tool, Clicks.Count) switch
    {
        (SketchTool.Select, _) when Selected.Count > 0 => "Choose a constraint or dimension for what's selected, or press Delete. Shift adds to the selection.",
        (SketchTool.Select, _) => "Click lines, circles, arcs and points to select them; near a line's end selects the end.",
        (SketchTool.Line, 0) => "Click where the line starts.",
        (SketchTool.Line, _) => "Click where it ends; click the same point again, or a point already there, to finish the chain.",
        (SketchTool.Rectangle, 0) => "Click one corner.",
        (SketchTool.Rectangle, _) => "Click the opposite corner.",
        (SketchTool.Circle, 0) => "Click the centre.",
        (SketchTool.Circle, _) => "Click a point on the rim.",
        (SketchTool.Arc, 0) => "Click the centre.",
        (SketchTool.Arc, 1) => "Click where the arc starts.",
        (SketchTool.Arc, _) => "Click where it ends, counter-clockwise from the start.",
        (SketchTool.TangentArc, 0) => "Click the end of a line or an arc to carry on from.",
        (SketchTool.TangentArc, _) => "Click where the arc ends: it leaves tangent to what it starts from. Click the same point again to finish.",
        (SketchTool.Polygon, 0) => $"Click the centre of a polygon of {Sides} sides; type a number, or press + or −, for another.",
        (SketchTool.Polygon, _) when Circumscribed => $"Click the middle of a side: {Sides} equal sides round a construction circle.",
        (SketchTool.Polygon, _) => $"Click a corner: {Sides} equal sides, the corners on a construction circle.",
        (SketchTool.Slot, 0) => "Click the centre of one end.",
        (SketchTool.Slot, 1) => "Click the centre of the other end.",
        (SketchTool.Slot, _) => "Click how wide: the distance from the second centre is the ends' radius.",
        (SketchTool.RoundedRectangle, 0) => "Click one corner.",
        (SketchTool.RoundedRectangle, _) => "Click the opposite corner; the corners are rounded a fifth of the short side.",
        (SketchTool.ThreePointArc, 0) => "Click where the arc starts.",
        (SketchTool.ThreePointArc, 1) => "Click where it ends.",
        (SketchTool.ThreePointArc, _) => "Click a point it passes through, or type its radius.",
        (SketchTool.Ellipse, 0) => "Click the centre of the ellipse.",
        (SketchTool.Ellipse, 1) => "Click the end of its major axis, or type its major radius.",
        (SketchTool.Ellipse, _) => "Click how far its other axis reaches, or type its minor radius.",
        (SketchTool.Spline, 0) => "Click the spline's first control point.",
        (SketchTool.Spline, < SketchCommands.FewestSplinePoints) => "Click its next control point: the curve is drawn towards each, from the first to the last.",
        (SketchTool.Spline, _) => "Click its next control point; press Enter or double-click to finish, or click the first point to close it.",
        (SketchTool.CentreRectangle, 0) => "Click the centre.",
        (SketchTool.CentreRectangle, _) => "Click a corner, or type its width.",
        (SketchTool.Fillet, _) when Chosen.Count == 2 => "Click to set the radius (how far from the corner shows it), or type it.",
        (SketchTool.Fillet, _) when Clicks.Count == 1 => "Click the other line.",
        (SketchTool.Fillet, _) => "Click a corner where two lines meet, or one of two lines.",
        (SketchTool.Mirror, _) => $"Click the line to mirror {(Chosen.Count == 1 ? "it" : $"the {Chosen.Count} selected")} about, or choose an axis.",
        (SketchTool.Trim, _) => "Click the piece of a line, arc or circle to take away, up to where it crosses others.",
        (SketchTool.Extend, _) => "Click near the end of a line or an arc to carry it on to what it meets.",
        (SketchTool.ModelEdge, _) => SketchCommands.ModelEdgeHint,
        (SketchTool.PatternLine, _) => $"Click where the first copy goes: {Count} in all, that far apart, that way. Type a number, or press + or −, for another count.",
        (SketchTool.PatternCircle, _) => $"Click the point to turn about (a point, an end, a centre or the origin): {Count} in all, all the way round. Type a number, or + or −, for another count.",
        (SketchTool.Offset, _) => Distance is { } d ? $"Click the side to offset to: {InWords.Figure(d, d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))} mm from the chain."
                                                    : "Click the side to offset to, as far from the chain as the offset is to be; or type its distance in the bar.",
        _ => "Click where the point goes.",
    } + " Esc steps back.";
}

/// <summary>A dimension's value being typed over in the view: the dimension's id, the text as it stands, whether all of
/// it is selected (as it is when the box opens, so typing replaces it), and why what was typed couldn't be taken.</summary>
public sealed record SketchEdit(string Dimension, string Text, bool Whole, string? Problem = null)
{
    /// <summary>The text the box opened with: Enter with it unchanged changes nothing.</summary>
    public string? Opened { get; init; }
}

/// <summary>Something sketch mode says in its bar: the words, and whether it's a problem (said in the error colour, with
/// its icon) or only telling.</summary>
public sealed record SketchSaid(Words Text, bool Problem)
{
    /// <summary>Whether it outlasts the next click on the view: it was said because of the press that click began with (a
    /// press on the view closing the dimension's box, "Nothing was changed"), so the click mustn't take it away at once.</summary>
    public bool OutlastsClick { get; init; }

    /// <summary>Constraints taken away by what was done, for the app to say until the maker dismisses it, with a way to put
    /// each back (<see cref="SketchCommands.PutBack"/>): what's said in the bar goes at the next click.</summary>
    public IReadOnlyList<SketchTaken> Taken { get; init; } = [];

    /// <summary>What an editing tool (trim, fillet) had to take away because it no longer means anything, or moved onto
    /// what it added, for the app to say until the maker dismisses it, with a way to undo the edit; null if nothing was.</summary>
    public SketchLost? Lost { get; init; }

    /// <summary>The detail behind what's said, where there is any: Kerf's own words for why something was refused, after
    /// Swarf's. Shown where the app shows detail (the bar's tip), never in place of the words.</summary>
    public string? Detail { get; init; }
}

/// <summary>Constraints and dimensions an editing tool took away because what they held has gone (the end of a piece
/// trimmed off, a length that's no longer the line's): the tool ("Trim"), each by what it held ("Length: line1 = 40 mm",
/// never Kerf's id), and the sketch's graph just after, so undoing it can be offered only while it's still the last
/// change.</summary>
public sealed record SketchLost(string Tool, IReadOnlyList<string> Held, Core.Graphs.Graph After)
{
    /// <summary>What the tool says of it in its own words, instead of what was taken away (a fillet's account of what it
    /// moved onto what it added); null for the usual words.</summary>
    public string? Account { get; init; }

    /// <summary>What the banner says of it.</summary>
    public string Text => Account ?? $"{Tool} took away {(Held.Count == 1 ? "what" : $"{Held.Count} things that")} no longer meant anything: " +
                          $"{string.Join("; ", Held)}. Undo puts {(Held.Count == 1 ? "it" : "them")} back with what {Tool.ToLowerInvariant()} changed.";
}

/// <summary>A constraint taken away because one added holds what it held: its sketch, what it held in words ("On: p on
/// l", never Kerf's id, which another constraint has once it's gone), its line of the drawing to put back, and the name of
/// the constraint added ("Fix").</summary>
public sealed record SketchTaken(NodeId Sketch, string Held, string Line, string Added);

/// <summary>A size being typed while a shape is drawn: the text as it stands, the sizes already typed for it (a
/// rectangle's width, kept with Tab while its height is typed), and why what was typed couldn't be taken.</summary>
public sealed record SketchSize(string Text, IReadOnlyList<string> Kept, string? Problem = null);

