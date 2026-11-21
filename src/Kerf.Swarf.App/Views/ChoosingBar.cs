using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The bar above the view while it chooses for a selector (D7 of docs/format-4.md; <see cref="Choose"/>): what to do
/// in a line, in the operation's own words; how many are picked and the rule they make, in the maker's words, with the
/// other rules they could be to choose from; a warning where only their numbers fit; why a click was refused; and Done
/// and Cancel, with their keys. It finds the rule for the picks off the UI thread (the search applies rules to the
/// solid), and writes it into the selector as soon as it is shown, so what is kept is always the rule on screen.
/// A thing of its own, beside sketch mode's bar: its own entry and exit, and the view's clicks are its only while it
/// shows.
/// </summary>
public sealed class ChoosingBar : UserControl
{
    private readonly AppStore _store;
    private readonly TextBlock _prompt, _picked, _keys;
    private readonly StackPanel _rules = new() { Spacing = 2, Name = "ChoosingRules" };
    private readonly StackPanel _warning, _said;
    private readonly TextBlock _warningText, _saidText;
    private readonly Button _done;

    // The picks a rule is being found for, and the shape it was found on (to work out what another rule selects).
    private IReadOnlySet<ElementRef>? _searching;
    private ModelShape? _part;
    private int _version;
    private Choosing? _shownFor;
    private IReadOnlySet<ElementRef>? _shownPicks;
    private object? _shownResults;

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
        _keys = Ui.Text($"{Ui.Keys("Enter")} keeps the rule · {Ui.Keys("Esc")} leaves nothing chosen · or choose a rule in the inspector", Tokens.TextSmall, Tokens.Muted);
        _keys.TextWrapping = TextWrapping.Wrap;
        // Warnings and refusals carry an icon as well as their colour: colour is never all that says it (C24).
        (_warning, _warningText) = Note(Icons.CircleAlert, Tokens.Warning, "ChoosingNumbered");
        (_said, _saidText) = Note(Icons.CircleAlert, Tokens.Error, "ChoosingSaid");

        _done = Ui.Button("Done", () => _store.Dispatch(Choose.Finish), accent: true);
        _done.Name = "ChoosingDone";
        ToolTip.SetTip(_done, $"Keep the rule shown ({Ui.Keys("Enter")})");
        var cancel = Ui.Button("Cancel", () => _store.Dispatch(Choose.Cancel));
        cancel.Name = "ChoosingCancel";
        ToolTip.SetTip(cancel, $"Leave it with nothing chosen ({Ui.Keys("Esc")})");

        var icon = Icons.Create(Icons.MousePointerClick, 16, Tokens.Accent);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, VerticalAlignment = VerticalAlignment.Center, Children = { _done, cancel } };
        var top = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(icon);
        top.Children.Add(buttons);
        top.Children.Add(_prompt);

        Content = new Border
        {
            Child = new StackPanel { Spacing = 4, Children = { top, _picked, _rules, _warning, _said, _keys } },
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
            (_searching, _part, _shownFor, _shownPicks, _shownResults) = (null, null, null, null, null);
            return;
        }

        Find(s, c);
        if (ReferenceEquals(_shownFor, c) && ReferenceEquals(_shownPicks, s.Picked) && ReferenceEquals(_shownResults, s.Results))
        {
            return;
        }

        (_shownFor, _shownPicks, _shownResults) = (c, s.Picked, s.Results);
        Show(s, c);
    }

    // Starts finding the rule for the picks, if they've changed since it was last found and the shape is known.
    private void Find(AppState s, Choosing c)
    {
        if (!Choose.Pending(s) || ReferenceEquals(_searching, s.Picked))
        {
            return;
        }

        var picks = s.Picked;
        if (picks.Count == 0)
        {
            // Nothing picked: nothing chosen. Nothing to search for, so it is written at once (not from inside the
            // store's notification).
            _searching = picks;
            Dispatcher.UIThread.Post(() => _store.Dispatch(st => Choose.Rule(st, picks, null, null, [])));
            return;
        }

        if (Part(s, c) is not { } part)
        {
            return; // the shape is still being worked out: found when it is
        }

        _searching = picks;
        _part = part;
        var numbers = picks.Select(p => p.Index).Order().ToArray();
        _ = Search(part, c.Selects, picks, numbers, ++_version);
    }

    /// <summary>The shape the selector is of, as the graph's evaluation gave it; null until it is known.</summary>
    private static ModelShape? Part(AppState s, Choosing c) =>
        s.Graph.Find(c.Node) is { } place && Selectors.In(place.Node, c.Parameter) is { } selector ? Shown.SolidOf(s, c.Node, selector)?.Part : null;

    private async Task Search(ModelShape part, Selects selects, IReadOnlySet<ElementRef> picks, int[] numbers, int version)
    {
        IReadOnlyList<SelectorSteps> found;
        Kerf.Swarf.Core.Selection.Expectation? expect;
        try
        {
            (found, expect) = await Task.Run(() =>
            {
                var rules = SelectorSearch.Suggest(part, selects, numbers);
                // Where no rule selects exactly the picks, their numbers: the last resort, which always warns (C14).
                IReadOnlyList<SelectorSteps> offered = rules.Count > 0 ? rules : [SelectorSteps.Numbered(numbers)];
                return (offered, Selectors.Picked(part, selects, offered[0]));
            });
        }
        catch (Exception e) when (e is SelectorException or ArgumentException or InvalidOperationException)
        {
            (found, expect) = ([SelectorSteps.Numbered(numbers)], null);
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // Written only if the picks are still these (Choose.Rule checks): a later click has its own search.
            if (version == _version)
            {
                _store.Dispatch(s => Choose.Rule(s, picks, found[0], expect, found));
            }
        });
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
        _picked.Text = count == 0
            ? $"Nothing picked yet{(parameter?.NothingChosen is { } nothing ? $": {nothing}" : $", so no {what} are chosen")}. Each click picks one; a click on one picked takes it away."
            : pending ? $"{count} {(count == 1 ? one : what)} picked. Finding the rule they make…"
            : $"{count} {(count == 1 ? one : what)} picked, kept as the rule:";
        _done.IsEnabled = !pending;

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
            var part = Part(s, c);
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
    }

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
        var expect = _part is { } part && _store.State.Choosing is { } c ? Selectors.Picked(part, c.Selects, rule) : null;
        _store.Dispatch(s => s.Choosing is { } now ? Choose.Rule(s, s.Picked, rule, expect, now.Offered) : s);
    }
}
