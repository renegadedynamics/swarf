using Avalonia.Controls;
using Avalonia.Styling;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Choices the maker makes that are kept between runs (the theme, the panels' sizes)

    private const string ThemeKey = "theme", SidebarKey = "sidebar", SplitKey = "sidebar.split", ExplainedKey = "inspector.explained", CompactKey = "inspector.compact";

    /// <summary>The palette's theme: applied, and kept in the preferences.</summary>
    private void SetTheme(ThemeVariant variant)
    {
        ApplyTheme(variant);
        Preferences?.Set(ThemeKey, variant == ThemeVariant.Light ? "light" : variant == ThemeVariant.Dark ? "dark" : "system");
    }

    internal static void ApplyTheme(ThemeVariant variant)
    {
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = variant;
        }
    }

    private void RestoreTheme()
    {
        switch (Preferences?.Get(ThemeKey))
        {
            case "light":
                ApplyTheme(ThemeVariant.Light);
                break;
            case "dark":
                ApplyTheme(ThemeVariant.Dark);
                break;
        }
    }

    /// <summary>How the inspector looks, as the palette and its own menu call its two choices.</summary>
    internal const string ExplanationsTitle = "Explanations in the inspector, on or off", CompactTitle = "Compact inspector, on or off";

    /// <summary>The inspector's look: applied, and kept in the preferences.</summary>
    private void SetLook(Views.PanelLook look)
    {
        _inspector.Look = look;
        Preferences?.Set(ExplainedKey, look.Explained ? "yes" : "no");
        Preferences?.Set(CompactKey, look.Compact ? "yes" : "no");
    }

    private void RestoreLook() =>
        _inspector.Look = new(Preferences?.Get(ExplainedKey) != "no", Preferences?.Get(CompactKey) == "yes");

    /// <summary>Keeps the sidebar's width and how its height is shared between the graph and the inspector, after either
    /// splitter is dragged.</summary>
    internal void RememberPanels()
    {
        Preferences?.Set(SidebarKey, _layout.ColumnDefinitions[0].Width.ToString());
        Preferences?.Set(SplitKey, $"{_panels.RowDefinitions[0].Height};{_panels.RowDefinitions[2].Height}");
    }

    private void RestorePanels()
    {
        // A width too narrow to use, or wider than a screen, is taken for a mistake: the default stays.
        if (Length(Preferences?.Get(SidebarKey)) is { IsAbsolute: true, Value: >= 240 and <= 4000 } width)
        {
            _layout.ColumnDefinitions[0].Width = width;
        }

        var split = Preferences?.Get(SplitKey)?.Split(';') ?? [];
        if (split.Length == 2 && Length(split[0]) is { Value: > 0 } graph && Length(split[1]) is { Value: > 0 } inspector)
        {
            (_panels.RowDefinitions[0].Height, _panels.RowDefinitions[2].Height) = (graph, inspector);
        }
    }

    private static GridLength? Length(string? text)
    {
        try
        {
            return text is null ? null : GridLength.Parse(text);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
