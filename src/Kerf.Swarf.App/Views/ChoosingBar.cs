using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The bar above the view while it chooses for a selector (D7 of docs/format-4.md; <see cref="Choose"/>): what to do
/// in a line, in the operation's own words; how many are picked and the rule they make, in the maker's words, with the
/// other rules they could be to choose from; a warning where only their numbers fit; the node's own failure with the
/// picks so far; why a click was refused; a fault in finding the rule; and Done and Cancel, with their keys. The rule
/// is found with each pick and written into the selector by the same command (<see cref="Choose.Click"/>), so what is
/// kept is always the rule on screen.
/// A thing of its own, beside sketch mode's bar: its own entry and exit, and the view's clicks are its only while it
/// shows.
/// </summary>
public sealed class ChoosingBar : UserControl
{
    private readonly AppStore _store;
    private readonly TextBlock _prompt, _picked, _keys;
    private readonly StackPanel _rules = new() { Spacing = 2, Name = "ChoosingRules" };
    private readonly StackPanel _warning, _said, _fault, _failing;
    private readonly TextBlock _warningText, _saidText, _faultText, _failingText, _remembered, _waiting;
    private readonly Button _done, _faultReport, _run;

    private Choosing? _shownFor;
    private IReadOnlySet<ElementRef>? _shownPicks;
    private object? _shownResults;

    /// <summary>Report a problem… (MainView.ReportAProblem), offered where finding the rule failed.</summary>
    public Action? ReportProblem { get; set; }

    public ChoosingBar(AppStore store)
    {
        _store = store;
        Name = "ChoosingBar";
        IsVisible = false;
        _prompt = Ui.Text("", Tokens.TextBody, weight: FontWeight.SemiBold);
        _prompt.Name = "ChoosingPrompt";
        _prompt.TextWrapping = TextWrapping.Wrap;
        _picked = Ui.Text("", Tokens.TextSmall);
        _picked.Name = "ChoosingPicked";
        _picked.TextWrapping = TextWrapping.Wrap;
        _keys = Ui.Text(Keys, Tokens.TextSmall, Tokens.Muted);
        _keys.Name = "ChoosingKeys";
        _keys.TextWrapping = TextWrapping.Wrap;
        // Warnings and refusals carry an icon as well as their colour: colour is never all that says it (C24).
        (_warning, _warningText) = Note(Icons.CircleAlert, Tokens.Warning, "ChoosingNumbered");
        (_said, _saidText) = Note(Icons.CircleAlert, Tokens.Error, "ChoosingSaid");
        (_fault, _faultText) = Note(Icons.CircleAlert, Tokens.Error, "ChoosingFault");
        // Finding the rule failed: a fault in Swarf or in Kerf, reported from where it is said (C23); Kerf's refusal isn't one.
        _faultReport = Ui.Button("Report a problem…", () => ReportProblem?.Invoke());
        _faultReport.Name = "ChoosingFaultReport";
        _faultText.MaxWidth = 520;
        _fault.Children.Add(_faultReport);
        (_failing, _failingText) = Note(Icons.CircleAlert, Tokens.Error, "ChoosingFails");
        _remembered = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _remembered.Name = "ChoosingRemembered";
        _remembered.TextWrapping = TextWrapping.Wrap;
        _waiting = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _waiting.Name = "ChoosingWaiting";
        _waiting.TextWrapping = TextWrapping.Wrap;

        _done = Ui.Button("Done", () => _store.Dispatch(Choose.Finish), accent: true);
        _done.Name = "ChoosingDone";
        // Its words, then what it finishes, so it is told apart from a banner's question's buttons, shown with it.
        _done.Named("Done choosing").Explained("Keep the rule shown", Ui.Keys("Enter"));

        var cancel = Ui.Button("Cancel", () => _store.Dispatch(Choose.Cancel));
        cancel.Name = "ChoosingCancel";
        cancel.Named("Cancel choosing").Explained("Put them back as they were when choosing began. Redo brings back the rule last shown; if you set the node's other inputs while picking, undo does", Ui.Keys("Esc"));


        // The rest of the smooth run the picks are in: beside Done, as it is asked for between the picks and it.
        _run = Ui.Button("Smooth run", () => _store.Dispatch(s => SmoothRuns.Choosing(s, _store.Search)));
        _run.Name = "ChoosingSmoothRun";
        _run.Named(SmoothRuns.Name).Explained(SmoothRuns.About);

        var icon = Icons.Create(Icons.MousePointerClick, 16, Tokens.Accent);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, VerticalAlignment = VerticalAlignment.Center, Children = { _run, _done, cancel } };
        var top = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(icon);
        top.Children.Add(buttons);
        top.Children.Add(_prompt);

