using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A reference image in the app (the roadmap's "a reference image scaled by two points"): brought in by Reference image…
/// with nothing asked, drawn in the view (decoded by Avalonia's own decoder) and under a sketch on its plane, never a body;
/// scaled by two points clicked on it and the distance typed, or by typing the points with no pointer at all; hidden in the
/// view and shown again. Headless, a fresh window each case.
/// </summary>
public sealed class ReferenceImageUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Until(MainView view, Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Waited for {what}.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !done());
    }

    // A 40 × 20 picture whose left half is red and right half blue, so its decoded pixels can be told apart.
    private static readonly byte[] Halves = TestPictures.Png(40, 20, (x, _) => x < 20 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255));

    private static async Task<(Window Window, MainView View, Core.Graphs.NodeId Node)> WithPicture(ReferenceImageUiTests test)
    {
        var (window, view) = test.Open();
        test._files.ToImport = ("bracket photo.png", null, Halves);
        await view.ImportPictureAsync();
        await Until(view, () => view.Model.Session.Pictures.Count == 1, "the picture to be drawn");
        return (window, view, Assert.Single(view.Store.State.Graph.Nodes).Id);
    }

    [AvaloniaFact]
    public async Task Reference_image_brings_a_picture_in_with_nothing_asked_drawn_in_the_view_and_said_not_yet_scaled()
    {
        var (window, view, id) = await WithPicture(this);
        var node = view.Store.State.Graph[id];
        Assert.Equal(BuiltIn.ImportImageId, node.Operation);
        Assert.Equal("bracket_photo", node.Name);
        var picture = Assert.IsType<PictureValue>(view.Store.State.ResultOf(id));
        Assert.Contains(picture.Warnings, w => w.Code == "swarf.image-unscaled");

        // Drawn as decoded: 40 × 20, red on the left, blue on the right, its corners where the node lays it (100 mm wide).
        var frame = Assert.Single(view.Model.Session.Pictures);
        Assert.Equal((40, 20), (frame.Width, frame.Height));
        Assert.Equal((255, 0, 0, 255), (frame.Rgba[0], frame.Rgba[1], frame.Rgba[2], frame.Rgba[3]));
        var right = ((10 * 40) + 39) * 4;
        Assert.Equal((0, 0, 255), (frame.Rgba[right], frame.Rgba[right + 1], frame.Rgba[right + 2]));
        Assert.Equal(new Vector3(-50, 25, 0), frame.Corners[0]);
        Assert.Equal(new Vector3(50, -25, 0), frame.Corners[2]);
        Assert.Equal(0.5f, frame.Opacity);

        // Never an item of the scene, a body, or the graph's result.
        Assert.Empty(view.Model.Session.Scene.Items);
        Assert.Null(Shown.For(view.Store.State)?.Shape);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Two_points_clicked_on_the_picture_scale_it_once_the_distance_is_typed_and_Esc_stops()
    {
        var (window, view, id) = await WithPicture(this);
        view.Store.Dispatch(s => s with { Selected = id });
        var command = view.PaletteCommands().Single(i => i.Title == ReferenceImages.ScaleCommand);
        Assert.Null(command.Unavailable);
        command.Invoke(_ => { });
        Assert.True(view.Model.Scaling);

        // Esc stops, the picture as it was.
        Assert.True(view.Model.StopScaling());
        Assert.False(view.Model.Scaling);

        view.Model.ScaleByTwoPoints(id);
        // Unscaled, 100 mm wide: a pixel is 2.5 mm. The points 10 and 30 pixels from the left, on the middle row.
        Assert.True(view.Model.ScalingClick(new Vector3(-25, 0, 0)));
        Assert.True(view.Model.Scaling);
        Assert.True(view.Model.ScalingClick(new Vector3(25, 0, 0)));
        Assert.False(view.Model.Scaling);
        // The points picked and no distance typed yet: not scaled, and it says the distance is wanted, never a distance
        // nobody gave.
        await Until(view, () => view.Store.State.Graph[id].Arguments.ContainsKey("to-x") && view.Store.State.ResultOf(id) is PictureValue, "the points");
        var waiting = (PictureValue)view.Store.State.ResultOf(id)!;
        Assert.False(waiting.Scaled);
        Assert.Equal(100, waiting.Width, 9);
        Assert.Contains(waiting.Warnings, w => w.Code == "swarf.image-unscaled" && w.Message.Contains("distance between them is wanted", StringComparison.Ordinal));
        Assert.False(view.Store.State.Graph[id].Arguments.ContainsKey("distance"));

        var node = view.Store.State.Graph[id];
        Assert.Equal(BuiltIn.ScaleByPoints, ((ChoiceValue)((Core.Graphs.Literal)node.Arguments["scale"]).Value).Choice);
        Assert.Equal(10, ((NumberValue)((Core.Graphs.Literal)node.Arguments["from-x"]).Value).Number, 6);
        Assert.Equal(30, ((NumberValue)((Core.Graphs.Literal)node.Arguments["to-x"]).Value).Number, 6);
        Assert.Equal(10, ((NumberValue)((Core.Graphs.Literal)node.Arguments["to-y"]).Value).Number, 6);

        // The distance is typed next: its box has the keyboard.
        await Until(view, () => TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is Control { Name: "Edit.distance" }, "the distance's box to have the focus");
        var box = (TextBox)TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement()!;
        box.Text = "8";
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Until(view, () => view.Store.State.ResultOf(id) is PictureValue { MillimetresPerPixel: var mm } && Math.Abs(mm - 0.4) < 1e-9, "the distance");
        Assert.Equal(16, ((PictureValue)view.Store.State.ResultOf(id)!).Width, 9);
        Assert.Empty(view.Store.State.ResultOf(id)!.Warnings);

        // Emptied, it is not given again, and the picture says it is wanted.
        var typed = view.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "Edit.distance");
        typed.Focus();
        typed.Text = "";
        typed.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Until(view, () => !view.Store.State.Graph[id].Arguments.ContainsKey("distance") && view.Store.State.ResultOf(id) is PictureValue { Scaled: false }, "the distance taken away");
        view.Store.Dispatch(Commands.Undo);
        await Until(view, () => view.Store.State.ResultOf(id) is PictureValue { Scaled: true }, "the distance back");

        // A click off the picture is said, and taken as nothing.
        view.Model.ScaleByTwoPoints(id);
        Assert.True(view.Model.ScalingClick(new Vector3(500, 500, 0)));
        Assert.True(view.Model.Scaling);
        view.Model.StopScaling();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_scale_is_set_without_a_pointer_by_typing_the_points_and_the_distance()
    {
        var (window, view, id) = await WithPicture(this);
        view.Store.Dispatch(s => ReferenceImages.Scale(s, id, (0, 0), (40, 0), 20));
        await Until(view, () => view.Store.State.ResultOf(id) is PictureValue { Scaled: true }, "the scale");
        Assert.Equal(0.5, ((PictureValue)view.Store.State.ResultOf(id)!).MillimetresPerPixel, 9);
        // One undo step takes it back to unscaled.
        view.Store.Dispatch(Commands.Undo);
        await Until(view, () => view.Store.State.ResultOf(id) is PictureValue { Scaled: false }, "the undo");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_scale_command_says_why_not_with_nothing_or_something_else_selected()
    {
        var (window, view) = Open();
        Assert.Equal("Nothing is selected to scale: select a reference image first.",
            view.PaletteCommands().Single(i => i.Title == ReferenceImages.ScaleCommand).Unavailable);
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Until(view, () => true, "the box");
        Assert.Contains("isn't a reference image", view.PaletteCommands().Single(i => i.Title == ReferenceImages.ScaleCommand).Unavailable, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Hiding_takes_it_out_of_the_view_only_and_Show_all_brings_it_back()
    {
        var (window, view, id) = await WithPicture(this);
        view.Store.Dispatch(s => s with { Selected = id });
        var graph = view.Store.State.Graph;
        view.PaletteCommands().Single(i => i.Title == "Hide the reference image").Invoke(_ => { });
        await Until(view, () => view.Model.Session.Pictures.Count == 0, "the picture to be hidden");
        Assert.Same(graph, view.Store.State.Graph); // the view's alone: no edit
        Assert.NotNull(view.PaletteCommands().Single(i => i.Title == ReferenceImages.ScaleCommand).Unavailable);
        view.Store.Dispatch(Commands.ShowAll);
        await Until(view, () => view.Model.Session.Pictures.Count == 1, "the picture to be shown again");

        // Suppressed, it is drawn no more; switched back on, it is.
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph[id] with { Suppressed = true })));
        await Until(view, () => view.Model.Session.Pictures.Count == 0, "the suppressed picture to go");
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(s.Graph[id] with { Suppressed = false })));
        await Until(view, () => view.Model.Session.Pictures.Count == 1, "the picture to come back");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_sketch_drawn_on_the_pictures_plane_is_drawn_over_it()
    {
        var (window, view, id) = await WithPicture(this);
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, Flow.Sketch));
        await Until(view, () => view.Store.State.Graph.Nodes.Count == 2, "the sketch");
        var sketch = view.Store.State.Graph.Nodes[^1].Id;
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch));
        await Until(view, () => view.Store.State.Sketching is not null, "sketch mode");
        // In sketch mode the picture is still drawn, under what is drawn there.
        Assert.Single(view.Model.Session.Pictures);
        Assert.NotNull(ReferenceImages.Unavailable(view.Store.State with { Selected = id }));
        window.Close();
    }

    // A 4 × 2 picture whose every pixel is its own colour, so where each lands after a turn says which turn it was.
    private static (byte, byte, byte, byte) Numbered(int x, int y) => ((byte)(10 + x), (byte)(100 + y), 7, 255);

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void A_pictures_EXIF_orientation_is_applied_so_it_is_drawn_upright(int orientation)
    {
        var png = TestPictures.Png(4, 2, Numbered, orientation: orientation);
        Assert.Equal((orientation, false), Core.Imports.PictureHeader.Details(png));
        var (rgba, width, height) = AvaloniaPictures.Decode(png, 4, 2, orientation)!.Value;
        Assert.Equal(orientation >= 5 ? (2, 4) : (4, 2), (width, height));
        // The upright picture's top-left pixel is the stored one EXIF says goes there.
        var (sx, sy) = orientation switch
        {
            2 => (3, 0), 3 => (3, 1), 4 => (0, 1), 5 => (0, 0), 6 => (0, 1), 7 => (3, 1), 8 => (3, 0), _ => (0, 0),
        };
        Assert.Equal((10 + sx, 100 + sy), (rgba[0], rgba[1]));
    }

    [AvaloniaFact]
    public async Task A_phones_portrait_JPEG_comes_in_upright_with_its_points_in_its_upright_pixels()
    {
        var (window, view) = Open();
        _files.ToImport = ("portrait.jpg", null, TestPictures.WithOrientation(TestPictures.HalvesJpeg, 6));
        await view.ImportPictureAsync();
        await Until(view, () => view.Model.Session.Pictures.Count == 1, "the picture");
        var picture = (PictureValue)view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id)!;
        Assert.Equal((20, 40), (picture.PixelWidth, picture.PixelHeight));
        var frame = Assert.Single(view.Model.Session.Pictures);
        Assert.Equal((20, 40), (frame.Width, frame.Height));
        // Its left half red, turned a quarter clockwise: red on top, blue below.
        Assert.True(frame.Rgba[0] > 200 && frame.Rgba[2] < 60, "the top is red");
        var bottom = ((39 * 20) + 10) * 4;
        Assert.True(frame.Rgba[bottom + 2] > 200 && frame.Rgba[bottom] < 60, "the bottom is blue");
        window.Close();
    }

    [AvaloniaFact]
    public void An_interlaced_PNG_is_decoded_and_an_animated_one_is_its_first_frame_and_says_so()
    {
        var interlaced = TestPictures.Png(13, 9, Numbered, interlaced: true);
        var (rgba, width, height) = AvaloniaPictures.Decode(interlaced, 13, 9)!.Value;
        Assert.Equal((13, 9), (width, height));
        Assert.Equal((10 + 12, 100 + 8), (rgba[((8 * 13) + 12) * 4], rgba[(((8 * 13) + 12) * 4) + 1]));

        var animated = TestPictures.Png(4, 2, Numbered, animated: true);
        Assert.Equal((1, true), Core.Imports.PictureHeader.Details(animated));
        var first = AvaloniaPictures.Decode(animated, 4, 2)!.Value;
        Assert.Equal((4, 2), (first.Width, first.Height));
        Assert.Equal((10, 100), (first.Rgba[0], first.Rgba[1]));
    }

    [AvaloniaFact]
    public async Task An_animated_picture_brought_in_says_only_its_first_frame_is_drawn()
    {
        var (window, view) = Open();
        _files.ToImport = ("spin.png", null, TestPictures.Png(4, 2, Numbered, animated: true));
        await view.ImportPictureAsync();
        await Until(view, () => view.Model.Session.Pictures.Count == 1, "the picture");
        Assert.Contains(view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id)!.Warnings, w => w.Code == "swarf.image-animated");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_picture_that_cant_be_decoded_is_said_never_quietly_missing()
    {
        var (window, view) = Open();
        // A PNG's header and nothing after it: its size is read, but it can't be decoded.
        var header = TestPictures.Png(4, 4)[..33];
        _files.ToImport = ("broken.png", null, header);
        await view.ImportPictureAsync();
        await Until(view, () => view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("swarf.image-not-decoded", StringComparison.Ordinal) == true),
                    "the status line to say so");
        Assert.Empty(view.Model.Session.Pictures);
        window.Close();
    }
}
