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

    /// <summary>The centre, then a corner: six equal sides, corners on a construction circle (part 3, a starter's shape).</summary>
    Polygon,

    /// <summary>One end's centre, the other's, then how wide: two lines and two tangent arcs.</summary>
    Slot,

    /// <summary>Two corners: four sides and four equal arcs at the corners, tangent.</summary>
    RoundedRectangle,
}
