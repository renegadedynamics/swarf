using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>The seven standard views (the roadmap's keys step 2): each looks at the whole scene from one side, or from a
/// corner for the isometric view.</summary>
public enum StandardView
{
    Front,
    Back,
    Left,
    Right,
    Top,
    Bottom,
    Isometric,
}

/// <summary>
/// Which way each standard view looks. Swarf is Z up, so the front is the side facing −Y, as the view cube's FRONT is:
/// Front looks along +Y with X to the right and Z up; Back along −Y; Left along +X (from the left, −X, side); Right along
/// −X; Top straight down Z with +Y up the screen, as a drawing is; Bottom straight up Z with X to the right and −Y up the
/// screen (the turntable camera's way of looking up, and the cube's BOTTOM label); Isometric from (+X, −Y, +Z), as the view
/// starts. A program that is Y up (SOLIDWORKS) has its Front looking along −Z instead: the guide says so.
/// </summary>
public static class StandardViews
{
    /// <summary>The direction a view looks in, from the eye towards the model.</summary>
    public static Vector3 Direction(StandardView view) => view switch
    {
        StandardView.Front => Vector3.UnitY,
        StandardView.Back => -Vector3.UnitY,
        StandardView.Left => Vector3.UnitX,
        StandardView.Right => -Vector3.UnitX,
        StandardView.Top => -Vector3.UnitZ,
        StandardView.Bottom => Vector3.UnitZ,
        StandardView.Isometric => Camera.Isometric,
        _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Not a standard view."),
    };

    /// <summary>The view's name as a maker reads it ("Front").</summary>
    public static string Name(StandardView view) => view.ToString();
}
