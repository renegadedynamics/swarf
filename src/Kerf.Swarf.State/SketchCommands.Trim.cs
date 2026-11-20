using Kerf.Geometry;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    // ----- Trim and extend: in the next commit.

    private static AppState TrimClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance) => Refuse(s, m, "Trim isn't built yet.");

    private static AppState ExtendClick(AppState s, SketchMode m, SketchView view, Point2D at, double tolerance) => Refuse(s, m, "Extend isn't built yet.");

    private static IEnumerable<SketchStroke> TrimPreview(SketchView view, Point2D pointer, double tolerance) => [];

    private static IEnumerable<SketchStroke> ExtendPreview(SketchView view, Point2D pointer, double tolerance) => [];
}
