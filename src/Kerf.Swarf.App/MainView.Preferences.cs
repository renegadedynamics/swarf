using Avalonia.Controls;
using Avalonia.Styling;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Choices the maker makes that are kept between runs (the theme, the panels' sizes)

    private const string ThemeKey = "theme", SidebarKey = "sidebar", SplitKey = "sidebar.split";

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
