using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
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

    // What has been put in plain words and not looked at again yet. A control that keeps its text in two places (a drop-down
    // list that can be typed in) writes it back as it was, during the change or as the change that was answered goes on to
    // what is bound to it: answered each time, they would go round without end. So each is answered once, and looked at once
    // more when all that is done, before anything is drawn.
    [ThreadStatic]
    private static HashSet<(AvaloniaObject, AvaloniaProperty)>? s_putting;

    private static void On<T>(AvaloniaProperty property) where T : AvaloniaObject =>
        property.Changed.AddClassHandler<T>((shows, e) =>
        {
            // A drop-down list keeps its choice's text in a box it shows only where it can be typed in; put in other words
            // there, it would look for an item of those words, and choose it or none.
            if (e.NewValue is not string said || shows is TextBox { TemplatedParent: ComboBox { IsEditable: false } })
            {
                return;
            }

            var words = InWords.Shown(said);
            var putting = s_putting ??= [];
            if (ReferenceEquals(words, said) || !putting.Add((shows, property)))
            {
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (shows.GetValue(property) is string left && InWords.Plain(left) is var plain && !ReferenceEquals(plain, left))
                    {
                        shows.SetCurrentValue(property, plain);
                    }
                }
                finally
                {
                    putting.Remove((shows, property));
                }
            }, DispatcherPriority.Send);
            shows.SetCurrentValue(property, words);
        });
}
