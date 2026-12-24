using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Will it print (the roadmap's "Print checks"): under the view, as the problems list is, one place for the three
/// questions that decide whether a first print works. Does it fit the bed; are there overhangs that will droop or need
/// supports; are there walls too thin to print. Each finding is said in words and drawn on the model (overhangs in the
/// warning's colour, thin walls in another, bridges quietly, never the error's red: these are advice about printing, not
/// faults in the model), and choosing one frames it. With the figures it was checked against and where they come from,
/// which way up it prints, and what the checks don't cover. Run on demand, off the UI thread, with Cancel; an edit marks
/// the result out of date and takes its tints off the model, as they may no longer be true.
/// </summary>
public sealed class PrintPanel : UserControl
{
    private readonly AppStore _store;
    private readonly ModelView _model;
    private readonly Func<IPreferences?> _preferences;
    private readonly TextBlock _summary = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly StackPanel _body = new() { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS) };
    private readonly Button _check, _cancel;
    private CancellationTokenSource? _running;
    private string? _progress;
    private int? _chosen;

    public PrintPanel(AppStore store, ModelView model, Func<IPreferences?> preferences)
    {
        _store = store;
        _model = model;
        _preferences = preferences;
        IsVisible = false;
        Name = "PrintChecks";
        _summary.Name = "PrintChecksSummary";
        var title = Ui.Text("Print checks", Tokens.TextBody, weight: FontWeight.SemiBold);
        _check = Ui.IconButton(Icons.Search, "Check again", () => Ui.Observe(RunAsync()), "PrintCheckAgain", help: "runs the print checks on the model as it is now");
        _cancel = Ui.IconButton(Icons.X, "Cancel the print checks", () => _running?.Cancel(), "PrintCheckCancel");
        _cancel.IsVisible = false;
        var close = Ui.IconButton(Icons.X, "Close the print checks", Close, "ClosePrintChecks");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _check, _cancel, close } };
        var header = new DockPanel { Margin = new Thickness(Tokens.SpaceM, 2, Tokens.SpaceXs, 2) };
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        header.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { title, _summary } });
        var scroll = new ScrollViewer { Content = _body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(scroll);
        Content = new Border { Child = dock, Height = 240, BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        this.Pane("Print checks");

        store.Changed += (before, after) =>
        {
            // The document's unit changed: the words said again in it, whether or not they are out of date.
            if (before.Graph.Settings.Length != after.Graph.Settings.Length && (Report is not null || Said is not null))
            {
                Show();
            }

            if (Report is not { } r)
            {
                return;
            }

            // An edit, or a body hidden or shown (what is checked is what is shown), may make the findings untrue: said,
            // and taken off the model. Once out of date, a report stays so until the checks run again.
            if (!Stale && (!ReferenceEquals(r.Graph, after.Graph) || !Equals(before.View.HiddenBodies, after.View.HiddenBodies)))
            {
                Stale = true;
                Show();
            }
            else if (!ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected)
            {
                ShowTints(); // the view's items may be made again
            }
        };
    }

    /// <summary>The last report, or null before the checks have run.</summary>
    public PrintReport? Report { get; private set; }

    /// <summary>Whether <see cref="Report"/> is of the model as it was before an edit, so may no longer be true.</summary>
    public bool Stale { get; private set; }

    /// <summary>Whether the checks are running now.</summary>
    public bool Running => _running is not null;

    /// <summary>Why the last run gave no report, said: cancelled, nothing to check, the part couldn't be meshed.</summary>
    public string? Said { get => InWords.In(_said, _store.State.Graph.Settings.Length); private set => _said = value; }

    // Its words, their lengths carried (InWords).
    private string? _said;

    /// <summary>Report a problem… (MainView.ReportAProblem), offered under a fault the check met (C23).</summary>
    public Action? ReportProblem { get; set; }

    /// <summary>The check refused or met a fault, said with its code: shown in place of a report, and heard. A fault's code
    /// offers Report a problem… under it.</summary>
    internal void Failed(string said)
    {
        (Said, Report) = (said, null);
        Heard?.Invoke(Said!);
        Show();
    }

    /// <summary>Raised when a run ends with what is to be heard: "Print checks: 1 overhang and 1 thin wall".</summary>
    public event Action<string>? Heard;

    /// <summary>Opens the panel and runs the checks on the model as it is now.</summary>
    public Task OpenAndRunAsync()
    {
        IsVisible = true;
        return RunAsync();
    }

    private void Close()
    {
        _running?.Cancel();
        IsVisible = false;
        ShowTints();
    }

    /// <summary>
    /// Runs the checks on the state once its results are in, off the UI thread, with progress in the summary and Cancel
    /// beside it. The store is never held: the maker goes on editing, and the result is of the model as it was asked, said
    /// out of date once it has changed. A cancelled run says "not finished", never that nothing was found.
    /// </summary>
    public async Task RunAsync()
    {
        _running?.Cancel();
        using var cancel = new CancellationTokenSource();
        _running = cancel;
        Said = null;
        _progress = "Checking…";
        Show();
        try
        {
            await _store.Idle;
            var s = _store.State;
            var printer = Printer.Load(_preferences());
            var progress = new Progress<double>(p =>
            {
                if (ReferenceEquals(_running, cancel))
                {
                    _progress = $"Checking… {Math.Round(100 * p).ToString(CultureInfo.InvariantCulture)}%";
                    _summary.Text = _progress;
                }
            });
            var report = await Task.Run(() => PrintChecks.Run(s, printer, progress: progress, cancellationToken: cancel.Token), cancel.Token);
            if (!ReferenceEquals(_running, cancel))
            {
                return;
            }

            (Report, Stale, _chosen) = (report, !ReferenceEquals(report.Graph, _store.State.Graph), null);
            Heard?.Invoke($"Print checks: {report.In(_store.State.Graph.Settings.Length).Counted}.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            if (ReferenceEquals(_running, cancel))
            {
                Said = "The print checks were cancelled: not finished, so nothing is known of what they didn't reach.";
                Report = null;
                Heard?.Invoke(Said);
            }
        }
        catch (ShapeExportException e)
        {
            Failed($"{e.Carrying} ({e.Code})");
        }
        catch (PrintCheckException e)
        {
            Failed($"{e.Message} ({e.Code})");
        }
        finally
        {
            if (ReferenceEquals(_running, cancel))
            {
                (_running, _progress) = (null, null);
            }

            Show();
        }
    }

    // The panel's words and the model's tints, from the report as it stands.
    private void Show()
    {
        _cancel.IsVisible = Running;
        _check.IsVisible = !Running;
        _body.Children.Clear();
        var unit = _store.State.Graph.Settings.Length;
        var report = Report?.In(unit);
        _summary.Text = _progress ?? (report is null ? Said is null ? "" : "Not finished" : Stale ? $"{report.Counted}: out of date" : report.Counted);
        if (Said is { } said)
        {
            _body.Children.Add(Wrapped(said, Tokens.Warning));
            // A fault said as words carries its code: reported from here, as every fault is, never a refusal (C23).
            if (Core.Values.FaultCodes.In(said) is not null && ReportProblem is { } reportIt)
            {
                var button = Ui.Button("Report a problem…", reportIt);
                button.Name = "PrintReport";
                button.HorizontalAlignment = HorizontalAlignment.Left;
                _body.Children.Add(button);
            }
        }

        if (report is null)
        {
            if (Said is null && !Running)
            {
                _body.Children.Add(Wrapped("Whether the part fits your printer's bed, what will droop or need supports, and what is too thin to print. Check again to run them.", Tokens.Muted));
            }

            ShowTints();
            return;
        }

        if (Stale)
        {
            _body.Children.Add(Wrapped("Out of date: the model has changed since these were found, so they aren't drawn on it. Check again for the model as it is now.", Tokens.Warning).Named("PrintChecksStale"));
        }

        // What was checked, which way up, and against what: each figure with where it comes from.
        var turned = report.Orientation.Turned ? report.Orientation.Said : "as drawn, its Z up, resting on its lowest point";
        _body.Children.Add(Wrapped(InWords.In($"Checked: {Lower(report.What)}, {turned}, {PrintChecks.Mm(report.Size.X)} × {PrintChecks.Mm(report.Size.Y)} × {PrintChecks.Mm(report.Size.Z)} mm on the bed.", unit), Tokens.Text));
        _body.Children.Add(Wrapped($"Against {report.Printer.Describe(unit)}. {(report.Printer.Chosen ? "Your printer's figures, kept on this machine." : "Swarf's figures: choose your printer with Bed on the view's bar, and change the figures below.")}", Tokens.Muted));
        if (report.Taken is { } taken)
        {
            // Which node was checked, where the model's end isn't the graph's last node: said, as an export says it.
            _body.Children.Add(Wrapped($"{taken.Message} ({taken.Code})", Tokens.Muted).Named("PrintChecksTaken"));
        }

        if (report.Printer.ProblemIn(unit) is { } problem)
        {
            _body.Children.Add(Wrapped(problem, Tokens.Warning));
        }

        _body.Children.Add(WayUp());
        _body.Children.Add(Figures(report.Printer));
        _body.Children.Add(Legend());

        var list = new StackPanel { Spacing = 2, Name = "PrintFindings" }.ListOf("The print checks' findings");
        for (var i = 0; i < report.Findings.Count; i++)
        {
            list.Children.Add(Finding(report.Findings[i], i));
        }

        if (report.Findings.Count == 0)
        {
            list.Children.Add(Wrapped("Nothing to look at: it fits the bed, nothing faces down past the limit, and no wall is thinner than it.", Tokens.Text));
        }

        _body.Children.Add(list);
        foreach (var line in report.LeftOut)
        {
            _body.Children.Add(Wrapped($"Left out: {line}", Tokens.Muted));
        }

        foreach (var line in report.Unchecked)
        {
            _body.Children.Add(Wrapped(line, Tokens.Warning));
        }

        foreach (var warned in report.KerfWarned)
        {
            _body.Children.Add(Wrapped($"Kerf warned in the checks: {warned.Line}", Tokens.Warning));
        }

        _body.Children.Add(Wrapped(PrintChecks.NotCovered + " Swarf isn't a slicer: this is advice from the geometry.", Tokens.Muted));
        ShowTints();
    }

    // Which way up it prints: the way back to as drawn, and whether exports turn it.
    private Control WayUp()
    {
        var print = _store.State.Graph.Settings.Print;
        var row = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = 2 };
        var doubt = Report?.Orientation.Doubt;
        row.Children.Add(Ui.Text(print.IsAsDrawn ? "To print it on another face: pick the face, then Put on the bed."
                                 : doubt is null ? "Prints on the face chosen for the bed. To choose another: pick it, then Put on the bed."
                                 : "The face chosen for the bed is in doubt: pick the face to print on and Put on the bed again, or keep the face found now.",
                                 Tokens.TextSmall, doubt is null ? Tokens.Muted : Tokens.Warning));
        if (!print.IsAsDrawn)
        {
            if (doubt is not null)
            {
                // The selectors' remedy (D6): keep what the rule finds now as the face, where it finds one.
                var keep = Ui.Button("Keep the face found now", () => _store.Dispatch(PrintFace.Remember));
                keep.Name = "PrintRememberFace";
                row.Children.Add(keep);
            }

            var asDrawn = Ui.Button("Print as drawn", () => _store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { Face = null })));
            asDrawn.Name = "PrintAsDrawn";
            row.Children.Add(asDrawn);
            var turn = new CheckBox { Content = "Turn exports for printing", IsChecked = print.TurnExports, Name = "PrintTurnExports" };
            turn.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { TurnExports = turn.IsChecked == true }));
            row.Children.Add(turn);
        }

        return row;
    }

    // The printer's figures for the checks, each typed and kept in the preferences.
    private Control Figures(Printer printer)
    {
        var row = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = 2 };
        void Figure(string what, string label, double value, string unit, Func<PrintLimits, double, PrintLimits> set, string? help = null)
        {
            var text = Ui.Label(label);
            var box = new TextBox { Text = NumberValue.Format(value), Width = 64, Name = $"PrintFigure{char.ToUpperInvariant(what[0])}{what[1..].Replace(" ", "", StringComparison.Ordinal)}" };
            Ui.Labelled(text, box);
            if (help is not null)
            {
                ToolTip.SetTip(box, help);
            }

            Ui.OnCommit(box, () =>
            {
                var typed = (box.Text ?? "").Trim().TrimEnd('°').Replace("mm", "", StringComparison.OrdinalIgnoreCase).Trim();
                // The box is in millimetres, as its label says (a printer's figures are the machine's, not a document's), so why a
                // figure typed in it can't be taken is said in them too.
                if (!double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || PrintLimits.Problem(what, v) is { } why)
                {
                    Ui.Refuse(box, double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var given) ? InWords.Plain(PrintLimits.Problem(what, given)) : $"the {what} is a number");
                    return;
                }

                // As it was: nothing to keep or check again (a box losing its focus as the panel is built again commits).
                if (v == value)
                {
                    return;
                }

                if (_preferences() is { } prefs)
                {
                    (printer with { Limits = set(printer.Limits, v) }).SaveLimits(prefs);
                }

                Ui.Observe(RunAsync());
            });
            row.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4, Children = { text, box, Ui.Label(unit) } });
        }

        Figure("nozzle", "Nozzle", printer.Limits.Nozzle, "mm", (l, v) => l with { Nozzle = v });
        Figure("wall", "Thinnest wall", printer.Limits.WallLimit, "mm", (l, v) => l with { Wall = v });
        Figure("overhang", "Overhangs to", printer.Limits.Overhang, "° from vertical", (l, v) => l with { Overhang = v });
        Figure("bridge", "Bridges to", printer.Limits.Bridge, "mm", (l, v) => l with { Bridge = v });
        Figure("first layer", "First layer", printer.Limits.FirstLayer, "mm", (l, v) => l with { FirstLayer = v },
            "How high the first layer is printed. A slicer cuts each layer at its middle, so a face facing down lower than half of it " +
            "above the bed prints in the first layer and isn't checked as a ceiling or an overhang; one higher is printed over air, and is.");
        Figure("layer height", "Layer height", printer.Limits.Layer, "mm", (l, v) => l with { Layer = v },
            "How high each layer after the first is printed. A flat skin is printed as layers: one at least this thick prints, one thinner may be left out.");
        return row;
    }

    // What each colour on the model is: words beside each swatch, so colour is never all that says it (C16).
    private Control Legend()
    {
        var row = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, ItemSpacing = Tokens.SpaceM, Name = "PrintLegend" };
        foreach (var (token, words) in new[] { (Tokens.Warning, "overhang: likely to need supports"), (Tokens.Uses, "thin wall"), (Tokens.Joined, "bridge that prints"), (Tokens.Muted, "the bed") })
        {
            var swatch = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center }.Token(Border.BackgroundProperty, token).Decorative();
            row.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4, Children = { swatch, Ui.Text(words, Tokens.TextSmall, Tokens.Muted) } });
        }

        return row;
    }

    // One finding: its words, a button that chooses it (frames it on the model, drawn stronger).
    private Control Finding(PrintFinding finding, int index)
    {
        var words = finding.Body is { } body ? $"{finding.Message} On {body}." : finding.Message;
        var text = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall };
        text.Token(TextBlock.ForegroundProperty, finding.Note ? Tokens.Muted : Tokens.Text);
        var icon = Icons.Create(finding.Note ? Icons.CircleHelp : Icons.CircleAlert, 14, finding.Note ? Tokens.Muted : Tokens.Warning).Decorative();
        icon.VerticalAlignment = VerticalAlignment.Top;
        var content = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        icon.Margin = new Thickness(0, 1, Tokens.SpaceS, 0);
        content.Children.Add(icon);
        content.Children.Add(text);
        var button = new Button
        {
            Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 3), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Classes = { "flat" }, Name = $"PrintFinding{index}",
        }.Named($"{(finding.Note ? "Note" : "Warning")}: {words}");
        if (_chosen == index)
        {
            button.Token(Button.BackgroundProperty, Tokens.Selected);
        }

        button.Click += (_, _) => Choose(index);
        return button;
    }

    /// <summary>Chooses a finding: drawn stronger on the model, and the view framed on it where it has a place.</summary>
    public void Choose(int index)
    {
        if (Report is not { } report || index < 0 || index >= report.Findings.Count)
        {
            return;
        }

        _chosen = index;
        Show();
        if (!Stale && report.Findings[index].Region is { } region && region.Box is { IsEmpty: false } box)
        {
            var grow = Vector3.Max(box.Size * 0.5f, new Vector3(2));
            _model.Session.Fit(new Bounds(box.Min - grow, box.Max + grow));
        }
    }

    // The findings drawn on the model, and the bed's plane under it, while the panel is open and its report true.
    private void ShowTints()
    {
        if (!IsVisible || Report is not { } report || Stale)
        {
            _model.Session.Tints = [];
            return;
        }

        var variant = ActualThemeVariant;
        var scene = _model.Session.Scene;
        var tints = new List<Tint>();
        var down = report.Orientation.Down;
        var sinLimit = MathF.Sin((float)(report.Printer.Limits.Overhang * Math.PI / 180));
        for (var i = 0; i < report.Findings.Count; i++)
        {
            var f = report.Findings[i];
            if (f.Region is not { } region || f.Item is not { } id || scene.Find(id) is not { } item)
            {
                continue;
            }

            var colour = Tokens.ViewerColour(region.Kind switch
            {
                PrintRegionKind.ThinWall => Tokens.Uses,
                PrintRegionKind.SharpEdge => Tokens.Muted,
                PrintRegionKind.Bridge => Tokens.Joined,
                _ => Tokens.Warning,
            }, variant);
            var triangles = new List<float>();
            foreach (var face in region.Faces)
            {
                triangles.AddRange(region.Kind switch
                {
                    PrintRegionKind.ThinWall or PrintRegionKind.SharpEdge => Tints.Near(item, face, region.Points.GetValueOrDefault(face) ?? [], (float)Math.Max(report.Spacing, 0.05)),
                    PrintRegionKind.Overhang when !region.WholeFaces => Tints.Sloped(item, face, down, sinLimit),
                    _ => Tints.Face(item, face),
                });
            }

            tints.Add(new Tint(id, [.. triangles], colour) { Alpha = _chosen == i ? 0.8f : 0.5f });
        }

        // The bed, a plane under the part the way up it prints: as big as the printer's bed, centred under the part.
        var (right, back) = PrintGeometry.BedAxes(down);
        var bed = report.Printer.Bed;
        tints.Add(new Tint(null, Tints.Rectangle(report.BedCentre + down * 0.01f, right, back, bed.Width, bed.Depth, -down), Tokens.ViewerColour(Tokens.Muted, variant))
        {
            Alpha = 0.18f,
        });
        _model.Session.Tints = tints;
    }

    private static TextBlock Wrapped(string text, string colour)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall };
        return block.Token(TextBlock.ForegroundProperty, colour);
    }

    private static string Lower(string what) => what.StartsWith("The ", StringComparison.Ordinal) ? "the " + what[4..].TrimEnd(',') : what.TrimEnd(',');
}
