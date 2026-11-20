using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.State;

/// <summary>
/// Sketch mode (C20, docs/constrained-sketches.md part 3): drawing a sketch in the view. The drawing's text
/// stays the source: every tool, constraint, dimension and deletion is an edit to it, one undo step, so what's drawn
/// here reads and saves as text, and an assistant can do the same.
/// </summary>
public sealed record SketchMode(NodeId Node, SketchTool Tool, IReadOnlyList<SketchClick> Clicks, IReadOnlyList<string> Selected, bool Construction)
{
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

    /// <summary>What to do next, in words, for the view's hint.</summary>
    public string Hint => (Tool, Clicks.Count) switch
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
        (SketchTool.Polygon, 0) => "Click the centre.",
        (SketchTool.Polygon, _) => "Click a corner: six equal sides. (Add a Polygon from the palette for another number of sides.)",
        (SketchTool.Slot, 0) => "Click the centre of one end.",
        (SketchTool.Slot, 1) => "Click the centre of the other end.",
        (SketchTool.Slot, _) => "Click how wide: the distance from the second centre is the ends' radius.",
        (SketchTool.RoundedRectangle, 0) => "Click one corner.",
        (SketchTool.RoundedRectangle, _) => "Click the opposite corner; the corners are rounded a fifth of the short side.",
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
public sealed record SketchSaid(string Text, bool Problem)
{
    /// <summary>Whether it outlasts the next click on the view: it was said because of the press that click began with (a
    /// press on the view closing the dimension's box, "Nothing was changed"), so the click mustn't take it away at once.</summary>
    public bool OutlastsClick { get; init; }

    /// <summary>Constraints taken away by what was done, for the app to say until the maker dismisses it, with a way to put
    /// each back (<see cref="SketchCommands.PutBack"/>): what's said in the bar goes at the next click.</summary>
    public IReadOnlyList<SketchTaken> Taken { get; init; } = [];
}

/// <summary>A constraint taken away because one added holds what it held: its sketch, what it held in words ("On: p on
/// l", never Kerf's id, which another constraint has once it's gone), its line of the drawing to put back, and the name of
/// the constraint added ("Fix").</summary>
public sealed record SketchTaken(NodeId Sketch, string Held, string Line, string Added);

/// <summary>A size being typed while a shape is drawn: the text as it stands, the sizes already typed for it (a
/// rectangle's width, kept with Tab while its height is typed), and why what was typed couldn't be taken.</summary>
public sealed record SketchSize(string Text, IReadOnlyList<string> Kept, string? Problem = null);

