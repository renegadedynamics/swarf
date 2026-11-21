using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Kerf.Swarf.Theme;

/// <summary>Lucide icons (C16), drawn as Lucide draws them: a 2-unit round stroke in a 24-unit box, scaled.</summary>
public static partial class Icons
{
    private static readonly Dictionary<string, Avalonia.Media.Geometry> Geometries = [];

    public static bool Has(string name) => Data.ContainsKey(name);

    /// <summary>An icon in a token's colour (the text's by default). An unknown name is an error, not a blank.</summary>
    public static Control Create(string name, double size = Tokens.IconSize, string colour = Tokens.Text)
    {
        if (!Geometries.TryGetValue(name, out var geometry))
        {
            if (!Data.TryGetValue(name, out var data))
            {
                throw new ArgumentException($"No icon \"{name}\": add it to tools/lucide-icons.py and run it.", nameof(name));
            }

            geometry = Avalonia.Media.Geometry.Parse(data);
            Geometries[name] = geometry;
        }

        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = geometry,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 24,
            Height = 24,
        }.Token(Shape.StrokeProperty, colour);
        // Only drawn: whatever an icon means is said in words by the control or row it is on (C16, names for assistive
        // technology), so a screen reader passes over it.
        return new Viewbox { Width = size, Height = size, Child = path, IsHitTestVisible = false }.Decorative();
    }
}
