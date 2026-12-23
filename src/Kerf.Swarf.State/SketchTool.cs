namespace Kerf.Swarf.State;

/// <summary>What a click does in sketch mode.</summary>
public enum SketchTool
{
    /// <summary>Selects entities, for constraining, dimensioning or deleting.</summary>
    Select,

    /// <summary>A chain of lines, click by click, each starting where the last ended.</summary>
    Line,

    /// <summary>Two corners: four lines, joined, horizontal and vertical.</summary>
    Rectangle,

    /// <summary>The centre, then a point on the rim.</summary>
    Circle,

    /// <summary>The centre, the start, then the end, counter-clockwise.</summary>
    Arc,

    /// <summary>From a line's end (or an arc's), an arc carrying on in its direction, joined and tangent, then its end.</summary>
    TangentArc,

    /// <summary>A point.</summary>
    Point,

    /// <summary>The centre, then a corner (or a side's middle, round its circle): equal sides, as many as SketchMode.Sides, held
    /// regular by a construction circle.</summary>
    Polygon,

    /// <summary>One end's centre, the other's, then how wide: two lines and two tangent arcs.</summary>
    Slot,

    /// <summary>Two corners: four sides and four equal arcs at the corners, tangent.</summary>
    RoundedRectangle,

    /// <summary>The start, the end, then a point the arc passes through.</summary>
    ThreePointArc,

    /// <summary>The centre, then a corner: four lines, joined, horizontal and vertical, held symmetric about a
    /// construction point at the centre.</summary>
    CentreRectangle,

    /// <summary>The centre, the end of one axis (its radius and direction), then how far the other reaches: an ellipse, with
    /// its two axes as construction lines, whose ends are its four quadrant points.</summary>
    Ellipse,

    /// <summary>Control points, click by click, a smooth curve steered by them from the first to the last; finished by
    /// Enter, a double-click or a click on the last point again, and closed (smoothly) by a click on the first.</summary>
    Spline,

    /// <summary>A corner where two lines meet (or the two lines), then a radius: an arc tangent to both, the lines
    /// shortened to meet it.</summary>
    Fillet,

    /// <summary>What was selected, mirrored about a line clicked (or an axis chosen in the bar), the copies held
    /// symmetric to their originals.</summary>
    Mirror,

    /// <summary>A click on a piece of a line, arc or circle takes it away, up to where it crosses its neighbours.</summary>
    Trim,

    /// <summary>A click near a line's or an arc's end carries it on to the next thing it meets, joined there.</summary>
    Extend,

    /// <summary>A click on an edge of the model shown behind the sketch makes a model edge of it (F11b): the edge seen on the
    /// sketch's plane, for its geometry to be held to; on a face, one for each edge round its outside.</summary>
    ModelEdge,

    /// <summary>What was selected copied in a line (C20): a click where the first copy goes, the count the bar's; a node of its
    /// own, its count, spacing and angle values to change later.</summary>
    PatternLine,

    /// <summary>What was selected copied round a point: a click on the point to turn about, the count the bar's.</summary>
    PatternCircle,

    /// <summary>A chain of what was selected offset: a click on the side, how far it is the distance (or the bar's).</summary>
    Offset,
}
