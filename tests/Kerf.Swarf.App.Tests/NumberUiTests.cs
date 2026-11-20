using Kerf.Modeling;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Numbers and vectors in the inspector, headless (D8, D9 of docs/format-4.md): a number box reads a unit and a decimal
/// comma; a vector's three boxes are expression boxes that say what they refuse; the document's unit is what a bare
/// number typed becomes, and what the status line says.
/// </summary>
public sealed class NumberUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    private static string Written(MainView view, NodeId node, string parameter) =>
        Expressions.Write(view.Store.State.Graph, node, view.Store.State.Graph[node].Arguments[parameter]);

    [AvaloniaFact]
    public async Task A_number_box_reads_a_unit_and_a_decimal_comma_and_refuses_what_could_be_either()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Selected!.Value;

        Type(window, Find<TextBox>(view, "Edit.length"), "2,5");
        await Settle(view);
        Assert.Equal("2.5 mm", Written(view, box, "length")); // shown with a point, always
        Assert.Equal("2.5", Find<TextBox>(view, "Edit.length").Text);

        Type(window, Find<TextBox>(view, "Edit.width"), "1,5 in");
        await Settle(view);
        Assert.Equal("1.5 in", Written(view, box, "width"));
        Assert.Equal("1.5 in", Find<TextBox>(view, "Edit.width").Text); // another unit than the document's is shown in the box

        var before = view.Store.State.Graph;
        Type(window, Find<TextBox>(view, "Edit.height"), "1,234");
        await Settle(view);
        Assert.Same(before, view.Store.State.Graph);
        Assert.Contains("could be 1.234 (a decimal comma) or 1234 (a thousands separator)", Find<TextBlock>(view, "Problem.height").Text);
    }

    [AvaloniaFact]
    public async Task A_vectors_three_boxes_take_expressions_and_say_what_they_refuse()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "wall"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.move"));
        await Settle(view);
        var move = view.Store.State.Selected!.Value;
        // A new Move's By is a vector written in, three numbers: never a vector literal.
        Assert.True(Literals.IsVector(view.Store.State.Graph[move].Arguments["by"]));
        Assert.Equal("(10 mm, 0 mm, 0 mm)", Written(view, move, "by"));
        Assert.Equal("A value", Find<ComboBox>(view, "Source.by").SelectedItem?.ToString());
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Unknown selector", StringComparison.Ordinal) == true);

        Type(window, Find<TextBox>(view, "Edit.by.x"), "wall * 2");
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.by.y"), "2,5");
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.by.z"), "1 in");
        await Settle(view);
        Assert.Equal("(wall × 2, 2.5 mm, 1 in)", Written(view, move, "by"));
        var moved = Assert.IsType<PartValue>(view.Store.State.ResultOf(move)).Part;
        Assert.Equal(20 - 5, moved.Bounds().Min.X, 6); // wall is 10 mm; the box is 10 mm, centred

        // What a box can't read is said, naming the box, and the vector stays as it was.
        var before = view.Store.State.Graph;
        Type(window, Find<TextBox>(view, "Edit.by.z"), "deep");
        await Settle(view);
        Assert.Same(before, view.Store.State.Graph);
        Assert.Contains("z: \"deep\" can't be read: There's no node called deep", Find<TextBlock>(view, "Problem.by").Text);
    }

    [AvaloniaFact]
    public async Task In_an_inch_document_a_bare_number_is_inches_and_the_status_line_says_so()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        Assert.EndsWith("lengths in mm", Find<TextBlock>(view, "ViewStatus").Text);
        var box = view.Store.State.Selected!.Value;
        var volume = Assert.IsType<PartValue>(view.Store.State.ResultOf(box)).Part.Volume;

        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await Settle(view);
        Assert.EndsWith("lengths in in", Find<TextBlock>(view, "ViewStatus").Text);
        Assert.Equal(volume, Assert.IsType<PartValue>(view.Store.State.ResultOf(box)).Part.Volume); // the model is the same
        Assert.Equal("10 mm", Find<TextBox>(view, "Edit.length").Text); // typed in mm, shown so

        Type(window, Find<TextBox>(view, "Edit.length"), "2");
        await Settle(view);
        Assert.Equal("2 in", Written(view, box, "length"));
        Assert.Equal(50.8 * 10 * 10, Assert.IsType<PartValue>(view.Store.State.ResultOf(box)).Part.Volume, 6);
    }
}
