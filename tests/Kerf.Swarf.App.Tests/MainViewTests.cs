using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.App.Tests;

public sealed class MainViewTests
{
    [AvaloniaFact]
    public void The_main_view_shows_and_renders_headlessly()
    {
        var window = new Window { Width = 640, Height = 400, Content = new MainView() };
        window.Show();
        Assert.IsType<ViewerDemo>(((MainView)window.Content!).Content);

        // A frame drawn without a screen (C4). The headless platform has no OpenGL, so the viewer draws nothing here.
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(640, frame!.PixelSize.Width);
    }

    [Fact]
    public async Task The_demo_sheet_makes_a_valid_part()
    {
        var sheet = ViewerDemo.DemoSheet();
        var values = await new Evaluator().Evaluate(sheet, TestContext.Current.CancellationToken);
        Assert.All(sheet.Rows, r => Assert.IsNotType<ErrorValue>(values[r.Id]));
        var part = Assert.IsType<PartValue>(values[sheet.Rows[^1].Id]).Part;
        Assert.True(part.IsValid);
    }

    [AvaloniaFact]
    public async Task The_demo_puts_the_part_in_the_viewer_and_says_what_it_is()
    {
        var demo = new ViewerDemo();
        var window = new Window { Width = 640, Height = 400, Content = demo };
        window.Show();
        await demo.Ready.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        var item = Assert.Single(demo.Session.Scene.Items);
        Assert.True(item.FaceCount > 10);
        var status = ((Grid)demo.Content!).Children.OfType<TextBlock>().Single().Text;
        Assert.Contains($"bracket: {item.FaceCount} faces", status);
    }

    [AvaloniaFact]
    public async Task Clicking_selects_and_shift_clicking_adds_to_the_selection()
    {
        var demo = new ViewerDemo();
        var window = new Window { Width = 640, Height = 400, Content = demo };
        window.Show();
        await demo.Ready.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        var session = demo.Session;
        session.Resize(640, 400, 1);
        session.FitAll(animate: false);

        // Pixels over the part: cast a grid of rays until two different faces are found.
        var faces = new List<(double X, double Y, ElementRef Face)>();
        for (var x = 100; x < 540 && faces.Count < 2; x += 20)
        {
            for (var y = 80; y < 320 && faces.Count < 2; y += 20)
            {
                if (session.PickAt(x, y, ElementKinds.Faces).Top is { } hit && faces.All(f => f.Face != hit.Element))
                {
                    faces.Add((x, y, hit.Element));
                }
            }
        }

        Assert.Equal(2, faces.Count);
        session.Filter = ElementKinds.Faces;
        Click(faces[0].X, faces[0].Y, Viewer.Modifiers.None);
        Assert.Equal([faces[0].Face], session.Highlighted);
        Click(faces[1].X, faces[1].Y, Viewer.Modifiers.Shift);
        Assert.Equal(2, session.Highlighted.Count);
        Click(faces[1].X, faces[1].Y, Viewer.Modifiers.Shift); // again: out
        Assert.Equal([faces[0].Face], session.Highlighted);

        void Click(double x, double y, Viewer.Modifiers modifiers)
        {
            session.PointerDown(x, y, Viewer.PointerButton.Left);
            session.PointerUp(x, y, Viewer.PointerButton.Left, modifiers);
        }
    }
}
