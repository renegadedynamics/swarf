using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>
    /// A selector's editor (C14; D4 to D7 of docs/format-4.md), for one written into an input (straight in, or as a
    /// plane moved along its normal) and for an Edges or a Faces node's own: the shape it selects <b>of</b>; its steps,
    /// with what they select and how many; what it selected when made, where that differs or isn't recorded, with
    /// "Remember this selection"; and, for one in an input, "Show what it selects". Each thing that is wrong with it is
    /// said here as well as on the node: a shape that was deleted, no rule chosen yet, a rule that selects nothing.
    /// </summary>
    /// <param name="node">The node the selector is written in.</param>
    /// <param name="parameter">The input it is written into; null for a selector node's own.</param>
    /// <param name="selector">The selector.</param>
    private Control SelectorEditor(Node node, string? parameter, Selector selector)
    {
        var holder = parameter ?? "select";
        var what = selector.Selects == Selects.Edges ? "edges" : "faces";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        // Of: any solid or sketch the node can see, as every input's list has them: a node, a named node or an item of a
        // group or a list, what the if or the loop it is in works on, a function's input. For a Fillet, a Chamfer, a
        // Shell and a Draft, which reshape the solid their selection is of, solids only: a sketch there would be the
        // node's error, so it isn't offered, and the list says why it is shorter.
        var input = parameter is null ? null : Commands.OperationOf(S.Graph, Registry, node.Operation)?.Parameter(parameter);
        var solidsOnly = !Selectors.Takes(S.Graph, Registry, node, input, ValueKind.Sketch);
        // A Joint frame's are of one of its assembly's parts, and only those are offered.
        var parts = input is { OfPart: true };
        var options = Sources(node, parts ? ValueKind.Placed : ValueKind.Part, solidsOnly ? [] : [ValueKind.Sketch]);
        var selected = selector.Of switch
        {
            NodeReference r => options.FirstOrDefault(o => o.Node == r.Node && o.Path is null),
            PathReference { Root: NodeReference r } path => options.FirstOrDefault(o => o.Node == r.Node && o.Path is { } steps && steps.SequenceEqual(path.Steps)),
            Input => options.FirstOrDefault(o => Equals(o.Is, selector.Of)),
            _ => null,
        };
        var combo = new ComboBox
        {
            ItemsSource = options, SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Source.{holder}.shape",
            PlaceholderText = parts ? "Choose a part…" : solidsOnly ? "Choose a solid…" : "Choose a solid or a sketch…",
        };
        Named(combo, $"{Label(node, parameter)}: the {(parts ? "part" : solidsOnly ? "solid" : "solid or sketch")} it selects {what} of");
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == selected)
            {
                return;
            }

            // The maker chose the shape: it is another selector now, owed what its rule selects of that shape by the
            // graph this makes (D6); a node is named in the same undo step if the row must name it (D1).
            if (chosen is { Node: { } target, Path: null })
            {
                _store.Dispatch(s => Commands.SelectOf(s, Registry, node.Id, parameter, target));
                return;
            }

            Argument? of = chosen is { Node: { } root, Path: { Count: > 0 } steps } ? new PathReference(new NodeReference(root), steps.ToSchematiqList()) : chosen.Make?.Invoke();
            if (of is not null)
            {
                // Of another shape, from the selector as the state the change is made to holds it: steps picked in the view
                // since this editor was built are kept, never written back over by the ones it showed then.
                _store.Dispatch(s => s.Graph.Find(node.Id) is { } place && Selectors.In(place.Node, parameter) is { } now &&
                                     Selectors.With(place.Node, parameter, Selectors.OfAnother(now, of)) is { } changed
                    ? Commands.SetArgument(s, node.Id, holder, changed.Arguments[holder], Registry)
                    : s);
            }
        };
        panel.Children.Add(Field("Of", combo, parts ? $"The part of this assembly whose {what} it selects, as that part is drawn." : solidsOnly
            ? $"The solid whose {what} it selects, which is the solid this node works on. To work on another solid, choose it here."
            : $"The solid or sketch whose {what} it selects. An operation that works on the selection works on this shape."));

        if (selector.Of is Missing gone)
        {
            // What it selected of was deleted (D2): said here, once, beside the place to choose another.
            var missing = Ui.Text(Gone(gone, "Its shape") + " Choose another to select of.", Tokens.TextSmall, Tokens.Error);
            missing.TextWrapping = TextWrapping.Wrap;
            missing.Name = $"Missing.{holder}.shape";
            panel.Children.Add(missing);
        }

        // What it selects is what the graph's own evaluation said it gave (in a loop's body, the last pass's): the
        // editor never works a selector out a second time and risks another answer.
        var selection = Selectors.Selection(S, node.Id, parameter);
        panel.Children.Add(StepsEditor(node, parameter, selector, selection));
        if (selector.Of is not Missing)
        {
            // Picking in the view (D7), with a rule or without: with one, the picks begin as what it selects now, so an
            // edge forgotten can be added; the rules above stay, for those who prefer them. Where nothing can be picked
            // (a shape no node's result, as a function's input is), why is said in its place.
            var choosing = S.Choosing is { } c && c.Node == node.Id && c.Parameter == parameter;
            var cannot = choosing ? null : Choose.CannotStart(S, node.Id, parameter);
            var choose = new Button
            {
                Name = $"Choose.{holder}", Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS), IsEnabled = !choosing && cannot is null,
                HorizontalAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                    Children = { Icons.Create(Icons.MousePointerClick, 14), Ui.Text(choosing ? $"Choosing in the view…" : "Choose in the view") },
                },
            };
            ToolTip.SetTip(choose, cannot ?? (selector.Steps is null
                ? $"Pick the {what} on the solid in the view; Swarf keeps the rule they make"
                : $"Pick in the view, beginning with the {what} the rule selects now; Swarf keeps the rule the picks make"));
            Named(choose, $"{Label(node, parameter)}: choose the {what} in the view");
            choose.Click += (_, _) => Ui.Run(() => _store.Dispatch(s => Choose.Start(s, Registry, node.Id, parameter)));
            panel.Children.Add(choose);
            if (cannot is not null)
            {
                var why = Ui.Text(cannot, Tokens.TextSmall, Tokens.Muted);
                why.TextWrapping = TextWrapping.Wrap;
                why.Name = $"Choose.{holder}.why";
                panel.Children.Add(why);
            }
        }

        Remembered(panel, node, parameter, selector, selection);

        if (parameter is null)
        {
            return panel; // a selector node's own selection is its result, which the view shows already
        }

        var inspecting = S.Inspecting == parameter;
        var show = new ToggleButton
        {
            IsChecked = inspecting, Name = $"Show.{parameter}", Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                Children = { Icons.Create(Icons.Search, 14), Ui.Text(inspecting ? "Showing what it selects" : "Show what it selects") },
            },
        };
        show.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.Inspect(s, show.IsChecked == true ? parameter : null));
        panel.Children.Add(show);

        panel.Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceXs, 0, 0);
        var border = new Border { Child = panel, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(Tokens.SpaceS, 0, 0, 0) };
        return border.Token(Border.BorderBrushProperty, Tokens.Border);
    }

    /// <summary>
    /// An Edges or a Faces node that holds no selector yet (there was no shape above it when it was made): it says what
    /// it needs, and choosing a shape makes its selector, of all that shape's edges or faces, to narrow step by step.
    /// Made by <see cref="Selectors.Make"/>, the one way there is.
    /// </summary>
    private Control NewSelector(Node node, Selects of)
    {
        var what = of == Selects.Edges ? "edges" : "faces";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        var needs = Ui.Text($"Needs a solid or a sketch to select {what} of.", Tokens.TextSmall, Tokens.Error);
        needs.Name = "Count.steps";
        panel.Children.Add(needs);
        var options = Sources(node, ValueKind.Part, [ValueKind.Sketch]);
        var combo = new ComboBox
        {
            ItemsSource = options, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "Source.select.shape", PlaceholderText = "Choose a solid or a sketch…",
        };
        Named(combo, $"{Label(node, null)}: the solid or sketch it selects {what} of");
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen)
            {
                return;
            }

            Argument? shape = chosen switch
            {
                { Node: { } root, Path: { Count: > 0 } steps } => new PathReference(new NodeReference(root), steps.ToSchematiqList()),
                { Node: { } target } => new NodeReference(target),
                _ => chosen.Make?.Invoke(),
            };
            if (shape is not null)
            {
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, "select", Selectors.Make(of, SelectorSteps.All, shape), Registry));
            }
        };
        panel.Children.Add(Field("Of", combo, $"The solid or sketch whose {what} it selects."));
        return panel;
    }

    /// <summary>
    /// "Remember this selection", where the selector warns: what it selects now is unlike what it selected when made,
    /// or nothing is remembered though the graph has settled (D6). The one button that accepts it, beside the
    /// selector it is about, with the reason beside it where it can't be pressed. Where what it selects is as it was
    /// made but for a harmless change (a box made taller moves its top edges up), nothing is said and nothing is asked
    /// of the maker: the selector is doing its job. While the answer is on its way, nothing is said either.
    /// </summary>
    private void Remembered(StackPanel panel, Node node, string? parameter, Selector selector, Value? selection)
    {
        // Only what this selector says of itself: a warning carried with its shape from above (raised to travel) is another
        // node's to remember. A step's changed selection is carried under a code of its own, but a model edge's is carried
        // as swarf.selection-changed, so the code alone can't tell (C14, C24).
        if (selection is not SelectionValue { NoRule: false } selected ||
            selected.Warnings.FirstOrDefault(w => w.RaisedAt is null && w.Code is Core.Operations.BuiltIn.SelectionChanged or Core.Operations.BuiltIn.NotRemembered
                                                      or Core.Operations.BuiltIn.SelectionNotChecked) is not { } warning)
        {
            return;
        }

        var name = parameter ?? "steps";
        // A note (not checked yet) is quieter than a warning, never in a warning's colour (C14, C24).
        var note = Ui.Text(warning.Message, Tokens.TextSmall, warning.Note ? Tokens.Muted : Tokens.Warning);
        note.TextWrapping = TextWrapping.Wrap;
        note.Name = $"Remembered.{name}";
        panel.Children.Add(note);

        // A step above suppressed (D2, "Suppress"): still offered, as a maker may mean it, but said for what it is.
        var above = HandingOn.SuppressedAbove(S.Graph, node.Id) is { } root ? Telling.Name(S.Graph, root) : null;
        var took = selector.Selects != Selects.Places ? null : selected.Now?.Among is not null ? "Remember this one" : selected.Now?.Types is ["meetings"] ? "Remember this place"
            : selected.Now?.Types is [Expectation.FrameKind] ? "Remember this frame" : "Remember where it starts";
        var words = (took ?? "Remember this selection") + (above is null ? "" : $", of the model without {above}");
        var remember = Ui.Button(words, () => _store.Dispatch(s => Commands.Remember(s, node.Id, parameter)));
        remember.Name = $"Remember.{name}";
        remember.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(remember, took is not null
            ? above is null ? "Accept it as it is now, so the node warns only if it changes again."
                : $"{above} is suppressed, so this is of the model without it. Remembered now, switching {above} back on will warn if it then differs."
            : above is null
            ? "Accept what the selector selects now, so it warns only if it changes again."
            : $"{above} is suppressed, so this is what the selector selects of the model without it. Remembered now, switching {above} back on will warn, as what it selects then differs.");
        Named(remember, $"{Label(node, parameter)}: {char.ToLowerInvariant(words[0])}{words[1..]}");
        panel.Children.Add(remember);
        if (Commands.RememberedFrom(S, node.Id, parameter) is { } from)
        {
            // Inside a loop or a function: which pass or call it remembers for, as each remembers its own (C14).
            var whence = Ui.Text($"It remembers what it {(took is null ? "selects" : "takes")} {from}; each pass and call remembers its own.", Tokens.TextSmall, Tokens.Muted);
            whence.TextWrapping = TextWrapping.Wrap;
            whence.Name = $"Remember.{name}.from";
            panel.Children.Add(whence);
        }

        if (Commands.CanRemember(S, node.Id, parameter) is { } why)
        {
            // Unavailable, and it says why beside it, as an action that needs a result does.
            remember.IsEnabled = false;
            var reason = Ui.Text(why, Tokens.TextSmall, Tokens.Muted);
            reason.TextWrapping = TextWrapping.Wrap;
            reason.Name = $"Remember.{name}.why";
            panel.Children.Add(reason);
        }
    }

    // What became of something an input used, said once: "Its shape is missing: post was deleted." Where the input was
    // more than the deleted node's name (a path into it), that is said too: "…: it was parts[0], and parts was deleted."
    private static string Gone(Missing gone, string what) =>
        gone.Was == gone.Deleted ? $"{what} is missing: {gone.Deleted} {gone.Gone}." : $"{what} is missing: it was {gone.Was}, and {gone.Deleted} {gone.Gone}.";

    // What a selector's controls are called for assistive technology: the node and the input it is written in.
    private string Label(Node node, string? parameter) =>
        parameter is null or SelectorPlace.Taken
            ? node.Name ?? Tree.Label(S.Graph, node.Id)
            : $"{node.Name ?? Tree.Label(S.Graph, node.Id)}'s {Commands.OperationOf(S.Graph, Registry, node.Operation)?.Parameter(parameter)?.DisplayName.ToLowerInvariant() ?? parameter}";

    // A control's name for assistive technology (a screen reader reads it where a sighted maker reads the label beside
    // it or the picture on it).
    private static T Named<T>(T control, string name) where T : Control
    {
        Avalonia.Automation.AutomationProperties.SetName(control, Ui.Spoken(name));
        return control;
    }

    // The steps a maker typed that couldn't be read, with what was wrong, by the selector they were typed for: kept
    // across rebuilds (a result arriving, a selector filled) until the maker mends the text or gives it up.
    private readonly Dictionary<(NodeId Node, string Name), (string Typed, string Problem, string For)> _typed = [];

    /// <summary>
    /// A selector's steps, edited step by step with a live count (C14: the wizard): what they select and how many; each
    /// step in words with a button to remove it; a list of steps to add, each with what it would leave; and the steps
    /// as the assistants write them, for typing one the list doesn't offer. Steps are data: the text is read into steps
    /// and never stored. A rule changed is another selector, owed what it selects by the graph the edit makes, since
    /// the maker meant the new selection. With no rule yet (D7) it says so, and choosing a step, or all of them, is
    /// choosing a rule.
    /// </summary>
    private Control StepsEditor(Node node, string? parameter, Selector selector, Value? selection)
    {
        // The shape the selector was given, for counting what a step added would leave.
        var shape = (selection as SelectionValue)?.Of;
        var of = selector.Selects;
        var what = of == Selects.Edges ? "edges" : "faces";
        var name = parameter ?? "steps";
        var steps = selector.Steps;
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        void Set(SelectorSteps? changed) => _store.Dispatch(s => Commands.SetSteps(s, node.Id, parameter, changed));

        int? Count(SelectorSteps candidate)
        {
            if (shape is null)
            {
                return null;
            }

            // A made-by step whose node can't be named counts nothing here: the graph says why.
            if (candidate.Steps.Any(step => step is MadeByStep { Node: NodeReference maker } && (Selectors.Naming(S, maker.Node, of) is not ({ } result, null) ||
                                                                                                !ReferenceEquals(Shown.ShapeOf(result), shape))))
            {
                return null;
            }

            try
            {
                return Selectors.Count(shape, of, candidate, selector.Of);
            }
            catch (SelectorException)
            {
                return null;
            }
        }

        // What it selects, with the count.
        string summary;
        var colour = Tokens.Text;
        if (steps is null)
        {
            (summary, colour) = ($"No {what} chosen yet: pick them in the view, or choose a rule here.", Tokens.Warning);
        }
        else
        {
            (summary, colour) = selection switch
            {
                _ when selector.Of is Missing => ("It has no shape to select of.", Tokens.Muted),
                null => ("Being worked out…", Tokens.Muted),
                SelectionValue { Count: 1 } => ($"Selects 1 {what[..^1]}.", Tokens.Text),
                SelectionValue chosen => ($"Selects {chosen.Count} {what}.", Tokens.Text),
                ErrorValue { IsNotRun: true } => ("The shape it selects of failed, so nothing is selected.", Tokens.Muted),
                ErrorValue { Code: "swarf.selects-nothing" } => ($"Selects no {what}.", Tokens.Error),
                ErrorValue failed => (failed.Message, Tokens.Error),
                _ => ("These steps can't be applied to the shape.", Tokens.Error),
            };
        }

        var count = Ui.Text(summary, Tokens.TextBody, colour, FontWeight.SemiBold).Note(); // the selector's help (C26)
        count.TextWrapping = TextWrapping.Wrap;
        count.Name = $"Count.{name}";
        panel.Children.Add(count);

        // The steps, each removable.
        if (steps is { Numbers: { } numbers })
        {
            var by = Ui.Text($"By number: {what} {string.Join(", ", numbers)}. After a change above, the numbers can mean other {what}.", Tokens.TextSmall, Tokens.Warning);
            by.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(by);
        }
        else
        {
            if (steps is null)
            {
                // Choosing a rule (D7): none is chosen for the maker; the operation's rules are offered, each with what it
                // would select of the shape ("Outer top edges · 4"), all of them last, to narrow with the steps below.
                var parameterOf = parameter is null ? null : Commands.OperationOf(S.Graph, Registry, node.Operation)?.Parameter(parameter);
                var offered = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs, Name = $"Suggested.{name}" };
                var n = 0;
                foreach (var rule in Selectors.Suggestions(parameterOf, of, selector.Of))
                {
                    var selects = shape is null ? null : Selectors.Count(shape, of, rule, selector.Of);
                    if (selects is 0)
                    {
                        continue; // a rule that would select nothing here isn't offered
                    }

                    var words = Selectors.Describe(rule, of, S.Graph);
                    var label = (char.ToUpperInvariant(words[0]) + words[1..]) + (selects is { } k ? $" · {k}" : "");
                    var chosen = rule;
                    var offer = Ui.Button(label, () => Set(chosen));
                    offer.Name = rule.Steps.Count == 0 ? $"All.{name}" : $"Suggestion.{name}.{++n}";
                    ToolTip.SetTip(offer, rule.Steps.Count == 0
                        ? $"Start from every one of the shape's {what}, then add steps to narrow them."
                        : $"Choose this rule: {Selectors.Text(S.Graph, node.Id, rule)}");
                    Named(offer, $"{Label(node, parameter)}: choose {words}");
                    offered.Children.Add(offer);
                }

                panel.Children.Add(offered);
            }
            else if (steps.Steps.Count == 0)
            {
                panel.Children.Add(Ui.Text($"No steps: all {what}.", Tokens.TextSmall, Tokens.Muted));
            }

            // With no rule yet, a step added is the first of a rule that starts from them all.
            var start = steps ?? SelectorSteps.All;
            for (var i = 0; i < start.Steps.Count; i++)
            {
                var at = i;
                var line = new DockPanel();
                var remove = Ui.IconButton(Icons.X, "Remove this step", () => Set(SelectorSteps.Of(start.Steps.Where((_, j) => j != at))), $"Remove.{name}.{i + 1}");
                Named(remove, $"Remove step {i + 1}: {Selectors.Describe(start.Steps[i], S.Graph)}");
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.Add(remove);
                line.Children.Add(Ui.Text($"{i + 1}. {Selectors.Describe(start.Steps[i], S.Graph)}"));
                ToolTip.SetTip(line, Selectors.Text(S.Graph, node.Id, SelectorSteps.Of([start.Steps[i]])));
                panel.Children.Add(line);
            }

            // Steps to add, with how many each would leave; none that would leave nothing.
            // Made by the selector's own shape's node is offered only where the graph will give it (F14), judged as the
            // evaluator judges it, on the very shape counted here.
            var nameable = selector.Of is NodeReference own && shape is not null && Selectors.Naming(S, own.Node, of) is ({ } ownResult, null) &&
                           ReferenceEquals(Shown.ShapeOf(ownResult), shape);
            var candidates = Candidates(of, nameable ? selector.Of : null).Select(c => new StepChoice(c, Count(start.Then(c)), Selectors.Describe(c, S.Graph))).Where(c => c.Count is null or > 0).ToList();
            var add = new ComboBox
            {
                ItemsSource = candidates, PlaceholderText = steps is null ? "Choose a first step…" : "Add a step…", HorizontalAlignment = HorizontalAlignment.Stretch,
                Name = $"AddStep.{name}",
            };
            Named(add, $"{Label(node, parameter)}: add a step");
            add.SelectionChanged += (_, _) =>
            {
                if (add.SelectedItem is StepChoice chosen)
                {
                    Set(start.Then(chosen.Step));
                }
            };
            panel.Children.Add(add);
        }

        // The steps as text, as the assistants' tools write them: for typing a step the list doesn't offer (the second
        // group of five, or a group a loop's pass chooses). Read into steps, which are what is stored, by the rule the
        // tools read by (Selectors.Read): "unset", in any case, is no rule.
        var text = steps is null ? "" : Selectors.Text(S.Graph, node.Id, steps);
        var key = (node.Id, name);
        // Text typed that couldn't be read stays, with what was wrong, until it is mended or given up: a rebuild (a
        // result arriving) must not throw away what the maker is in the middle of. Steps changed some other way end it.
        if (_typed.TryGetValue(key, out var kept) && kept.For != text)
        {
            _typed.Remove(key);
        }

        foreach (var other in _typed.Keys.Where(k => k.Node != node.Id).ToList())
        {
            _typed.Remove(other);
        }

        var unread = _typed.TryGetValue(key, out var held) ? held : ((string Typed, string Problem, string For)?)null;
        var box = new TextBox
        {
            Text = unread?.Typed ?? text, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = Tokens.TextSmall, Name = $"StepsText.{name}",
            PlaceholderText = steps is null ? "(no rule yet)" : $"(all {what})",
        };
        Named(box, $"{Label(node, parameter)}: its steps, as text");
        ToolTip.SetTip(box, $"The steps as the assistants write them, such as .ParallelTo(Axis.Z). The C# export writes the same, except {what} picked by number, " +
                            $"which it writes as .Where((_, i) => i is 3 or 7).ToShapeList(). Type {Selectors.Unset} for no rule.");
        var problem = Ui.Text(unread?.Problem ?? "", Tokens.TextSmall, Tokens.Error);
        problem.TextWrapping = TextWrapping.Wrap;
        problem.IsVisible = unread is not null;
        problem.Name = $"StepsText.{name}.problem";
        Ui.OnCommit(box, () =>
        {
            var typed = (box.Text ?? "").Trim();
            problem.IsVisible = false;
            _typed.Remove(key);
            if (typed == text)
            {
                return; // as it was (or given up): an empty box under no rule stays no rule, never "all"
            }

            try
            {
                // A group's place that isn't a number is read as the tools read one, from this node: what the box shows
                // (it is written by the same rule) reads back.
                var read = Selectors.Read(typed, (written, given) => Assist.ArgumentText.StepArgument(S.Graph, written, given, node.Id, node.Arguments.GetValueOrDefault(parameter ?? "select")));
                Set(read);
            }
            catch (Exception e) when (e is SelectorException or Assist.AssistException)
            {
                var said = e is SelectorException refused ? InWords.In(refused.Carrying.Message, S.Graph.Settings) : e.Message;
                _typed[key] = (typed, said, text);
                problem.Text = said;
                problem.IsVisible = true;
            }
        });
        panel.Children.Add(box);
        panel.Children.Add(problem);
        return panel;
    }

    /// <summary>A step the wizard offers, with how many it would leave.</summary>
    private sealed record StepChoice(SelectorStep Step, int? Count, string Words)
    {
        public override string ToString() => Count is { } n ? $"{Words}  (→ {n})" : Words;
    }

    // The steps offered to add. What the selector's own shape's operation made comes first, where that shape is a node
    // (F14): the one rule that names no place or size; its count says whether that node made any.
    private static IEnumerable<SelectorStep> Candidates(Selects of, Argument? shape)
    {
        if (shape is NodeReference)
        {
            yield return new MadeByStep(shape with { }); // its own object, never the shape's: traversals tell them apart by reference
        }

        if (of == Selects.Edges)
        {
            yield return new TypeStep(GeometryKind.Line);
            yield return new TypeStep(GeometryKind.Circle);
        }
        else
        {
            yield return new TypeStep(GeometryKind.Plane);
            yield return new TypeStep(GeometryKind.Cylinder);
        }

        foreach (var axis in new[] { "Z", "X", "Y" })
        {
            yield return new ParallelStep(SelectorStep.Axis(axis));
        }

        foreach (var axis in new[] { "Z", "X", "Y" })
        {
            yield return GroupStep.AlongAxis(SelectorStep.Axis(axis), -1);
            yield return GroupStep.AlongAxis(SelectorStep.Axis(axis), 0);
        }

        var size = of == Selects.Edges ? ShapeKey.Length : ShapeKey.Area;
        yield return GroupStep.ByMeasure(size, -1);
        yield return GroupStep.ByMeasure(size, 0);
        yield return GroupStep.ByMeasure(ShapeKey.Radius, -1);
        yield return GroupStep.ByMeasure(ShapeKey.Radius, 0);
    }
}
