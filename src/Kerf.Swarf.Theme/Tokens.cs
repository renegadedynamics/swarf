using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Theme;

/// <summary>
/// The design tokens (C16): a small set of colours (light and dark), spacing, radii and type sizes. Colours are
/// Avalonia resources under the keys below, one value per theme, so views bind to them and follow the theme; the
/// viewer gets the same colours through <see cref="ViewerColours"/>. One accent, used for what is selected.
/// </summary>
public static class Tokens
{
    // ----- Colour keys
    public const string Background = "Swarf.Background";     // behind everything
    public const string Surface = "Swarf.Surface";           // panels
    public const string Hover = "Swarf.Hover";               // a node or button under the cursor
    public const string Selected = "Swarf.Selected";         // the selected node
    public const string Border = "Swarf.Border";
    public const string Text = "Swarf.Text";
    public const string Muted = "Swarf.Muted";               // secondary text: labels, units, hints
    public const string Accent = "Swarf.Accent";
    public const string AccentText = "Swarf.AccentText";     // text on the accent
    public const string Error = "Swarf.Error";
    public const string Warning = "Swarf.Warning";           // might be wrong, though not an error
    public const string Uses = "Swarf.Uses";                 // nodes the highlighted node uses
    public const string UsedBy = "Swarf.UsedBy";             // nodes that use it
    public const string Joined = "Swarf.Joined";             // nodes joined: each working on the node before
    public const string AxisX = "Swarf.AxisX";               // the X axis in the view: red
    public const string AxisY = "Swarf.AxisY";               // the Y axis: green
    public const string AxisZ = "Swarf.AxisZ";               // the Z axis: blue

    /// <summary>A colour as a row's background, strong (something direct) or faint (something further away): the
    /// highlights while dragging, so a row's text stays readable over them.</summary>
    public static string Tint(string key) => key + ".Tint";

    public static string Faint(string key) => key + ".Faint";

    private static readonly string[] Tinted = [Error, Warning, Uses, UsedBy, Joined];

    // ----- Spacing, radii and type, in device-independent pixels
    public const double SpaceXs = 4, SpaceS = 8, SpaceM = 12, SpaceL = 16, SpaceXl = 24;
    public const double RadiusS = 4, RadiusM = 6, RadiusL = 10;
    public const double TextSmall = 11, TextBody = 13, TextTitle = 15;
    public const double IconSize = 16;

    private static readonly Dictionary<string, (Avalonia.Media.Color Light, Avalonia.Media.Color Dark)> Colours = new()
    {
        [Background] = (Rgb(0xF6F7F9), Rgb(0x16181B)),
        [Surface] = (Rgb(0xFFFFFF), Rgb(0x1E2125)),
        [Hover] = (Rgb(0xF0F2F5), Rgb(0x272B30)),
        [Selected] = (Rgb(0xFFF1E6), Rgb(0x3A2A1E)),
        [Border] = (Rgb(0xDDE1E6), Rgb(0x30353B)),
        [Text] = (Rgb(0x1F2328), Rgb(0xE6E8EB)),
        [Muted] = (Rgb(0x6B7280), Rgb(0x9AA1AA)),
        [Accent] = (Rgb(0xE8690F), Rgb(0xFF8A3D)),
        [AccentText] = (Rgb(0xFFFFFF), Rgb(0x1A1206)),
        [Error] = (Rgb(0xC9252D), Rgb(0xFF6B6B)),
        [Warning] = (Rgb(0xA86A00), Rgb(0xE8B341)),
        [Uses] = (Rgb(0x2F7DD1), Rgb(0x5AA2F0)),
        [UsedBy] = (Rgb(0x2E9E6B), Rgb(0x4CC38A)),
        [Joined] = (Rgb(0x7C3AED), Rgb(0xA78BFA)),
        // The axes' red, green and blue: the red pinker than the accent's orange, and red and green apart in lightness
        // as well as hue, for the commonest colour blindness. Each axis has its letter, in the background colour on a
        // pill of the axis's, readable on it (4.5:1 or more), so colour is never all that tells them apart.
        [AxisX] = (Rgb(0xB5172F), Rgb(0xFF5C72)),
        [AxisY] = (Rgb(0x2E7D32), Rgb(0x7BD86A)),
        [AxisZ] = (Rgb(0x1D4ED8), Rgb(0x5B9BFF)),
    };

