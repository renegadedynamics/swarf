using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A warning as serious as an error (a check after the node built that met a bug in Kerf; the owner's ruling of 1 December
/// 2026) is shown in the error's colour in the app: the graph's row, the problems list and the inspector, the node's
/// result kept. Through the app's controls, on Avalonia's headless platform (no window opens); the fault planted where Swarf
/// reads Kerf's result (KerfSeam.Faults).
/// </summary>
public sealed class GraveWarningUiTests
{
    private static Node Op(string id, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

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
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    // A colour as its text, whether the resource is a colour or a brush of one.
    private static string? Hex(object? colour) => colour switch
    {
        Color c => c.ToString(),
        ISolidColorBrush b => b.Color.ToString(),
        _ => null,
    };

    // Whether a text is in the theme's error colour, not its warning colour.
    private static void InErrorColour(TextBlock text)
    {
        var variant = text.ActualThemeVariant;
        var (error, warning) = (Tokens.ColourOf(Tokens.Error, variant).ToString(), Tokens.ColourOf(Tokens.Warning, variant).ToString());
        Assert.NotEqual(error, warning);
        Assert.Equal(error, Hex(text.Foreground));
    }

    [AvaloniaFact]
    public async Task A_grave_warning_is_shown_in_the_errors_colour_in_the_row_the_list_and_the_inspector()
    {
        var cube = Op("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)), ("align", new Literal(new ChoiceValue("centre"))));
        var row = Op("op.pattern-line", ("shape", new NodeReference(cube.Id)), ("count", new Literal(new NumberValue(4, Dimension.None))), ("spacing", Mm(5)),
                     ("spacing-is", new Literal(new ChoiceValue("between"))), ("result", new Literal(new ChoiceValue("new"))));
        using (KerfSeam.Faults((site, n) => site == "boolean" && n == 1
                   ? [Diagnostic.Error(new DiagnosticCode("boolean.failed"), "The Boolean failed."), Kerf.Swarf.Core.KerfMarks.DiagnosticOf(new NullReferenceException("planted in a test"))]
                   : null))
        {
            var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
            var window = new Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            await view.OpenExampleAsync(Graph.Of(cube, row), "Example");
            await Settle(view);
            Assert.IsType<PartValue>(view.Store.State.ResultOf(row.Id)); // kept

            // The graph's row: the grave mark, in the error's colour.
            var marked = Find<DockPanel>(window, "WarnedGravely");
            InErrorColour(marked.Children.OfType<TextBlock>().Single());

            // The inspector, with the node chosen.
            view.Store.Dispatch(s => Commands.Select(s, row.Id));
            await Settle(view);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var said = Find<SelectableTextBlock>(window, "Result.graveWarning");
            Assert.StartsWith("This pattern's copies overlap each other: their joined volume is less than theirs together.", said.Text, StringComparison.Ordinal);
            InErrorColour(said);

            // The problems list counts it as serious.
            Assert.Equal("1 warning as serious as an error", Problems.Of(view.Store.State).Counted);
            window.Close();
        }
    }
}
