using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Collapsing and expanding rows in the sheet panel (C8, folding), through the app's controls.</summary>
public sealed class FoldingUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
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

    private static bool Has(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task An_opened_sheet_is_collapsed_and_an_arrow_expands_a_row()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        await Settle(view);

        // inputs and derived are objects: collapsed, their properties hidden.
        Assert.True(Has(view, "Row1"));
        Assert.False(Has(view, "Row1.properties.1"));
        Assert.False(Has(view, "Fold3")); // the plate has no blocks: no arrow
        var sheet = view.Store.State.Sheet;

        Click(Find<Button>(view, "Fold1"));
        await Settle(view);
        Assert.True(Has(view, "Row1.properties.1"));
        Assert.False(Has(view, "Row2.properties.1")); // only the one row

        Click(Find<Button>(view, "Fold1"));
        await Settle(view);
        Assert.False(Has(view, "Row1.properties.1"));
        Assert.Same(sheet, view.Store.State.Sheet); // folding isn't an edit
        Assert.False(view.Store.State.CanUndo);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Right_expands_the_selected_row_and_Left_collapses_it()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        view.Store.Dispatch(s => Commands.Select(s, s.Sheet.Rows[0].Id));
        await Settle(view);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await Settle(view);
        Assert.True(Has(view, "Row1.properties.1"));

        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Settle(view);
        Assert.Equal(view.Store.State.Sheet.Rows[0].Block("properties")!.Rows[0].Id, view.Store.State.Selected);

        // Left from a row inside goes up to its object; Left again collapses it.
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        await Settle(view);
        Assert.Equal(view.Store.State.Sheet.Rows[0].Id, view.Store.State.Selected);
        Assert.False(Has(view, "Row1.properties.1"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_collapsed_row_marks_a_failure_inside_it()
    {
        var (window, view) = Open();
        // An object holding a cut with no tool, which fails.
        view.Store.Dispatch(s => Commands.AddRow(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddRow(s, view.Store.Registry, Flow.Object));
        var owner = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddInto(s, view.Store.Registry, "op.cut", owner, "properties"));
        await Settle(view);
        Assert.False(Has(view, "FailedInside2")); // expanded: the failure shows on its own row

        view.Store.Dispatch(Commands.CollapseAll);
        await Settle(view);
        Assert.False(Has(view, "Row2.properties.1"));
        Assert.True(Has(view, "FailedInside2"));
        Assert.Contains("1 row inside failed", ToolTip.GetTip(Find<Control>(view, "FailedInside2"))?.ToString());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Selecting_a_hidden_row_expands_what_holds_it()
    {
        var (window, view) = Open();
        await view.OpenExampleAsync(Examples.Spacer(), "Spacer example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, s.Sheet.Rows[1].Block("properties")!.Rows[0].Id)); // as a pick or Claude would
        await Settle(view);
        Assert.True(Has(view, "Row2.properties.1"));
        Assert.False(Has(view, "Row1.properties.1"));
        window.Close();
    }
}
