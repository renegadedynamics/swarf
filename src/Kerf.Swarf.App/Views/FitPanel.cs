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
/// Check fit (the roadmap's "Interference and clearance"): under the view, beside the print checks, whether the bodies of a
/// multi-part design overlap, touch, or come closer than the least gap the maker wants between parts printed together.
/// Each pair is said in words and drawn over the model (an overlap's edges, a contact's, a gap's dimension line, in the
/// warning's colour; a thread's or a trap's own fit quietly), and choosing one frames it. The simple case says it plainly:
/// a lid on a box, "1 pair touches; nothing overlaps". Run on demand, off the UI thread, with Cancel; an edit marks the
/// result out of date and takes its marks off the model, as they may no longer be true. Never run by an export.
/// </summary>
public sealed class FitPanel : UserControl
{
    private readonly AppStore _store;
    private readonly HowSureView _howSure;
    private readonly ModelView _model;
    private readonly Func<IPreferences?> _preferences;
    private readonly TextBlock _summary = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
    private readonly StackPanel _body = new() { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceS, 0, Tokens.SpaceS, Tokens.SpaceS) };
    private readonly Button _check, _cancel;
    private CancellationTokenSource? _running;
    private string? _progress;
    private int? _chosen;
    private IReadOnlyList<string>? _only;

    public FitPanel(AppStore store, ModelView model, Func<IPreferences?> preferences)
    {
        _store = store;
        _model = model;
        _preferences = preferences;
        IsVisible = false;
        Name = "FitChecks";
        _summary.Name = "FitChecksSummary";
        var title = Ui.Text("Check fit", Tokens.TextBody, weight: FontWeight.SemiBold);
        _check = Ui.IconButton(Icons.Search, "Check fit again", () => Ui.Observe(RunAsync()), "FitCheckAgain", help: "checks the bodies of the model as it is now");
        _cancel = Ui.IconButton(Icons.X, "Cancel Check fit", () => _running?.Cancel(), "FitCheckCancel");
        _cancel.IsVisible = false;
        var close = Ui.IconButton(Icons.X, "Close Check fit", Close, "CloseFitChecks");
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
        Content = new Border { Child = dock, Height = 200, BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        this.Pane("Check fit");
        _howSure = new HowSureView(store, "Fit", "of what Check fit measured");

        store.Changed += (before, after) =>
        {
            // The document's unit changed: the words said again in it, whether or not they are out of date.
            if (before.Graph.Settings.Length != after.Graph.Settings.Length && (Report is not null || Said is not null))
            {
                Show();
            }

            // An edit, or a body hidden or shown (what is checked is what is shown), may make the pairs untrue: said, and
            // taken off the model. Once out of date, a report stays so until the check runs again.
            if (Report is { } r && !Stale && (!ReferenceEquals(r.Graph, after.Graph) || !Equals(before.View.HiddenBodies, after.View.HiddenBodies)))
            {
                Stale = true;
                Show();
            }
        };
    }

    /// <summary>The last report, or null before the check has run.</summary>
    public FitReport? Report { get; private set; }

    /// <summary>Whether <see cref="Report"/> is of the model as it was before an edit, so may no longer be true.</summary>
    public bool Stale { get; private set; }

    /// <summary>Whether the check is running now.</summary>
    public bool Running => _running is not null;

    /// <summary>Why the last run gave no report, said: cancelled, nothing to check.</summary>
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

    /// <summary>Raised when a run ends with what is to be heard: "Check fit: 1 pair touches; nothing overlaps."</summary>
    public event Action<string>? Heard;

    /// <summary>
    /// Opens the panel and checks the model as it is now: the pairs among the bodies picked on, where faces, edges or
    /// corners are picked on two or more of them (on one, it with every other); else every pair.
    /// </summary>
    public Task OpenAndRunAsync()
    {
        IsVisible = true;
        _only = PickedBodies(_store.State);
        return RunAsync();
    }

    /// <summary>The bodies the picks are on, by the names the view's list of bodies gives them; null for none.</summary>
    public static IReadOnlyList<string>? PickedBodies(AppState s)
    {
        if (s.Picked.Count == 0 || Shown.For(s) is not { } shown)
        {
            return null;
        }

        var bodies = Bodies.Of(s, shown).Bodies;
        var items = Bodies.Drawn(shown);
        var names = new List<string>();
        foreach (var pick in s.Picked)
        {
            if (items.FirstOrDefault(i => i.Id == pick.Item) is not { } item)
            {
                continue;
            }

            var index = BodyMap.Of(item.Shape).Of(pick.Kind, pick.Index);
            if (bodies.FirstOrDefault(b => b.Item == item.Id && b.Index == index) is { } body && !names.Contains(body.Name))
            {
                names.Add(body.Name);
            }
        }

        return names.Count == 0 ? null : names;
    }

    private void Close()
    {
        _running?.Cancel();
        IsVisible = false;
        ShowMarks();
    }

    /// <summary>
    /// Runs the check on the state once its results are in, off the UI thread, with progress in the summary and Cancel
    /// beside it. The store is never held: the maker goes on editing, and the result is of the model as it was asked, said
    /// out of date once it has changed. A cancelled run says "not finished", never that nothing overlaps.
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
            var only = _only;
            var progress = new Progress<double>(p =>
            {
                if (ReferenceEquals(_running, cancel))
                {
                    _progress = $"Checking… {Math.Round(100 * p).ToString(CultureInfo.InvariantCulture)}%";
                    _summary.Text = _progress;
                }
            });
            var report = await Task.Run(() => FitChecks.Run(s, printer.Gap, only: only, progress: progress, cancellationToken: cancel.Token, gapChosen: printer.GapChosen), cancel.Token);
            if (!ReferenceEquals(_running, cancel))
            {
                return;
            }

            (Report, Stale, _chosen) = (report, !ReferenceEquals(report.Graph, _store.State.Graph), null);
            Heard?.Invoke(report.Finished ? $"Check fit: {report.In(_store.State.Graph.Settings.Length).Counted}." : "Check fit was cancelled: not finished, so nothing is known of what it didn't reach.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            if (ReferenceEquals(_running, cancel))
            {
                Said = "Check fit was cancelled: not finished, so nothing is known of what it didn't reach.";
                Report = null;
                Heard?.Invoke(Said);
            }
        }
        catch (ShapeExportException e)
        {
            Failed($"{e.Carrying} ({e.Code})");
        }
        catch (FitCheckException e)
        {
            Failed($"{e.Said} ({e.Code})");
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

    // The panel's words and the marks on the model, from the report as it stands.
    private void Show()
    {
        _cancel.IsVisible = Running;
        _check.IsVisible = !Running;
        _body.Children.Clear();
        var unit = _store.State.Graph.Settings.Length;
        var report = Report?.In(unit);
        _summary.Text = _progress ?? (report is null ? Said is null ? "" : "Not finished" : !report.Finished ? "Not finished" : Stale ? $"{report.Counted}: out of date" : report.Counted);
        if (Said is { } said)
        {
            _body.Children.Add(Wrapped(said, Tokens.Warning));
            // A fault said as words carries its code: reported from here, as every fault is, never a refusal (C23).
            if (Core.Values.FaultCodes.In(said) is not null && ReportProblem is { } reportIt)
            {
                var button = Ui.Button("Report a problem…", reportIt);
                button.Name = "FitReport";
                button.HorizontalAlignment = HorizontalAlignment.Left;
                _body.Children.Add(button);
            }
        }

        if (report is null)
        {
            if (Said is null && !Running)
            {
                _body.Children.Add(Wrapped("Whether the parts overlap, touch, or come closer than the least gap you want between parts printed together. Check fit again to run it.", Tokens.Muted));
            }

            ShowMarks();
            return;
        }

        if (Stale)
        {
            _body.Children.Add(Wrapped("Out of date: the model has changed since this was found, so it isn't drawn on it. Check fit again for the model as it is now.", Tokens.Warning).Named("FitChecksStale"));
        }

        // What was checked carries a warning as serious as an error (a check of its own that met a bug in Kerf): said first, in
        // the error's colour, as nothing here makes up for it (the owner's ruling of 1 December 2026).
        foreach (var grave in report.Grave)
        {
            _body.Children.Add(Wrapped($"{NodeText.GraveLabel}. {grave.Message}", Tokens.Error).Named("FitGrave"));
        }

        var asked = _only is { Count: > 0 } only ? $", the pairs among {string.Join(", ", only)}" : "";
        _body.Children.Add(Wrapped($"Checked: {Lower(report.What)}, {(report.Bodies.Count == 1 ? "1 body" : $"{report.Bodies.Count} bodies")}{asked}.", Tokens.Text));
        if (report.Taken is { } taken)
        {
            // Which node was checked, where the model's end isn't the graph's last node: said, as an export says it.
            _body.Children.Add(Wrapped($"{taken.Message} ({taken.Code})", Tokens.Muted).Named("FitTaken"));
        }

        _body.Children.Add(Gap(report));
        var list = new StackPanel { Spacing = 2, Name = "FitPairs" }.ListOf("Check fit's pairs");
        for (var i = 0; i < report.Pairs.Count; i++)
        {
            list.Children.Add(Pair(report, i));
        }

        if (report.Pairs.Count == 0 && report.Finished)
        {
            list.Children.Add(Wrapped(report.Bodies.Count < 2 ? "One body, so there's nothing to check its fit against: Check fit compares a list's items, or a part's several solids."
                                                               : InWords.In($"Nothing overlaps, touches, or comes closer than {FitChecks.Line(report.Gap)} mm.", unit), Tokens.Text));
        }

        _body.Children.Add(list);
        if (report.Clear > 0)
        {
            _body.Children.Add(Wrapped(InWords.In($"Clear: {(report.Clear == 1 ? "1 other pair is" : $"{report.Clear} other pairs are")} farther apart than {InWords.CutDown(FitChecks.Mm(report.Gap))} mm (by their boxes), so not measured exactly.", unit), Tokens.Muted));
        }

        foreach (var line in report.Unchecked)
        {
            _body.Children.Add(Wrapped(line.Said, Tokens.Warning));
        }

        foreach (var warned in report.KerfWarned)
        {
            _body.Children.Add(Wrapped($"Kerf warned in the check: {warned.Line}", Tokens.Warning));
        }

        // Of the solids the pairs were measured on: only while the model is still what was checked.
        if (!Stale && report.Pairs.Count > 0 && ReferenceEquals(report.Graph, _store.State.Graph))
        {
            _howSure.Of(Sure.Shapes(_store.State.ResultOf(report.Node)), least => Sure.Because(_store.State, report.Node, least));
            _body.Children.Add(_howSure);
        }

        if (!report.Finished)
        {
            _body.Children.Add(Wrapped("Not finished: it was cancelled, so nothing is known of the pairs it didn't reach.", Tokens.Warning));
        }

        _body.Children.Add(Wrapped(FitChecks.NotCovered, Tokens.Muted));
        ShowMarks();
    }

    // The least gap wanted, typed and kept in the preferences, beside the printer's figures.
    private Control Gap(FitReport report)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = 2 };
        var label = Ui.Label("Least gap between parts");
        var box = new TextBox { Text = NumberValue.Format(report.Gap), Width = 64, Name = "FitFigureGap" };
        Ui.Labelled(label, box);
        ToolTip.SetTip(box, "The least gap you want between separate parts printed together: a pair closer than it is warned, as they may fuse. " +
                            "Kept on this machine, beside your printer's figures. A thread in a tapped hole, or a nut in its trap, is judged by its own allowance instead.");
        Ui.OnCommit(box, () =>
        {
            var typed = (box.Text ?? "").Trim().Replace("mm", "", StringComparison.OrdinalIgnoreCase).Trim();
            // The box is in millimetres, as its label says, so why a figure typed in it can't be taken is said in them too.
            if (!double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || Printer.GapProblem(v) is { } why)
            {
                Ui.Refuse(box, double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var given) ? InWords.Plain(Printer.GapProblem(given)) : "the least gap is a number");
                return;
            }

            // As it was: nothing to keep or check again (a box losing its focus as the panel is built again commits).
            if (v == report.Gap)
            {
                return;
            }

            if (_preferences() is { } prefs)
            {
                (Printer.Load(prefs) with { Gap = v }).SaveGap(prefs);
            }

            Ui.Observe(RunAsync());
        });
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { label, box, Ui.Label("mm") } });
        row.Children.Add(Ui.Text(report.GapChosen ? "yours, kept on this machine" : "Swarf's: change it here", Tokens.TextSmall, Tokens.Muted));
        return row;
    }

    // One pair: its words, a button that chooses it (frames it on the model, drawn stronger).
    private Control Pair(FitReport report, int index)
    {
        var pair = report.Pairs[index];
        var text = new TextBlock { Text = pair.Message, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall };
        text.Token(TextBlock.ForegroundProperty, pair.Note ? Tokens.Muted : Tokens.Text);
        var icon = Icons.Create(pair.Note ? Icons.CircleHelp : Icons.CircleAlert, 14, pair.Note ? Tokens.Muted : Tokens.Warning).Decorative();
        icon.VerticalAlignment = VerticalAlignment.Top;
        var content = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        icon.Margin = new Thickness(0, 1, Tokens.SpaceS, 0);
        content.Children.Add(icon);
        content.Children.Add(text);
        var button = new Button
        {
            Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 3), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Classes = { "flat" }, Name = $"FitPair{index}",
        }.Named($"{(pair.Note ? "Note" : "Warning")}: {pair.Message}");
        if (_chosen == index)
        {
            button.Token(Button.BackgroundProperty, Tokens.Selected);
        }

        button.Click += (_, _) => Choose(index);
        return button;
    }

    /// <summary>Chooses a pair: drawn stronger on the model, and the view framed on where it is.</summary>
    public void Choose(int index)
    {
        if (Report is not { } report || index < 0 || index >= report.Pairs.Count)
        {
            return;
        }

        _chosen = index;
        Show();
        var pair = report.Pairs[index];
        var where = pair.Box ?? (pair.Nearest is var (a, b) ? new Bounds(Vector3.Min(a, b), Vector3.Max(a, b)) : (Bounds?)null);
        if (!Stale && where is { } box)
        {
            var grow = Vector3.Max(box.Size * 0.5f, new Vector3(3));
            _model.Session.Fit(new Bounds(box.Min - grow, box.Max + grow));
        }
    }

    // The pairs drawn over the model while the panel is open and its report true: each overlap's edges, each contact's, each
    // gap's line between its nearest points, with its figure.
    private void ShowMarks()
    {
        if (!IsVisible || Report is not { } report || Stale)
        {
            _model.FitMarks = [];
            return;
        }

        var variant = ActualThemeVariant;
        var marks = new List<MeasureMark>();
        for (var i = 0; i < report.Pairs.Count; i++)
        {
            var pair = report.Pairs[i];
            var colour = Tokens.ViewerColour(pair.Note ? Tokens.Muted : Tokens.Warning, variant);
            var label = InWords.In(pair.Kind switch
            {
                FitKind.Overlap => pair.Volume is { } v ? $"overlap {new Core.Operations.Volumes.Figure(v, pair.VolumeConfirmed).Said(FitChecks.Volume(v))}" : "overlap",
                FitKind.Touching => "touching",
                FitKind.Unchecked => "not checked",
                _ => pair.Distance is { } d ? $"{FitChecks.Mm(d)} mm" : "",
            }, _store.State.Graph.Settings.Length);
            var lines = new List<MeasureLine>();
            for (var k = 0; k + 1 < pair.Lines.Count; k += 2)
            {
                lines.Add(new MeasureLine(pair.Lines[k], pair.Lines[k + 1], Dashed: _chosen is { } c && c != i));
            }

            var points = new List<Vector3>();
            if (pair.Nearest is var (a, b) && pair.Kind is not FitKind.Overlap)
            {
                lines.Add(new MeasureLine(a, b));
                points.AddRange([a, b]);
            }

            var at = pair.Box is { } box ? (box.Min + box.Max) / 2 : pair.Nearest is var (p, q) ? (p + q) / 2 : (Vector3?)null;
            if (at is { } where && (lines.Count > 0 || points.Count > 0 || pair.Box is not null))
            {
                marks.Add(new MeasureMark(label, where, colour) { Lines = lines, Points = points });
            }
        }

        _model.FitMarks = marks;
    }

    private static TextBlock Wrapped(string text, string colour)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.TextSmall };
        return block.Token(TextBlock.ForegroundProperty, colour);
    }

    private static string Lower(string what) => what.StartsWith("The ", StringComparison.Ordinal) ? "the " + what[4..].TrimEnd(',') : what.TrimEnd(',');
}
