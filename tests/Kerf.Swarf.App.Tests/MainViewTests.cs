using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Xunit;

namespace Kerf.Swarf.App.Tests;

public sealed class MainViewTests
{
    [AvaloniaFact]
    public void The_main_view_shows_and_renders_headlessly()
    {
        var window = new Window { Width = 640, Height = 400, Content = new MainView() };
        window.Show();

        var text = Assert.IsType<TextBlock>(((MainView)window.Content!).Content);
        Assert.Equal("Swarf", text.Text);

        // A frame drawn without a screen: the start of the screenshots UI tests will take (C4).
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(640, frame!.PixelSize.Width);
    }
}
