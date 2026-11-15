using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

/// <summary>
/// Roadmap step 5's test app: a part made by a Swarf sheet, evaluated by the core, meshed into a scene and shown in
/// the viewer, with what is under the cursor and the selection in a status line below (not over the viewer: in the
/// browser the viewer's canvas covers anything drawn on it, C17). Step 6's app shell replaces it.
/// </summary>
public sealed class ViewerDemo : UserControl
{
    private const string Hint = "Drag: orbit about the point under the cursor · right or middle drag: pan · wheel: zoom to the cursor · " +
                                "click: select (Shift adds) · the cube turns the view";

    private readonly TextBlock _status = new() { Margin = new(12, 6), FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private string _model = "Making the part…";

    public ViewerDemo()
    {
        Session = ViewerControls.NewSession();
        var viewer = ViewerControls.Create(Session);
        viewer.HorizontalAlignment = HorizontalAlignment.Stretch;
        viewer.VerticalAlignment = VerticalAlignment.Stretch;
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(_status, 1);
        grid.Children.Add(viewer);
        grid.Children.Add(_status);
        Content = grid;

        Session.HoverChanged += _ => ShowStatus();
        Session.Picked += Select;
        Session.Failed += _ => ShowStatus();
        ShowStatus();
        Ready = Load();
    }

    public ViewerSession Session { get; }

    /// <summary>Finishes when the part is in the scene (or has failed, which the status line says).</summary>
    public Task Ready { get; }

    /// <summary>A bracket: a plate with rounded corners, a boss with a bore, a slot, and the boss's top edges rounded.</summary>
    public static Sheet DemoSheet()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string c) => new(new ChoiceValue(c));
        static Row Row(string operation, params (string, Argument)[] arguments) => Core.Sheets.Row.Create(operation, 1, arguments);
        static Call Edges(params (string, Argument)[] arguments) => new("select.edges", 1, Core.Sheets.Row.Args([("shape", Above.Instance), .. arguments]));
        var up = Above.Instance;

        var plate = Row("part.box", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8))).WithName("plate");
        var corners = Row("op.fillet", ("shape", up), ("edges", Edges(("parallel", Choice("Z")))), ("radius", Mm(6)));
        var boss = Row("part.cylinder", ("radius", Mm(13)), ("height", Mm(14))).WithName("boss");
        var raised = Row("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, 0, 7))));
        var body = Row("op.union", ("shape", new RowReference(corners.Id)), ("tool", new RowReference(raised.Id)));
        var bore = Row("part.cylinder", ("radius", Mm(7)), ("height", Mm(60))).WithName("bore");
        var bored = Row("op.cut", ("shape", new RowReference(body.Id)), ("tool", new RowReference(bore.Id)));
        var rounded = Row("op.fillet", ("shape", up), ("edges", Edges(("group", Choice("Z")), ("pick", Choice("last")))), ("radius", Mm(1.5)));
        var slot = Row("part.box", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20))).WithName("slot");
        var placed = Row("op.move", ("shape", up), ("offset", new Literal(new VectorValue(0, -18, 0))));
        var bracket = Row("op.cut", ("shape", new RowReference(rounded.Id)), ("tool", new RowReference(placed.Id))).WithName("bracket");
        return Sheet.Of(plate, corners, boss, raised, body, bore, bored, rounded, slot, placed, bracket);
    }

    private async Task Load()
    {
        try
        {
            var sheet = DemoSheet();
            var last = sheet.Rows[^1];
            var values = await new Evaluator().Evaluate(sheet, CancellationToken.None);
            if (values[last.Id] is not PartValue part)
            {
                // Loud: say which row failed and why, rather than show nothing.
                var failed = sheet.Rows.Select(r => (Row: r, Value: values[r.Id])).First(x => x.Value is ErrorValue);
                _model = $"The demo sheet failed at row {sheet.IndexOf(failed.Row.Id) + 1}: {failed.Value.Summary}";
            }
            else
            {
                // Meshing and the triangle tree off the UI thread (C18).
                var item = await Task.Run(() => SceneItem.FromShape(last.Id.Value, part.Part));
                Session.Scene = new SceneModel([item]);
                _model = $"{last.Name}: {item.FaceCount} faces, {item.EdgeCount} edges, {item.VertexCount} vertices, " +
                         $"{item.TriangleCount:N0} triangles";
            }
        }
        catch (Exception e)
        {
            _model = $"The demo failed: {e.Message}";
        }

        // Also to the console, so a headless browser run (tools/browser-screenshots.mjs) knows when the part is shown.
        Console.WriteLine("Swarf demo: " + _model);
        Dispatcher.UIThread.Post(ShowStatus);
    }

    private void Select(PickResult pick, Modifiers modifiers)
    {
        var selection = new HashSet<ElementRef>(modifiers.HasFlag(Modifiers.Shift) ? Session.Highlighted : []);
        if (pick.Top is { } top && !selection.Remove(top.Element))
        {
            selection.Add(top.Element);
        }

        Session.Highlighted = selection;
        ShowStatus();
    }

    private void ShowStatus()
    {
        if (Session.Failure is { } failure)
        {
            _status.Text = failure;
            return;
        }

        var hover = Session.Hover.Top is { } h ? $"under the cursor: {Describe(h.Element)} ({Session.Hover.Stack.Count} along the line of sight)" : "";
        var selected = Session.Highlighted.Count switch
        {
            0 => "",
            1 => $"selected: {Describe(Session.Highlighted.First())}",
            var n => $"selected: {n} elements",
        };
        _status.Text = string.Join(" · ", new[] { _model, hover, selected }.Where(s => s.Length > 0)) + "\n" + Hint;
    }

    private static string Describe(ElementRef e) => $"{e.Kind.ToString().ToLowerInvariant()} {e.Index}";
}
