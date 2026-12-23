using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- A shape's first point typed as an X and a Y, and a line's angle (pick by keys, piece D; C15, C20)

    // The held kind a line's typed angle waits as until the line is shaped (Shape): an angle from the sketch's own X axis.
    private const string FromXAxis = "x-angle@0";

    /// <summary>How close a typed point must be to a point already drawn to be joined to it, in millimetres: a millionth,
    /// well past the solver's closeness for a point it solved on a slant (8.660254037844387 for 10 cos 30°) and a thousandth
    /// of the drawing's last place (it stores thousandths), so no two points it could tell apart are ever joined.</summary>
    public const double Joined = 1e-6;

    /// <summary>A point of the drawing in words: "line1's start", "circle1's centre", "point1".</summary>
    public static string PointWords(string reference) => reference.Split('.') switch
    {
        [var id, "center"] => $"{id}'s centre",
        [var id, var part] => $"{id}'s {part}",
        _ => reference,
    };

    /// <summary>
    /// Where a typed X and Y put a shape's first point, and what holds it (<see cref="SketchTyped"/>); or why it can't be
    /// placed. Either may be left empty, the pointer giving it, unheld; both empty is said, as nothing was typed.
    /// </summary>
    private static (SketchClick? Click, string? Problem) TypedPoint(AppState s, SketchMode m, Point2D pointer)
    {
        if (m.Size is not { } size)
        {
            return (null, null);
        }

        // A polygon's sides come first, kept before its X.
        var texts = size.Kept.Append(size.Text).Skip(m.Tool == SketchTool.Polygon ? 1 : 0).ToList();
        var (x, y) = (texts.ElementAtOrDefault(0)?.Trim() ?? "", texts.ElementAtOrDefault(1)?.Trim() ?? "");
        if (x.Length == 0 && y.Length == 0)
        {
            return (null, "Type the X, then Tab and the Y; or press Esc and place the point with the pointer.");
        }

        var (atX, heldX, zeroX, whyX) = Coordinate(s, m, "X", x, pointer.X);
        if (whyX is not null)
        {
            return (null, whyX);
        }

        var (atY, heldY, zeroY, whyY) = Coordinate(s, m, "Y", y, pointer.Y);
        if (whyY is not null)
        {
            return (null, whyY);
        }

        return (new SketchClick(new Point2D(atX, atY), null) { Typed = new SketchTyped(heldX, zeroX, heldY, zeroY) }, null);
    }

    // One coordinate typed: where it puts the point, the distance from the origin that holds it (never less than nothing:
    // the point drawn on its side keeps the side), and whether it's a plain 0 (held by lining up with the origin instead);
    // or, with nothing typed, the pointer's, unheld.
    private static (double At, Argument? Held, bool Zero, string? Problem) Coordinate(AppState s, SketchMode m, string name, string text, double pointer)
    {
        if (text.Length == 0)
        {
            return (pointer, null, false, null);
        }

        var (argument, value, problem) = Length(s, m.Node, text);
        if (problem is not null || argument is null)
        {
            return (0, null, false, $"{name}: \"{text}\" can't be read: {problem}");
        }

        if (value == 0)
        {
            return (0, argument, argument is Literal, null);
        }

        if (value > 0)
        {
            return (value, argument, false, null);
        }

        // Left of the origin, or below it: the distance is how far, so a plain number loses its minus, and anything else
        // (a name, an expression) is held as its negative, which stays true as what it names changes.
        var distance = argument is Literal { Value: NumberValue } literal ? literal.Negated()
            : Read(s, m.Node, $"-({text})", Core.Values.Dimension.Length) is { Argument: { } negated, Problem: null } ? negated
            : null;
        return distance is null
            ? (0, null, false, $"{name}: \"{text}\" is less than nothing, and its distance from the origin can't be written: type it as a plain number.")
            : (value, distance, false, null);
    }
}
