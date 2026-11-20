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
        var what = selector.Selects == SelectorOf.Edges ? "edges" : "faces";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        // Of: any solid or sketch the node can see, as every input's list has them: a node, a named node or an item of a
        // group or a list, what the if or the loop it is in works on, a function's input.
        var options = Sources(node, ValueKind.Part, [ValueKind.Sketch]);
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
            PlaceholderText = "Choose a solid or a sketch…",
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == selected)
            {
                return;
            }

            // The maker chose the shape, so what the rule selects of it now is what the selector remembers; a node is
            // named in the same undo step if the row must name it (D1).
            if (chosen is { Node: { } target, Path: null })
            {
                _store.Dispatch(s => Commands.SelectOf(s, Registry, node.Id, parameter, target));
                return;
            }

            Argument? of = chosen is { Node: { } root, Path: { Count: > 0 } steps } ? new PathReference(new NodeReference(root), steps.ToSchematiqList()) : chosen.Make?.Invoke();
            if (of is not null)
            {
                var updated = selector with { Of = of, Expect = null };
                _store.Dispatch(s => s.Graph.Find(node.Id) is { } place && Selectors.With(place.Node, parameter, updated) is { } changed
                    ? Commands.SetArgument(s, node.Id, holder, changed.Arguments[holder], Registry)
                    : s);
            }
        };
        panel.Children.Add(Field("Of", combo, $"The solid or sketch whose {what} it selects. An operation that works on the selection works on this shape."));

        if (selector.Of is Missing gone)
        {
            // What it selected of was deleted (D2): said here with what it was, beside the place to choose another.
            var missing = Ui.Text($"Its shape is missing: {gone.Deleted} was deleted. It was {gone.Was}. Choose another to select of.", Tokens.TextSmall, Tokens.Error);
            missing.TextWrapping = TextWrapping.Wrap;
            missing.Name = $"Missing.{holder}.shape";
            panel.Children.Add(missing);
        }

        var shape = Selectors.ShapeOf(S, node.Id, selector.Of);
        panel.Children.Add(StepsEditor(node, parameter, selector, shape));
        Remembered(panel, node, parameter, selector, shape);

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
    /// Made by <see cref="Selectors.Make(AppState, NodeId, SelectorOf, SelectorSteps?, Argument)"/>, the one way there is.
    /// </summary>
    private Control NewSelector(Node node, SelectorOf of)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        var needs = Ui.Text($"Needs a solid or a sketch to select {what} of.", Tokens.TextSmall, Tokens.Error);
        needs.Name = "Count.steps";
        panel.Children.Add(needs);
        var options = Sources(node, ValueKind.Part, [ValueKind.Sketch]);
        var combo = new ComboBox
        {
            ItemsSource = options, HorizontalAlignment = HorizontalAlignment.Stretch, Name = "Source.select.shape", PlaceholderText = "Choose a solid or a sketch…",
        };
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
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, "select", Selectors.Make(s, node.Id, of, SelectorSteps.All, shape), Registry));
            }
        };
        panel.Children.Add(Field("Of", combo, $"The solid or sketch whose {what} it selects."));
        return panel;
    }

    /// <summary>
    /// What a selector selected when it was made, where that isn't what it selects now, or isn't recorded (D6): said,
    /// with "Remember this selection", which accepts what it selects now so that it warns only if that changes again.
    /// Nothing is shown where the two agree, or where what it selects now can't be worked out (the steps say why).
    /// </summary>
    private void Remembered(StackPanel panel, Node node, string? parameter, Selector selector, ModelShape? shape)
    {
        if (shape is null || selector.Steps is not { } steps || Selectors.ExpectOf(shape, selector.Selects, steps) is not { } now || Equals(now, selector.Expect))
        {
            return;
        }

        var name = parameter ?? "steps";
        var what = selector.Selects == SelectorOf.Edges ? "edges" : "faces";
        var (words, colour) = selector.Expect switch
        {
            null => ($"What these {what} were when the selector was made isn't recorded, so it can't warn if they change.", Tokens.Warning),
            var expect when expect.Differences(now, what) is { } difference => (difference, Tokens.Warning),
            _ => ("Not exactly what it selected when it was made, though near enough not to warn.", Tokens.Muted),
        };
        var note = Ui.Text(words, Tokens.TextSmall, colour);
        note.TextWrapping = TextWrapping.Wrap;
        note.Name = $"Remembered.{name}";
        panel.Children.Add(note);

        var remember = Ui.Button("Remember this selection", () => _store.Dispatch(s => Commands.Remember(s, node.Id, parameter)));
        remember.Name = $"Remember.{name}";
        remember.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(remember, "Accept what the selector selects now, so it warns only if it changes again.");
        panel.Children.Add(remember);
    }

    /// <summary>
    /// A selector's steps, edited step by step with a live count (C14: the wizard): what they select and how many; each
    /// step in words with a button to remove it; a list of steps to add, each with what it would leave; and the steps
    /// as the assistants and the C# export write them, for typing one the list doesn't offer. Steps are data: the text
    /// is read into steps and never stored. Every edit remembers anew what is selected, since the maker meant the new
    /// selection. With no rule yet (D7) it says so, and choosing a step, or all of them, is choosing a rule.
    /// </summary>
    private Control StepsEditor(Node node, string? parameter, Selector selector, ModelShape? shape)
    {
        var of = selector.Selects;
        var what = of == SelectorOf.Edges ? "edges" : "faces";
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

            try
            {
                return SelectorSearch.Selected(shape, of, candidate).Length;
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
        else if (shape is null)
        {
            (summary, colour) = (selector.Of is Missing ? "It has no shape to select of." : "The shape it selects of isn't worked out yet.", Tokens.Muted);
        }
        else
        {
            (summary, colour) = Count(steps) switch
            {
                null => ("These steps can't be applied to the shape.", Tokens.Error),
                0 => ($"Selects no {what}.", Tokens.Error),
                1 => ($"Selects 1 {what[..^1]}.", Tokens.Text),
                var n => ($"Selects {n} {what}.", Tokens.Text),
            };
        }

        var count = Ui.Text(summary, Tokens.TextBody, colour, FontWeight.SemiBold);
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
                // Choosing a rule: all of them is the plainest, to narrow with the steps below.
                var all = Ui.Button($"All {what}", () => Set(SelectorSteps.All));
                all.Name = $"All.{name}";
                all.HorizontalAlignment = HorizontalAlignment.Left;
                ToolTip.SetTip(all, $"Start from every one of the shape's {what}, then add steps to narrow them.");
                panel.Children.Add(all);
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
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.Add(remove);
                line.Children.Add(Ui.Text($"{i + 1}. {Selectors.Describe(start.Steps[i])}"));
                ToolTip.SetTip(line, "." + start.Steps[i].Text);
                panel.Children.Add(line);
            }

            // Steps to add, with how many each would leave; none that would leave nothing.
            var candidates = Candidates(of).Select(c => new StepChoice(c, Count(start.Then(c)))).Where(c => c.Count is null or > 0).ToList();
            var add = new ComboBox
            {
                ItemsSource = candidates, PlaceholderText = steps is null ? "Choose a first step…" : "Add a step…", HorizontalAlignment = HorizontalAlignment.Stretch,
                Name = $"AddStep.{name}",
            };
            add.SelectionChanged += (_, _) =>
            {
                if (add.SelectedItem is StepChoice chosen)
                {
                    Set(start.Then(chosen.Step));
                }
            };
            panel.Children.Add(add);
        }

        // The steps as text, as the assistants' tools and the C# export write them: for typing a step the list doesn't
        // offer (the second group of five). Read into steps, which are what is stored; "unset" is no rule.
        var text = steps?.ToString() ?? "";
        var box = new TextBox
        {
            Text = text, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = Tokens.TextSmall, Name = $"StepsText.{name}",
            PlaceholderText = steps is null ? "(no rule yet)" : $"(all {what})",
        };
        ToolTip.SetTip(box, $"The steps as the assistants and the C# export write them, such as .ParallelTo(Axis.Z). Type {Selectors.Unset} for no rule.");
        var problem = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        problem.TextWrapping = TextWrapping.Wrap;
        problem.IsVisible = false;
        Ui.OnCommit(box, () =>
        {
            var typed = (box.Text ?? "").Trim();
            problem.IsVisible = false;
            if (typed == text)
            {
                return; // as it was: an empty box under no rule stays no rule, never "all"
            }

            if (typed == Selectors.Unset)
            {
                Set(null);
                return;
            }

            try
            {
                Set(SelectorSteps.Parse(typed));
            }
            catch (SelectorException e)
            {
                problem.Text = e.Message;
                problem.IsVisible = true;
            }
        });
        panel.Children.Add(box);
        panel.Children.Add(problem);
        return panel;
    }

    /// <summary>A step the wizard offers, with how many it would leave.</summary>
    private sealed record StepChoice(SelectorStep Step, int? Count)
    {
        public override string ToString() => Count is { } n ? $"{Selectors.Describe(Step)}  (→ {n})" : Selectors.Describe(Step);
    }

    private static IEnumerable<SelectorStep> Candidates(SelectorOf of)
    {
        if (of == SelectorOf.Edges)
        {
            yield return new TypeStep(GeomType.Line);
            yield return new TypeStep(GeomType.Circle);
        }
        else
        {
            yield return new TypeStep(GeomType.Plane);
            yield return new TypeStep(GeomType.Cylinder);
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

        var size = of == SelectorOf.Edges ? ShapeKey.Length : ShapeKey.Area;
        yield return GroupStep.ByMeasure(size, -1);
        yield return GroupStep.ByMeasure(size, 0);
        yield return GroupStep.ByMeasure(ShapeKey.Radius, -1);
        yield return GroupStep.ByMeasure(ShapeKey.Radius, 0);
    }
}
