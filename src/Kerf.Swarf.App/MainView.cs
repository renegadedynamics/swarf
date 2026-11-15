using Avalonia.Controls;
using Avalonia.Layout;

namespace Kerf.Swarf.App;

/// <summary>The window's content. A placeholder until roadmap step 6 builds the sheet, the inspector and the view.</summary>
public sealed class MainView : UserControl
{
    public MainView() =>
        Content = new TextBlock
        {
            Text = "Swarf",
            FontSize = 32,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
}
