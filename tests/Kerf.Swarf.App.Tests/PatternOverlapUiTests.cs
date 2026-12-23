using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A pattern's copies that overlap warn, and the warning's one-click answer (the owner's ruling, 24 November 2026):
/// They're meant to overlap, under the warning in the inspector, switches on Meant to overlap, which quiets it and is
/// saved in the file. Headless.
/// </summary>
public sealed class PatternOverlapUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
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

    private static T? Maybe<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    [AvaloniaFact]
    public async Task The_warnings_button_switches_on_Meant_to_overlap_which_quiets_it_and_is_saved()
    {
        var (window, view) = Open();
        try
        {
            // A new Box (10 mm) and a new Pattern in a line of it, joined to it, its Count 4 and Spacing 5 mm.
            var registry = view.Store.Registry;
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.pattern-line"));
            var row = view.Store.State.Selected!.Value;
            view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, row, "count", new Literal(new NumberValue(4, Dimension.None))), row, "spacing",
                                                          new Literal(new NumberValue(5, Dimension.Length))));
            await Settle(view);
            var warned = Assert.Single(view.Store.State.ResultOf(row)!.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
            Assert.Contains("by 5 mm along the Direction", warned.Message, StringComparison.Ordinal);
            Assert.StartsWith("The least Spacing that stands them apart is 10 mm.", warned.Try);

            var meant = Maybe<Button>(view, "WarningMeantToOverlap") ?? throw new Xunit.Sdk.XunitException("No button under the warning.");
            Assert.Equal("They're meant to overlap", meant.Content);
            meant.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Settle(view);

            Assert.Equal(new Literal(new BooleanValue(true)), view.Store.State.Graph[row].Arguments[BuiltIn.MeantToOverlapName]);
            Assert.DoesNotContain(view.Store.State.ResultOf(row)!.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
            Assert.Null(Maybe<Button>(view, "WarningMeantToOverlap"));
            // Still one solid, 25 mm long: the switch says nothing of it, and changes nothing else.
            Assert.Equal(2500, Assert.IsType<PartValue>(view.Store.State.ResultOf(row)).Part.Volume, 6);

            // Saved and opened again, it is still on, and still quiet.
            var reopened = GraphFile.Read(GraphFile.Write(view.Store.State.Graph, registry), registry);
            Assert.Equal(new Literal(new BooleanValue(true)), reopened[row].Arguments[BuiltIn.MeantToOverlapName]);
            var results = await new Core.Evaluation.Evaluator().Evaluate(reopened, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(results[row].Warnings, w => w.Code == BuiltIn.CopiesOverlap);

            // Undo takes it back, and the warning with it.
            view.Store.Dispatch(Commands.Undo);
            await Settle(view);
            Assert.Contains(view.Store.State.ResultOf(row)!.Warnings, w => w.Code == BuiltIn.CopiesOverlap);
        }
        finally
        {
            window.Close();
        }
    }
}
