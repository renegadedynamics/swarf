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
        // Nothing before it gives a vector, and there is no "node above" to offer (D1 of docs/format-4.md): a value is all
        // it can be, so the inspector has no list to choose from.
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<ComboBox>(), c => c.Name == "Source.by");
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

    private static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    // Leaves a box without typing: what losing the focus or pressing Enter on a box as shown does.
    private static void Leave(Window window, TextBox box)
    {
        box.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    [AvaloniaFact]
    public async Task An_angle_typed_into_a_length_is_refused_and_one_already_there_is_shown_in_full()
    {
        // Review of #158, item 1: in an inch document 30° in a Box's length was stored as 30 in.
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Selected!.Value;
        foreach (var angle in new[] { "30°", "45 deg" })
        {
            var before = view.Store.State.Graph;
            Type(window, Find<TextBox>(view, "Edit.length"), angle);
            await Settle(view);
            Assert.Same(before, view.Store.State.Graph);
            Assert.Contains("is an angle, and a length is wanted here.", Find<TextBlock>(view, "Problem.length").Text);
        }

        // An angle already there (a call's input whose kind changed, a file made by hand) is shown as it is, never with a
        // length's unit beside it; leaving its box changes nothing.
        // Put in whole, not as an edit: no edit may leave a length holding an angle, as the file would be refused.
        view.Store.Dispatch(s => s with { Graph = s.Graph.Replace(s.Graph[box].WithArgument("length", Literal.Number(30, NumberUnit.Degree))) });
        await Settle(view);
        Assert.Equal("30°", Find<TextBox>(view, "Edit.length").Text);
        var kept = view.Store.State.Graph;
        Leave(window, Find<TextBox>(view, "Edit.length"));
        await Settle(view);
        Assert.Same(kept, view.Store.State.Graph);
    }

    public static TheoryData<int> Sixty_fourths => [.. Enumerable.Range(1, 64)];

    [AvaloniaTheory]
    [MemberData(nameof(Sixty_fourths))]
    public async Task An_inch_fraction_is_shown_in_full_and_reads_back_as_itself(int sixtyFourths)
    {
        // Review of #158, item 4: 0.015625 in was shown as 0.0156, and committing it unchanged stored 0.0156.
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Selected!.Value;
        var fraction = sixtyFourths / 64.0;
        view.Store.Dispatch(s => Commands.SetArgument(s, box, "length", Literal.Number(fraction, NumberUnit.Inch)));
        await Settle(view);
        Assert.Equal(Expressions.Exact(fraction), Find<TextBox>(view, "Edit.length").Text);
        Assert.Equal(fraction, double.Parse(Find<TextBox>(view, "Edit.length").Text!, System.Globalization.CultureInfo.InvariantCulture));
        var kept = view.Store.State.Graph;
        Leave(window, Find<TextBox>(view, "Edit.length"));
        await Settle(view);
        Assert.Same(kept, view.Store.State.Graph);
    }

    [AvaloniaFact]
    public async Task An_edit_is_compared_as_a_value_never_as_text()
    {
        // Review of #158, item 4: with 0.03125 in stored, typing 0.0313 was ignored, as it read the same rounded.
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, box, "length", Literal.Number(0.03125, NumberUnit.Inch)));
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.length"), "0.0313");
        await Settle(view);
        Assert.Equal(Literal.Number(0.0313, NumberUnit.Inch), view.Store.State.Graph[box].Arguments["length"]);

        // The graph's parameters and a vector's boxes too.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        var number = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(s, number, "gap"));
        view.Store.Dispatch(s => Commands.SetArgument(s, number, "value", Literal.Number(0.015625, NumberUnit.Inch)));
        view.Store.Dispatch(s => Commands.SetParameter(s, number, true));
        await Settle(view);
        Assert.Equal("0.015625", Find<TextBox>(view, "Parameter.gap").Text);
        var kept = view.Store.State.Graph;
        Leave(window, Find<TextBox>(view, "Parameter.gap"));
        await Settle(view);
        Assert.Same(kept, view.Store.State.Graph);
        Type(window, Find<TextBox>(view, "Parameter.gap"), "0.0156");
        await Settle(view);
        Assert.Equal(Literal.Number(0.0156, NumberUnit.Inch), view.Store.State.Graph[number].Arguments["value"]);

        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.move"));
        var move = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, move, "by", Literals.Vector(Literal.Number(0.03125, NumberUnit.Inch), new Literal(new NumberValue(0, Dimension.Length)), new Literal(new NumberValue(0, Dimension.Length)))));
        await Settle(view);
        Assert.Equal("0.03125 in", Find<TextBox>(view, "Edit.by.x").Text);
        kept = view.Store.State.Graph;
        Leave(window, Find<TextBox>(view, "Edit.by.x"));
        await Settle(view);
        Assert.Same(kept, view.Store.State.Graph);
        Type(window, Find<TextBox>(view, "Edit.by.x"), "0.0313 in");
        await Settle(view);
        Assert.Equal("(0.0313 in, 0 mm, 0 mm)", Written(view, move, "by"));
    }

    [AvaloniaFact]
    public async Task A_Number_says_its_kind_beside_its_box_and_a_bare_number_is_of_it()
    {
        // Review of #158, item 11: what a bare number meant in a Number depended on its value; now it says its kind.
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        await Settle(view);
        var number = view.Store.State.Selected!.Value;
        Assert.Equal("Length", (Find<ComboBox>(view, "Edit.kind").SelectedItem as ChoiceOption)?.Name);
        Find<ComboBox>(view, "Edit.kind").SelectedItem = BuiltIn.NumberKinds.Single(o => o.Key == "angle");
        await Settle(view);
        Assert.IsType<ErrorValue>(view.Store.State.ResultOf(number)); // 10 mm in a Number that holds an angle: its error
        Type(window, Find<TextBox>(view, "Edit.value"), "45");
        await Settle(view);
        Assert.Equal("45°", Written(view, number, "value"));
        Assert.Equal(new NumberValue(45, Dimension.Angle), view.Store.State.ResultOf(number));
    }

    [AvaloniaFact]
    public async Task A_sketch_points_box_takes_a_length_and_nothing_else()
    {
        // Review of #158, item 8: 30° in a point's x was stored as 30 mm.
        var (window, view) = Open();
        view.Store.Dispatch(s => Drawings.Rectangle(Commands.AddNode(s, view.Store.Registry, Flow.Sketch)));
        await Settle(view);
        var sketch = view.Store.State.Graph.Nodes[0];
        var line = Core.Sketching.SketchNodes.NodesOf(sketch).First(n => n.Operation == "geometry.line");
        view.Store.Dispatch(s => Commands.Select(s, line.Id));
        await Settle(view);
        var before = view.Store.State.Graph;
        Type(window, Find<TextBox>(view, "Edit.start.x"), "30°");
        await Settle(view);
        Assert.Same(before, view.Store.State.Graph);
        Assert.Contains("x: \"30°\" can't be read: 30° is an angle, and a length is wanted here.", Find<TextBlock>(view, "Problem.start").Text);
        Type(window, Find<TextBox>(view, "Edit.start.x"), "0,5 in");
        await Settle(view);
        Assert.Equal(new VectorValue(12.7, 0, 0), (view.Store.State.Graph[line.Id].Arguments["start"] as Literal)?.Value);
    }

    [AvaloniaFact]
    public async Task A_functions_vector_default_reads_a_list_and_a_kind_change_drops_a_default_that_no_longer_fits()
    {
        // Review of #158, items 12 and 13.
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.NewFunction(s, "Peg"));
        await Settle(view);
        var id = view.Store.State.Editing!;
        Click(Find<Button>(view, "AddInput"));
        await Settle(view);
        Type(window, Find<TextBox>(view, "InputDefault2"), "25.4 mm");
        await Settle(view);
        Assert.Equal(new Literal(new NumberValue(25.4, Dimension.Length)), view.Store.State.Graph.Function(id)!.Inputs[1].Default);

        // A length's default doesn't fit a plain number: removed, and said; changed back, nothing is read anew as inches.
        Find<ComboBox>(view, "InputKind2").SelectedIndex = 4; // number
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Function(id)!.Inputs[1].Default);
        Assert.Contains("input1's default, 25.4 mm, doesn't fit a number input, so it was removed", Find<TextBlock>(view, "InputNote").Text);
        Find<ComboBox>(view, "InputKind2").SelectedIndex = 2; // length
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Function(id)!.Inputs[1].Default);

        // A vector's default, split where the expression reader finds the list's commas.
        Find<ComboBox>(view, "InputKind2").SelectedIndex = 6; // vector
        await Settle(view);
        Type(window, Find<TextBox>(view, "InputDefault2"), "(min(1 mm, 2 mm), 0 mm, 5 mm)");
        await Settle(view);
        Assert.Equal(new VectorValue(1, 0, 5), view.Store.State.Graph.Function(id)!.Inputs[1].DefaultValue);
    }
}
