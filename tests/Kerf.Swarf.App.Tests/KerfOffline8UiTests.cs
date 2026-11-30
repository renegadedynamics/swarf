using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Kerf 0.10.0-offline.8's new refusal as the app shows it, on Avalonia's headless platform (no window opens): a taper
/// refused at a sharp corner beside a curve (<c>modeling.taper-corner-unmet</c>) is one error in the list of problems, in
/// Swarf's words, with how far along the sides part and Kerf's words, which name the corner, kept as its detail.
/// </summary>
public sealed class KerfOffline8UiTests
{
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

    [AvaloniaFact]
    public async Task A_taper_refused_at_a_corner_is_one_error_in_Swarfs_words_with_Kerfs_as_its_detail()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var four = Node.Create("sketch.text", Core.Operations.Registry.Default.Find("sketch.text")!.Version, ("text", new Literal(new TextValue("4"))), ("size", new Literal(new NumberValue(10, Dimension.Length)))).WithName("four");
            var extrude = Node.Create("op.extrude", Core.Operations.Registry.Default.Find("op.extrude")!.Version, ("profile", new NodeReference(four.Id)),
                ("distance", new Literal(new NumberValue(1, Dimension.Length))), ("taper", new Literal(new NumberValue(1, Dimension.Angle))),
                ("result", new Literal(new ChoiceValue("new")))).WithName("tapered");
            view.Store.Dispatch(_ => Commands.Opened(Graph.Of(four, extrude), "four.swarf"));
            await Settle(view);

            var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(extrude.Id));
            Assert.Equal("swarf.taper-corner-unmet", error.Code);
            // 0.0585741, said cut down.
            Assert.Contains("the two sides part 0.0585 mm along", error.Message, StringComparison.Ordinal);
            Assert.Contains("at the corner at (", error.Detail ?? "", StringComparison.Ordinal);

            view.Model.Problems.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            var problem = Assert.Single(view.Model.Problems.Current.Items);
            Assert.Equal("swarf.taper-corner-unmet", problem.Code);
            Assert.StartsWith("A taper of 1° over a Distance of 1 mm can't be made: at a sharp corner of the profile where a curve meets another side", problem.Message, StringComparison.Ordinal);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var count = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ProblemsCountText");
            Assert.Equal("1 error", count.Text);
        }
        finally
        {
            window.Close();
        }
    }
}
