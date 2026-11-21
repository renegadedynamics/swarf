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
/// is found by <see cref="RuleFinder"/> (off the UI thread) and written into the selector as it is shown, so what is
/// kept is always the rule on screen. Left while the rule is being found, the choice finishes (D7): the bar says so,
/// with what happens then, and offers Keep as picked in Done's place, and Cancel.
/// A thing of its own, beside sketch mode's bar: its own entry and exit, and the view's clicks are its only while it
/// shows.
/// </summary>
public sealed class ChoosingBar : UserControl
{
    private readonly AppStore _store;
    private readonly TextBlock _prompt, _picked, _keys;
    private readonly StackPanel _rules = new() { Spacing = 2, Name = "ChoosingRules" };
    private readonly StackPanel _warning, _said, _fault, _failing;
    private readonly TextBlock _warningText, _saidText, _faultText, _failingText, _remembered;
    private readonly Button _done, _keep;

    private Choosing? _shownFor;
    private IReadOnlySet<ElementRef>? _shownPicks;
    private object? _shownResults;

    public ChoosingBar(AppStore store)
    {
        _store = store;
        Finder = new RuleFinder(store);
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
        (_failing, _failingText) = Note(Icons.CircleAlert, Tokens.Error, "ChoosingFails");
        _remembered = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _remembered.Name = "ChoosingRemembered";
        _remembered.TextWrapping = TextWrapping.Wrap;

        _done = Ui.Button("Done", () => _store.Dispatch(Choose.Finish), accent: true);
        _done.Name = "ChoosingDone";
        ToolTip.SetTip(_done, $"Keep the rule shown ({Ui.Keys("Enter")})");
        // While the choice finishes, in Done's place: keep the picks by number now, without waiting for their rule.
        _keep = Ui.Button("Keep as picked", () => _store.DispatchChoosing(Choose.KeepAsPicked), accent: true);
        _keep.Name = "ChoosingKeep";
        _keep.IsVisible = false;
        ToolTip.SetTip(_keep, $"Keep the picks by number now, without waiting for their rule ({Ui.Keys(Choose.Keys.Keep)}); the node will warn that they are kept so");
        // Cancel is the choice's own, so it is taken while the choice finishes, as Esc is.
        var cancel = Ui.Button("Cancel", () => _store.DispatchChoosing(Choose.Cancel));
        cancel.Name = "ChoosingCancel";
        ToolTip.SetTip(cancel, $"Put them back as they were when choosing began ({Ui.Keys("Esc")}). Redo brings back the rule last shown; if you set the node's other inputs while picking, undo does");

        var icon = Icons.Create(Icons.MousePointerClick, 16, Tokens.Accent);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, VerticalAlignment = VerticalAlignment.Center, Children = { _done, _keep, cancel } };
        var top = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(icon);
        top.Children.Add(buttons);
        top.Children.Add(_prompt);

        Content = new Border
        {
            Child = new StackPanel { Spacing = 4, Children = { top, _picked, _rules, _warning, _remembered, _failing, _fault, _said, _keys } },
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

    /// <summary>What finds the rule the picks make, for the choice under way.</summary>
    public RuleFinder Finder { get; }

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
        var pending = Choose.Pending(s);
        var picks = $"{count} {(count == 1 ? one : what)} picked";
        _picked.Text = count == 0
            ? $"Nothing picked yet{(parameter?.NothingChosen is { } nothing ? $": {nothing}" : $", so no {what} are chosen")}. Each click picks one; a click on one picked takes it away."
            // Left while the rule is still being found: the choice finishes as soon as it arrives, with no second press,
            // and then what the maker did to leave is done.
            : pending && c.Finishing ? $"{picks}. Finishing: the rule they make is still being found, and is kept as soon as it is{(c.Then is { } then ? $"; then {then.Words}" : "")}."
            : pending ? $"{picks}. Finding the rule they make…"
            : c.Rule is { IsNumbered: true } ? $"{picks}, kept by number:"
            : $"{picks}, kept as the rule:";
        _done.IsVisible = !c.Finishing;
        _keep.IsVisible = c.Finishing;
        _keys.Text = c.Finishing
            ? $"{Ui.Keys(Choose.Keys.Keep)} keeps them as picked, by number · {Ui.Keys(Choose.Keys.Cancel)} puts them back as they were · the view still turns"
            : Keys;

        _rules.Children.Clear();
        if (!pending && count > 0)
        {
            for (var i = 0; i < c.Offered.Count; i++)
            {
                var rule = c.Offered[i];
                var radio = new RadioButton
                {
                    Content = Selectors.Describe(rule, c.Selects), GroupName = "ChoosingRule", IsChecked = Equals(rule, c.Rule), FontSize = Tokens.TextBody,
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
                offers.Children.Add(offer);
            }

            if (offers.Children.Count > 0)
            {
                _rules.Children.Add(Ui.Text("Or choose a rule:", Tokens.TextSmall, Tokens.Muted));
                _rules.Children.Add(offers);
            }
        }

        _rules.IsVisible = _rules.Children.Count > 0;
        _warning.IsVisible = !pending && c.Rule is { IsNumbered: true };
        _warningText.Text = $"No rule selects exactly these, so they are kept by number, and the node will warn: after a change above, the numbers can mean other {what}.";
        _said.IsVisible = c.Said is not null;
        _saidText.Text = c.Said ?? "";

        // A function's body previewed with another call: what the rule selects is remembered from the reference case
        // (D6), and that is said, as beside the inspector's Remember.
        var remembered = Choose.RememberedFrom(s, c);
        _remembered.IsVisible = remembered is not null && count > 0;
        _remembered.Text = remembered ?? "";

        // The node's own failure with the picks so far (a radius too big for them), in its own words: what the picks
        // do is seen here, where they are made, not only in the graph.
        var fails = count > 0 && !pending && s.ResultOf(c.Node) is ErrorValue { Code: not ErrorValue.NotRunCode } error ? error : null;
        _failing.IsVisible = fails is not null;
        _failingText.Text = fails is null ? "" : $"{Capital(Telling.Name(graph, c.Node))} fails with these {what}: {fails.Message}{(fails.Try is { } t ? $" {t}" : "")}";

        // Finding the rule failed (a fault in Swarf): said in plain words, with what went wrong; the picks are kept by
        // number, so Done keeps them (with the warning that carries) and Cancel leaves them.
        _fault.IsVisible = c.Fault is not null;
        _faultText.Text = c.Fault is { } fault
            ? $"Swarf couldn't find the rule these {what} make, which is a fault in Swarf; please report it. They are kept by number until you change them: Done keeps them so, Cancel leaves them. ({fault})"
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
