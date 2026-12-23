using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.App;

/// <summary>
/// The last look at words before a maker reads them. What makes a message says its lengths as values
/// (<see cref="InWords"/>), and what shows it writes them in the document's unit; where that was missed, the words read
/// here as they do in millimetres, each length with its unit, never as the characters that carry it
/// (<see cref="InWords.Shown"/>). By kind of place, not by place, so a new panel is covered as it is written: every text,
/// box, tip, title, button and menu, what assistive technology is told, and what the view draws. A test is told of any
/// caught here, and fails (<c>LengthsCarried</c>).
/// </summary>
internal static class ShownWords
{
    private static bool s_watching;

    /// <summary>Watches every control made from now on: once, as the app starts, whatever starts it.</summary>
    internal static void Watch()
    {
        if (s_watching)
        {
            return;
        }

        s_watching = true;
        On<TextBlock>(TextBlock.TextProperty);
        On<Run>(Run.TextProperty);
        On<TextBox>(TextBox.TextProperty);
        On<TextBox>(TextBox.PlaceholderTextProperty);
        On<Control>(ToolTip.TipProperty);
        On<ContentControl>(ContentControl.ContentProperty);
        On<HeaderedContentControl>(HeaderedContentControl.HeaderProperty);
        On<HeaderedItemsControl>(HeaderedItemsControl.HeaderProperty);
        On<HeaderedSelectingItemsControl>(HeaderedSelectingItemsControl.HeaderProperty);
        On<Window>(Window.TitleProperty);
        On<StyledElement>(AutomationProperties.NameProperty);
        On<StyledElement>(AutomationProperties.HelpTextProperty);
        On<StyledElement>(AutomationProperties.ItemStatusProperty);
        Announcer.Reads = Words;
        AvaloniaLabels.Reads = Words;
    }

    private static string Words(string words) => InWords.Shown(words);

    private static void On<T>(AvaloniaProperty property) where T : AvaloniaObject =>
        property.Changed.AddClassHandler<T>((shows, e) =>
        {
            if (e.NewValue is string said && InWords.Shown(said) is var words && !ReferenceEquals(words, said))
            {
                shows.SetCurrentValue(property, words);
            }
        });
}