    private static Avalonia.Media.Color Rgb(uint rgb) => Avalonia.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Adds the tokens to the application's resources and gives Fluent the accent.</summary>
    public static void Install(Application app, FluentTheme fluent)
    {
        var light = new ResourceDictionary();
        var dark = new ResourceDictionary();
        foreach (var (key, (l, d)) in Colours)
        {
            light[key] = new SolidColorBrush(l);
            dark[key] = new SolidColorBrush(d);
        }

        foreach (var key in Tinted)
        {
            var (l, d) = Colours[key];
            light[Tint(key)] = new SolidColorBrush(l, 0.3);
            light[Faint(key)] = new SolidColorBrush(l, 0.13);
            dark[Tint(key)] = new SolidColorBrush(d, 0.3);
            dark[Faint(key)] = new SolidColorBrush(d, 0.13);
        }

        app.Resources.ThemeDictionaries[ThemeVariant.Light] = light;
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = dark;
        fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = Colours[Accent].Light };
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Colours[Accent].Dark };
    }

    public static Avalonia.Media.Color ColourOf(string key, ThemeVariant variant) =>
        variant == ThemeVariant.Dark ? Colours[key].Dark : Colours[key].Light;

    /// <summary>A token's colour for a theme, as the viewer takes colours.</summary>
    public static Vector3 ViewerColour(string key, ThemeVariant variant)
    {
        var c = ColourOf(key, variant);
        return new(c.R / 255f, c.G / 255f, c.B / 255f);
    }

    /// <summary>The viewer's colours for a theme, from the same tokens: everything it draws, so nothing is left in the
    /// light theme's colours on a dark background.</summary>
    public static ViewerColours ViewerColours(ThemeVariant variant)
    {
        var dark = variant == ThemeVariant.Dark;
        var accent = ViewerColour(Accent, variant);
        var cubeFace = dark ? new Vector3(0.24f, 0.26f, 0.29f) : new Vector3(0.88f, 0.9f, 0.93f);
        var cubeText = dark ? new Vector3(0.85f, 0.87f, 0.9f) : new Vector3(0.25f, 0.28f, 0.33f);
        return new ViewerColours
        {
            Background = ViewerColour(Background, variant),
            Face = dark ? new Vector3(0.52f, 0.57f, 0.64f) : new Vector3(0.62f, 0.68f, 0.76f),
            Edge = dark ? new Vector3(0.08f, 0.09f, 0.1f) : new Vector3(0.12f, 0.14f, 0.18f),
            Accent = accent,
            Hover = Vector3.Lerp(accent, Vector3.One, dark ? 0.25f : 0.4f),
            // On the light hover colour, the light theme's dark text; on the dark theme's, the text on the accent.
            HoverText = dark ? ViewerColour(AccentText, variant) : cubeText,
            Button = dark ? Vector3.Lerp(cubeFace, Vector3.One, 0.08f) : Vector3.Lerp(cubeFace, Vector3.One, 0.5f),
            Pivot = ViewerColour(Error, variant),
            CubeFace = cubeFace,
            CubeText = cubeText,
            // A section's caps a darker clay on a dark background, their hatching lighter, so the lines still show.
            Cap = dark ? new Vector3(0.46f, 0.36f, 0.32f) : new Vector3(0.78f, 0.62f, 0.55f),
            Hatch = dark ? new Vector3(0.76f, 0.6f, 0.52f) : new Vector3(0.45f, 0.3f, 0.25f),
            // The grid and the bed in the muted text colour, which the grid draws translucent over the background.
            Grid = ViewerColour(Muted, variant),
            AxisX = ViewerColour(Tokens.AxisX, variant),
            AxisY = ViewerColour(Tokens.AxisY, variant),
            AxisZ = ViewerColour(Tokens.AxisZ, variant),
            Bed = ViewerColour(Muted, variant),
            Warning = ViewerColour(Tokens.Warning, variant),
            Error = ViewerColour(Error, variant),
            Bodies = BodyColours(variant),
        };
    }

    /// <summary>
    /// The bodies' colours, where the view shows several (the roadmap's "Measure and context"), in turn: the first is the
    /// plain face colour, so a model's first body looks as a lone body does. Muted, mid-light tints, each apart from the
    /// next in hue and lightness, none near the accent's orange (what's picked), the hover's peach, a Boolean's tool's red,
    /// green or blue at full strength, or the ghosts' grey. Each body's name is beside its swatch in the list too, so its
    /// colour is never all that tells it.
    /// </summary>
    public static IReadOnlyList<Vector3> BodyColours(ThemeVariant variant) => variant == ThemeVariant.Dark
        ?
        [
            new(0.52f, 0.57f, 0.64f), new(0.42f, 0.6f, 0.47f), new(0.66f, 0.57f, 0.4f), new(0.58f, 0.5f, 0.68f),
            new(0.38f, 0.6f, 0.62f), new(0.68f, 0.48f, 0.52f), new(0.56f, 0.58f, 0.37f), new(0.62f, 0.64f, 0.68f),
        ]
        :
        [
            new(0.62f, 0.68f, 0.76f), new(0.55f, 0.72f, 0.58f), new(0.82f, 0.71f, 0.5f), new(0.7f, 0.6f, 0.8f),
            new(0.5f, 0.74f, 0.76f), new(0.82f, 0.6f, 0.62f), new(0.68f, 0.7f, 0.46f), new(0.47f, 0.5f, 0.55f),
        ];

    /// <summary>Swarf's restyling of Fluent's controls: flat icon buttons that show the hover token and fade when
    /// disabled, rather than Fluent's grey boxes.</summary>
    public static Styles Styles()
    {
        static Selector Presenter(Func<Selector?, Selector> button) =>
            button(null).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>();
        var flat = (Selector? x) => x.OfType<Button>().Class("flat");
        return new Styles
        {
            new Style(x => Presenter(y => flat(y).Class(":pointerover")))
            {
                Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, new DynamicResourceExtension(Hover)) },
            },
            new Style(x => Presenter(y => flat(y).Class(":pressed")))
            {
                Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, new DynamicResourceExtension(Border)) },
            },
            new Style(x => Presenter(y => flat(y).Class(":disabled")))
            {
                Setters = { new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent) },
            },
            new Style(x => flat(x).Class(":disabled"))
            {
                Setters = { new Setter(Visual.OpacityProperty, 0.35) },
            },
        };
    }

    /// <summary>Binds a property to a token, so it follows the theme.</summary>
    public static T Token<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }
}
