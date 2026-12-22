using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>
/// The bodies' colours where several are shown, in turn (C17): here, not in the viewer, so a glTF export takes its bodies' colours
/// from the one table, by their places in the list (the view keeps a body's colour across edits; a file knows none). sRGB, each part from 0 to 1. The dark theme's own are the theme's.
/// </summary>
public static class BodyPalette
{
    /// <summary>The colours, the first the plain face colour, so the first body looks as a lone one does.</summary>
    public static IReadOnlyList<Vector3> Colours { get; } =
    [
        new(0.62f, 0.68f, 0.76f), new(0.55f, 0.72f, 0.58f), new(0.82f, 0.71f, 0.5f), new(0.7f, 0.6f, 0.8f),
        new(0.5f, 0.74f, 0.76f), new(0.82f, 0.6f, 0.62f), new(0.68f, 0.7f, 0.46f), new(0.47f, 0.5f, 0.55f),
    ];

    /// <summary>The colour of the body at a place in the list, from 0, the palette's in turn.</summary>
    public static Vector3 Of(int place) => Colours[place % Colours.Count];
}