        Content = new Border
        {
            Child = new StackPanel { Spacing = 4, Children = { top, _waiting, _picked, _rules, _warning, _remembered, _failing, _fault, _said, _keys } },
            Padding = new Thickness(Tokens.SpaceM, 6), BorderThickness = new Thickness(0, 0, 0, 1),
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Accent);

        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Choosing, after.Choosing) || !ReferenceEquals(before.Picked, after.Picked) || !ReferenceEquals(before.Results, after.Results))
            {
                Update();
            }
        };
        Update();
    }

    private static string Keys => $"{Ui.Keys("Enter")} keeps the rule · {Ui.Keys("Esc")} puts it back as it was · or choose a rule in the inspector";

    private static (StackPanel Panel, TextBlock Text) Note(string icon, string colour, string name)
    {
        var text = Ui.Text("", Tokens.TextSmall, colour);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = $"{name}Text";
        var mark = Icons.Create(icon, 14, colour);
        mark.VerticalAlignment = VerticalAlignment.Top;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, IsVisible = false, Name = name, Children = { mark, text } };
        return (panel, text);
    }

    private void Update()
    {
        var s = _store.State;
        IsVisible = s.Choosing is not null;
        if (s.Choosing is not { } c)
        {
            (_shownFor, _shownPicks, _shownResults) = (null, null, null);
            return;
        }

        if (ReferenceEquals(_shownFor, c) && ReferenceEquals(_shownPicks, s.Picked) && ReferenceEquals(_shownResults, s.Results))
        {
            return;
        }

        (_shownFor, _shownPicks, _shownResults) = (c, s.Picked, s.Results);
        Show(s, c);
    }

    private void Show(AppState s, Choosing c)
    {
        var graph = s.Graph;
        var what = Choose.Plural(c.Selects);
        var one = c.Selects == Selects.Edges ? "edge" : "face";
        _prompt.Text = Choose.Prompt(graph, _store.Registry, c);
        var parameter = c.Parameter is { } name && graph.Find(c.Node) is { } place ? Commands.OperationOf(graph, _store.Registry, place.Node.Operation)?.Parameter(name) : null;
        var count = s.Picked.Count;
        var picks = $"{count} {(count == 1 ? one : what)} picked";
        _run.IsVisible = c.Selects == Selects.Edges && count > 0;
        _picked.Text = count == 0
            ? $"Nothing picked yet{(parameter?.NothingChosen is { } nothing ? $": {nothing}" : $", so no {what} are chosen")}. Each click picks one; a click on one picked takes it away."
            : c.Rule is { IsNumbered: true } ? $"{picks}, kept by number:"
            : $"{picks}, kept as the rule:";

        // Nothing to pick on yet (the shape the selector is of is still being worked out, or gave nothing): said, so a
        // click on an empty view is never silent.
        var waiting = Choose.NoShape(s, c);
        _waiting.IsVisible = waiting is not null;
        _waiting.Text = waiting ?? "";

        _rules.Children.Clear();
        if (count > 0)
        {
            // A rule's words name the node a made-by step names: the selector's own shape, once bound to it.
            var of = graph.Find(c.Node) is { } at && Selectors.In(at.Node, c.Parameter) is { } choosing ? choosing.Of : null;
            for (var i = 0; i < c.Offered.Count; i++)
            {
                var rule = c.Offered[i];
                var radio = new RadioButton
                {
                    Content = Selectors.Describe(of is null ? rule : rule.Bound(of), c.Selects, graph), GroupName = "ChoosingRule", IsChecked = Equals(rule, c.Rule), FontSize = Tokens.TextBody,
                    Name = $"Rule{i + 1}",
                };
                radio.IsCheckedChanged += (_, _) =>
                {
                    if (radio.IsChecked == true && !Equals(_store.State.Choosing?.Rule, rule))
                    {
                        ChooseRule(rule);
                    }
                };
                _rules.Children.Add(radio);
            }
        }

        else if (count == 0 && graph.Find(c.Node) is { } holder && Selectors.In(holder.Node, c.Parameter) is { } selector)
        {
            // Nothing picked yet: the operation's own rules, as the inspector offers them, each with what it would select
            // of the shape ("Outer edges of the top faces · 4"); one that would select nothing here isn't offered.
            // Choosing one is choosing a rule, as there, and ends choosing.
            var part = Choose.Part(s, c);
            var offers = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
            foreach (var rule in Selectors.Suggestions(parameter, c.Selects, selector.Of))
            {
                var selects = part is null ? null : Count(part, c.Selects, rule);
                if (selects is 0)
                {
                    continue;
                }

                var words = Selectors.Describe(rule, c.Selects);
                var offer = Ui.Button(char.ToUpperInvariant(words[0]) + words[1..] + (selects is { } k ? $" · {k}" : ""), () =>
                    _store.Dispatch(st => st.Choosing is { } now ? Commands.SetSteps(st, now.Node, now.Parameter, rule) : st));
                offer.Name = $"Offer{offers.Children.Count + 1}";
                // Said as words: the arrow between steps as "then", and the bare count as what it counts.
                var plural = Choose.Plural(c.Selects);
                offer.Named(Ui.Spoken(char.ToUpperInvariant(words[0]) + words[1..]) + (selects is { } n ? $", {n} {(n == 1 ? plural[..^1] : plural)}" : ""));
                offers.Children.Add(offer);
            }

            if (offers.Children.Count > 0)
            {
                _rules.Children.Add(Ui.Text("Or choose a rule:", Tokens.TextSmall, Tokens.Muted));
                _rules.Children.Add(offers);
            }
        }

        _rules.IsVisible = _rules.Children.Count > 0;
        // Only where the search answered that no rule selects exactly the picks: where it failed, whether one does isn't
        // known, and the fault's own words say what is kept and that the node warns.
        _warning.IsVisible = c.Rule is { IsNumbered: true } && c.Fault is null;
        _warningText.Text = $"No rule selects exactly these, so they are kept by number, and the node will warn: after a change above, the numbers can mean other {what}.";
        _said.IsVisible = c.Said is not null;
        _saidText.Text = c.Said ?? "";

        // Inside a loop or a function: which pass or call what the rule selects is remembered for (C14), as beside the
        // inspector's Remember.
        var remembered = Choose.RememberedFrom(s, c);
        _remembered.IsVisible = remembered is not null && count > 0;
        _remembered.Text = remembered ?? "";

        // The node's own failure with the picks so far (a radius too big for them), in its own words: what the picks
        // do is seen here, where they are made, not only in the graph.
        var fails = count > 0 && s.ResultOf(c.Node) is ErrorValue { Code: not ErrorValue.NotRunCode } error ? error : null;
        _failing.IsVisible = fails is not null;
        _failingText.Text = fails is null ? "" : $"{Capital(Telling.Name(graph, c.Node))} fails with these {what}: {fails.Message}{(fails.Try is { } t ? $" {t}" : "")}";

        // Finding the rule failed: said in plain words, as whose it is (a fault in Swarf, a bug in Kerf, or Kerf's refusal,
        // by Kerf's marks), with what went wrong; the picks are kept by number, so Done keeps them (with the warning that
        // carries) and Cancel leaves them.
        _fault.IsVisible = c.Fault is not null;
        _faultReport.IsVisible = Choose.Reported(c.FaultWhose);
        _faultText.Text = c.Fault is { } fault
            ? $"Swarf couldn't find the rule these {what} make, {Choose.FaultSaid(c.FaultWhose)}. They are kept by number until you change them, so the node warns (after a change above, the numbers can mean other {what}): Done keeps them so, Cancel leaves them. ({fault})"
            : "";
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static int? Count(ModelShape part, Selects selects, SelectorSteps rule)
    {
        try
        {
            return Selectors.Count(part, selects, rule);
        }
        catch (SelectorException)
        {
            return null;
        }
    }

    // Another of the rules the picks could be, chosen: written into the selector with what it selects.
    private void ChooseRule(SelectorSteps rule)
    {
        var expect = _store.State.Choosing is { } c && Choose.Part(_store.State, c) is { } part ? Selectors.Picked(part, c.Selects, rule) : null;
        _store.Dispatch(s => s.Choosing is { } now ? Choose.Rule(s, s.Picked, rule, expect, now.Offered) : s);
    }
}
