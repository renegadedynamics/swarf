using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>An inline selector's own inputs (C14): which solid it selects from, and its steps.</summary>
    private Control SelectorEditor(Node node, Parameter p, Call call)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Margin = new Thickness(Tokens.SpaceM, Tokens.SpaceXs, 0, 0) };
        if (Selectors.OfOperation(call.Operation) is not { } of)
        {
            panel.Children.Add(Ui.Text($"Unknown selector \"{call.Operation}\".", Tokens.TextSmall, Tokens.Error));
            return panel;
        }

        var options = Sources(node, ValueKind.Part, [ValueKind.Sketch]).Where(o => o.Path is null && o.Is is null).ToList();
        var current = call.Arguments.TryGetValue("shape", out var a) ? a : null;
        var selected = current switch
        {
            Above => options.FirstOrDefault(o => o.Make is not null),
            NodeReference rr => options.FirstOrDefault(o => o.Node == rr.Node),
            _ => null,
        };
        var combo = new ComboBox { ItemsSource = options, SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"Source.{p.Name}.shape" };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == selected)
            {
                return;
            }

            // Name a node first if it needs a name (C7), then point the selector at it, as one undo step.
            _store.Dispatch(s =>
            {
                var graph = chosen.Node is { } target ? s.Graph.EnsureNamed(target, Commands.OperationOf(s.Graph, Registry, s.Graph[target].Operation)?.NameStem ?? "node") : s.Graph;
                Argument shape = chosen.Node is { } t ? new NodeReference(t) : chosen.Make!()!;
                var changed = graph[node.Id].WithArgument(p.Name, call with { Arguments = call.Arguments.SetItem("shape", shape) });
                return Commands.Edit(s, graph.Replace(changed));
            });
        };
        panel.Children.Add(Field("Of", combo, "The solid it selects from."));

        var input = current is null ? null : Shown.SolidOf(S, node.Id, current);
        panel.Children.Add(StepsEditor(node, p.Name, call.Arguments, of, input));

        var inspecting = S.Inspecting == p.Name;
        var show = new ToggleButton
        {
            IsChecked = inspecting, Name = $"Show.{p.Name}", Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                Children = { Icons.Create(Icons.Search, 14), Ui.Text(inspecting ? "Showing what it selects" : "Show what it selects") },
            },
        };
        show.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.Inspect(s, show.IsChecked == true ? p.Name : null));
        panel.Children.Add(show);

        var border = new Border { Child = panel, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(Tokens.SpaceS, 0, 0, 0) };
        return border.Token(Border.BorderBrushProperty, Tokens.Border);
    }

    /// <summary>
    /// A selector's steps, edited step by step with a live count (C14: the wizard): each step in words with a button
    /// to remove it, a list of steps to add, each with what it would leave, and the steps' text for typing them.
    /// Every edit re-remembers the fingerprint, since the user meant the new selection.
    /// </summary>
    private Control StepsEditor(Node node, string? parameter, IReadOnlyDictionary<string, Argument> arguments, SelectorOf of, (NodeId Node, ModelShape Part)? input)
    {
        var what = of == SelectorOf.Edges ? "edges" : "faces";
        var name = parameter ?? "steps";
        var steps = Selectors.StepsOf(arguments);
        var text = arguments.TryGetValue("steps", out var a) && a is Literal { Value: TextValue t } ? t.Text : "";
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        void Set(SelectorSteps changed) => _store.Dispatch(s =>
            Commands.SetSteps(s, node.Id, parameter, changed, input is { } i ? Selectors.FingerprintOf(i.Part, of, changed) : ""));

        int? Count(SelectorSteps candidate)
        {
            if (input is not { } i)
            {
                return null;
            }

            try
            {
                return SelectorSearch.Selected(i.Part, of, candidate).Length;
            }
            catch (SelectorException)
            {
                return null;
            }
        }

        // The live count.
        string summary;
        var colour = Tokens.Text;
        if (steps is null)
        {
            (summary, colour) = ("These steps can't be read; see the text below.", Tokens.Error);
        }
        else if (input is null)
        {
            (summary, colour) = ("The solid it selects from isn't worked out yet.", Tokens.Muted);
        }
        else
        {
            (summary, colour) = Count(steps) switch
            {
                null => ("These steps can't be applied to the solid.", Tokens.Error),
                0 => ($"Selects no {what}.", Tokens.Error),
                1 => ($"Selects 1 {what[..^1]}.", Tokens.Text),
                var n => ($"Selects {n} {what}.", Tokens.Text),
            };
        }

        var count = Ui.Text(summary, Tokens.TextBody, colour, FontWeight.SemiBold);
        count.Name = $"Count.{name}";
        panel.Children.Add(count);

        // The steps, each removable.
        if (steps is { Numbers: { } numbers })
        {
            var by = Ui.Text($"By number: {what} {string.Join(", ", numbers)}. After a change above, the numbers can mean other {what}.", Tokens.TextSmall, Tokens.Warning);
            by.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(by);
        }
        else if (steps is not null)
        {
            if (steps.Steps.Count == 0)
            {
                panel.Children.Add(Ui.Text($"No steps: all {what}.", Tokens.TextSmall, Tokens.Muted));
            }

            for (var i = 0; i < steps.Steps.Count; i++)
            {
                var at = i;
                var line = new DockPanel();
                var remove = Ui.IconButton(Icons.X, "Remove this step", () => Set(SelectorSteps.Of(steps.Steps.Where((_, j) => j != at))), $"Remove.{name}.{i + 1}");
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.Add(remove);
                line.Children.Add(Ui.Text($"{i + 1}. {Selectors.Describe(steps.Steps[i])}"));
                ToolTip.SetTip(line, steps.Steps[i].ToString());
                panel.Children.Add(line);
            }

            // Steps to add, with how many each would leave; none that would leave nothing.
            var candidates = Candidates(of).Select(c => new StepChoice(c, Count(steps.Then(c)))).Where(c => c.Count is null or > 0).ToList();
            var add = new ComboBox
            {
                ItemsSource = candidates, PlaceholderText = "Add a step…", HorizontalAlignment = HorizontalAlignment.Stretch, Name = $"AddStep.{name}",
            };
            add.SelectionChanged += (_, _) =>
            {
                if (add.SelectedItem is StepChoice chosen)
                {
                    Set(steps.Then(chosen.Step));
                }
            };
            panel.Children.Add(add);
        }

        // The steps' text: Kerf's selector language, as the C# reads.
        var box = new TextBox
        {
            Text = text, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = Tokens.TextSmall, Name = $"StepsText.{name}",
            PlaceholderText = $"(all {what})",
        };
        var problem = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        problem.TextWrapping = TextWrapping.Wrap;
        problem.IsVisible = false;
        Ui.OnCommit(box, () =>
        {
            try
            {
                var parsed = SelectorSteps.Parse(box.Text);
                problem.IsVisible = false;
                if (parsed.ToString() != text)
                {
                    Set(parsed);
                }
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
    private sealed record StepChoice(Selector.Step Step, int? Count)
    {
        public override string ToString() => Count is { } n ? $"{Selectors.Describe(Step)}  (→ {n})" : Selectors.Describe(Step);
    }

    private static IEnumerable<Selector.Step> Candidates(SelectorOf of)
    {
        if (of == SelectorOf.Edges)
        {
            yield return new Selector.OfGeomType(GeomType.Line);
            yield return new Selector.OfGeomType(GeomType.Circle);
        }
        else
        {
            yield return new Selector.OfGeomType(GeomType.Plane);
            yield return new Selector.OfGeomType(GeomType.Cylinder);
        }

        foreach (var axis in new[] { Axis.Z, Axis.X, Axis.Y })
        {
            yield return new Selector.ParallelTo(axis);
        }

        foreach (var axis in new[] { Axis.Z, Axis.X, Axis.Y })
        {
            yield return new Selector.GroupByAxis(axis, -1);
            yield return new Selector.GroupByAxis(axis, 0);
        }

        var size = of == SelectorOf.Edges ? ShapeKey.Length : ShapeKey.Area;
        yield return new Selector.GroupByKey(size, -1);
        yield return new Selector.GroupByKey(size, 0);
        yield return new Selector.GroupByKey(ShapeKey.Radius, -1);
        yield return new Selector.GroupByKey(ShapeKey.Radius, 0);
    }
}
