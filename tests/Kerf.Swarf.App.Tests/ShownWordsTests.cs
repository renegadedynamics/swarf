using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>What carries a length in a message (<see cref="InWords"/>) is never seen: sketch mode's words are said in the
/// document's unit where they are shown, and anything missed reads in millimetres, with its unit
/// (<see cref="ShownWords"/>).</summary>
public sealed class ShownWordsTests
{
    private const string Box =
        "line bottom (0, 0) (40, 0)\nline right (40, 0) (40, 20)\nline top (40, 20) (0, 20)\nline left (0, 20) (0, 0)\n" +
        "coincident bottom.end right.start\ncoincident right.end top.start\ncoincident top.end left.start\ncoincident left.end bottom.start\n" +
        "horizontal bottom\nhorizontal top\nvertical right\nvertical left\ncoincident bottom.start origin\nlength bottom = 40 mm\nlength right = 20 mm";

    [AvaloniaTheory]
    [InlineData("mm", " mm")]
    [InlineData("in", " in")]
    public async Task AnOffsetTooFarInIsRefusedInTheDocumentsUnit(string key, string unit)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var node = SketchNodes.Create(Box);
            var graph = Graph.Of(node);
            view.Store.Dispatch(_ => Commands.Opened(graph with { Settings = graph.Settings with { Length = NumberUnit.Find(key)! } }, "s.swarf"));
            view.Store.Dispatch(s => SketchCommands.Enter(s, node.Id));
            await FocusKeysUiTests.Settle(window, view);
            view.Store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["bottom", "right", "top", "left"]), SketchTool.Offset));
            view.Store.Dispatch(s => SketchCommands.OffsetDistance(s, 12));
            view.Store.Dispatch(s => SketchCommands.Click(s, new Point2D(20, 10), tolerance: 1, snapping: true, adding: false));
            await FocusKeysUiTests.Settle(window, view);

            var given = view.Store.State.Sketching!.Said!;
            Assert.True(given.Problem);
            var said = InWords.In(given.Text.ToString(), NumberUnit.Find(key)!);
            Assert.Contains(unit, said, StringComparison.Ordinal);
            Assert.Contains(said, window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Equal(said, window.GetVisualDescendants().OfType<Announcer>().First().Said);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Where words were never said in the document's unit, each kind of place shows them in millimetres, with the
    /// unit; and tells a test of them, which fails every test but this.</summary>
    [AvaloniaFact]
    public void WhatIsMissedReadsInMillimetresWhereverItIsShown()
    {
        var missed = $"It is {InWords.Figure(25.4, "25.4")} mm at {InWords.Figure(5, "5")} mm.";
        const string plain = "It is 25.4 mm at 5 mm.";
        var (told, was) = (new List<string>(), InWords.Left);
        InWords.Left = told.Add;
        try
        {
            var text = new TextBlock { Text = missed };
            var run = new Run(missed);
            var box = new TextBox { Text = missed, PlaceholderText = missed };
            var button = new Button { Content = missed };
            var item = new MenuItem { Header = missed };
            var expander = new Expander { Header = missed };
            var window = new Window { Title = missed };
            ToolTip.SetTip(button, missed);
            AutomationProperties.SetName(button, missed);
            AutomationProperties.SetHelpText(button, missed);
            var announcer = new Announcer();
            announcer.Say(missed);
            Assert.Equal([plain, plain, plain, plain, plain, plain, plain, plain, plain, plain, plain, plain],
                [text.Text, run.Text, box.Text, box.PlaceholderText, button.Content, item.Header, expander.Header, window.Title, ToolTip.GetTip(button),
                 AutomationProperties.GetName(button), AutomationProperties.GetHelpText(button), announcer.Said]);
            Assert.Equal(12, told.Count(t => t == missed));

            // What the view draws: a label is the same picture as the plain words'.
            Assert.Equal(Viewer.Drawing.AvaloniaLabels.Draw([plain], 300, 30).Rgba, Viewer.Drawing.AvaloniaLabels.Draw([missed], 300, 30).Rgba);
        }
        finally
        {
            InWords.Left = was;
        }

        Assert.Throws<InvalidOperationException>(() => new TextBlock { Text = missed });
    }

    private sealed record Item(string Name)
    {
        public override string ToString() => Name;
    }

    // Writes its text back whenever it is changed, as a control that keeps its own does.
    private sealed class Insists : TextBox
    {
        private readonly string _own;

        public Insists(string own) => Text = _own = own;

        protected override Type StyleKeyOverride => typeof(TextBox);

        protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == TextProperty && _own is not null && Text != _own)
            {
                SetCurrentValue(TextProperty, _own);
            }
        }
    }

    /// <summary>A control that writes its words back as they were ends, with its choice as it was made: a drop-down list, of
    /// words or of things that say them, that can be typed in or not. (It overflowed the stack: the review of 23 December 2026.)</summary>
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ADropDownListOfWordsThatWereMissedShowsThemPlain(bool things, bool typed)
    {
        var missed = $"It is {InWords.Figure(25.4, "25.4")} mm.";
        var was = InWords.Left;
        InWords.Left = null;
        object[] items = things ? [new Item(missed), new Item("b")] : [missed, "b"];
        var list = new ComboBox { ItemsSource = items, IsEditable = typed, SelectedIndex = 0 };
        var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { list, new Insists(missed) } } };
        try
        {
            window.Show();
            foreach (var chosen in new[] { 0, 1, 0 })
            {
                list.SelectedIndex = chosen;
                await Task.Yield();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var shown = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible)
                    .Select(c => c switch { TextBlock t => t.Text, TextBox { TemplatedParent: ComboBox } t => t.Text, _ => null }).OfType<string>().ToList();
                Assert.DoesNotContain(shown, s => s.Any(c => c is >= '\uFDD0' and <= '\uFDEF'));
                if (!typed) // what is in the box is looked for in the list, so words put plain there may choose none
                {
                    Assert.Equal(chosen, list.SelectedIndex);
                    Assert.Contains(chosen == 0 ? "It is 25.4 mm." : "b", shown);
                }
            }
        }
        finally
        {
            window.Close();
            InWords.Left = was;
        }
    }

    /// <summary>A fault's entry in the log is its exception's own text, which may be a message as it was made.</summary>
    [Fact]
    public void AFaultsEntryReadsInMillimetres()
    {
        var was = InWords.Left;
        InWords.Left = null;
        try
        {
            var entry = FaultWords.Entry(new SwarfFault(new ArgumentException($"A rail isn't {InWords.Figure(5, "5")} mm."), FaultDuring.Command, DateTimeOffset.UtcNow));
            Assert.Contains("A rail isn't 5 mm.", entry, StringComparison.Ordinal);
        }
        finally
        {
            InWords.Left = was;
        }
    }
}
