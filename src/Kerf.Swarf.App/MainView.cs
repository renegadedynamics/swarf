using Avalonia.Controls;

namespace Kerf.Swarf.App;

/// <summary>The window's content: for now roadmap step 5's viewer demo, until step 6 builds the sheet, the inspector and
/// the view around it.</summary>
public sealed class MainView : UserControl
{
    public MainView() => Content = new ViewerDemo();
}
