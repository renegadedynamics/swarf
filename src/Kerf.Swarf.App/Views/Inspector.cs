using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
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

/// <summary>
/// The inspector (vision.md): the selected node's parameters at the top, the properties of its result underneath, in
/// one panel, since selecting a node selects both. Every edit is a command, so it can be undone. An input that isn't a
/// number doesn't change anything and says why; a number out of range is applied and the node shows the error loudly.
/// </summary>
public sealed partial class Inspector : UserControl
{
    private readonly AppStore _store;
    private readonly StackPanel _parameters = new() { Spacing = Tokens.SpaceS };
    private readonly StackPanel _properties = new() { Spacing = Tokens.SpaceXs };
    private readonly StackPanel _panels;

    /// <summary>Opens a page of the user guide, by its path under the guide (MainView.OpenGuideAsync).</summary>
    public Action<string>? OpenGuide { get; set; }

    /// <summary>Frames the view on the selected node's problem's places (ModelView.FrameProblem).</summary>
    public Action? FrameProblem { get; set; }

    /// <summary>Report a problem… (MainView.ReportAProblem), offered under a fault, Swarf's own or a bug in Kerf, and never
    /// under a refusal (C23, <see cref="FaultCodes"/>).</summary>
    public Action? ReportProblem { get; set; }

    /// <summary>Shows a handle that is shown only when asked for (a Hole's Depth) in the view, its box open to type it: the
    /// node and the parameter. The view's (<see cref="ModelView.AskHandle"/>).</summary>
    public Action<NodeId, string>? AskHandle { get; set; }

    /// <summary>A place's mention is hovered (its number, as Problems.PlacesOf numbers them), or none: the view shows it.</summary>
    public Action<int?>? HoverPlace { get; set; }

    /// <summary>Shows a place's mention as hovered, as its mark in the view is (null: none).</summary>
    public void HighlightPlace(int? index)
    {
        for (var i = 0; i < _placeRows.Count; i++)
        {
            if ((int)_placeRows[i].Tag! == index)
            {
                _placeRows[i].Token(Border.BackgroundProperty, Tokens.Hover);
            }
            else
            {
                _placeRows[i].Background = Brushes.Transparent;
            }

            _placeRows[i].Classes.Set("hovered", (int)_placeRows[i].Tag! == index); // for tests
        }
    }

    // Each place's row, by its number in Problems.PlacesOf (the list the view numbers its marks by, so a row and its mark
    // are the same place); the places, and how many of them have rows; and whether Kerf's words are folded away, kept
    // while Swarf runs.
    private readonly List<Border> _placeRows = [];

    // The nodes whose More options the maker opened: each node's own, closed for any other, kept while Swarf runs so it
    // stays open for its node as the inspector is built again.
    private readonly HashSet<NodeId> _moreOpen = [];

    // How sure the result's figures are: one for every node, so it stays open or closed as the maker goes from node to node.
    private readonly HowSureView _howSure;
    private IReadOnlyList<(Place Place, ProblemKind Kind)> _places = [];
    private readonly HashSet<int> _placed = [];
    private static bool s_kerfFolded;

    /// <summary>
    /// Asks first where a removal changes what others use, then makes it (MainView.AskThenApplyAsync): given what it
    /// would do, from a state, and the removal. Without it (a view made alone), the removal is made at once, and what it
    /// changed is said afterwards.
    /// </summary>
    public Action<Func<AppState, Deletion?>, Func<AppState, AppState>>? AskFirst { get; set; }

    /// <param name="store">The app's state.</param>
    /// <param name="measures">The view's measuring, shown above the picks (none: a view made alone shows none).</param>
    /// <param name="bodies">The view's list of bodies, under the measuring (none: a view made alone shows none).</param>
    /// <summary>The window's keys as the maker reads them, for the tooltips here that name a key: built again whenever
    /// they change.</summary>
    public KeyNames Keys
    {
        get => _keyNames;
        set
        {
            _keyNames.Changed -= ShowKeys;
            _keyNames = value;
            value.Changed += ShowKeys;
            ShowKeys();
        }
    }

    private KeyNames _keyNames = KeyNames.Swarfs;

    // The Suppressed switch shown now, whose tooltip names its key: named again when the keys change, never rebuilt
    // (that would take a box being typed in away from under the maker).
    private CheckBox? _suppressedBox;

    private static string SuppressedTip(KeyNames keys) =>
        $"The model is worked out without it, as if it were deleted, keeping every value it has.{keys.Bracketed("node.suppress-toggle")}";

    private void ShowKeys()
    {
        if (_suppressedBox is { } box)
        {
            ToolTip.SetTip(box, SuppressedTip(Keys));
        }
    }

    public Inspector(AppStore store, ViewMeasures? measures = null, Control? bodies = null)
    {
        _store = store;
        Picks = new PicksPanel(store);
        _howSure = new HowSureView(store, "Property", "of the result's figures");
        var panels = _panels = new StackPanel
        {
            Margin = new Thickness(Tokens.SpaceM),
            Spacing = Tokens.SpaceL,
            Children = { Picks, _parameters, _properties },
        };
        if (bodies is not null)
        {
            panels.Children.Insert(0, bodies);
        }

        if (measures is not null)
        {
            panels.Children.Insert(0, new MeasurePanel(measures, () => ReportProblem, store));
        }

        Content = new ScrollViewer
        {
            Content = panels,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        store.Changed += (before, after) =>
        {
            // Again when an evaluation finishes too: the steps editor's counts depend on the solid above; and when the app's
            // tables change (a row kept as the maker's own, or forgotten), which the sizes offered and the row's buttons show.
            if (!ReferenceEquals(before.Graph, after.Graph) || before.Selection != after.Selection || before.Inspecting != after.Inspecting ||
                (before.Choosing is null) != (after.Choosing is null) || (before.Evaluating && !after.Evaluating) || !ReferenceEquals(before.Library, after.Library))
            {
                BuildParameters();
            }

            // And when a fine volume lands (Volumes), or a loft's report, so a figure shown as working is shown.
            if (!ReferenceEquals(before.Results, after.Results) || before.Selected != after.Selected || !ReferenceEquals(before.Graph, after.Graph) ||
                before.VolumesLanded != after.VolumesLanded || before.LoftsLanded != after.LoftsLanded)
            {
                BuildProperties();
            }
        };
        BuildParameters();
        BuildProperties();
    }

    /// <summary>How it looks (<see cref="PanelLook"/>): applied at once, building nothing again.</summary>
    internal PanelLook Look
    {
        get => GetValue(FieldPanel.LookProperty);
        set
        {
            SetValue(FieldPanel.LookProperty, value);
            _parameters.Spacing = value.Compact ? Tokens.SpaceXs : Tokens.SpaceS;
            _properties.Spacing = value.Compact ? 2 : Tokens.SpaceXs;
            _panels.Spacing = value.Compact ? Tokens.SpaceS : Tokens.SpaceL;
            _panels.Margin = new Thickness(value.Compact ? Tokens.SpaceS : Tokens.SpaceM);
            Resources.MergedDictionaries.Remove(_compact);
            if (value.Compact)
            {
                Resources.MergedDictionaries.Add(_compact);
            }
        }
    }

    // Fluent's own sizes for its controls, made smaller within the inspector alone: the values of its compact density.
    private readonly ResourceDictionary _compact = new()
    {
        ["TextControlThemeMinHeight"] = 24.0,
        ["TextControlThemePadding"] = new Thickness(6, 4, 6, 0),
        ["ComboBoxMinHeight"] = 24.0,
        ["ComboBoxPadding"] = new Thickness(8, 1, 0, 1),
    };

    /// <summary>Opens the menu of how the inspector looks, at the button given (MainView).</summary>
    public Action<Control>? LookMenu { get; set; }

    // The node whose explanations were opened one at a time: another's start put away.
    private NodeId? _explaining;

    private AppState S => _store.State;
    private Registry Registry => _store.Registry;

    /// <summary>What was picked in the view, and what to do with it.</summary>
    public PicksPanel Picks { get; }

    // ----- Parameters

    private void BuildParameters()
    {
        // Rebuilding replaces the editors; if one had the focus, give it to its replacement so Tab keeps working.
        var focused = (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control)?.Name;
        if (_focusing is { } wanted && S.Selected == wanted.Node)
        {
            focused = $"Edit.{wanted.Parameter}"; // asked for (FocusParameter): the box it names, once it is built
        }

        _focusing = null;
        if (_explaining != S.Selected)
        {
            _explaining = S.Selected;
            Look.Opened.Clear();
        }

        _parameters.Children.Clear();
        if (S.SelectedNode is not { } node)
        {
            _parameters.Children.Add(Ui.Text(Tree.Nodes(S).Count == 0 ? $"Add a node to start: {Ui.Keys("Ctrl+K")}, or the button above." : "Select a node to see its parameters.", colour: Tokens.Muted));
            _parameters.Children.Add(DocumentSettings());
            return;
        }

        var op = Commands.OperationOf(S.Graph, Registry, node.Operation);
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };
        if (op is not null && Icons.Has(op.Icon))
        {
            title.Children.Add(Icons.Create(op.Icon, 18));
        }

        var called = Ui.Text($"{op?.DisplayName ?? node.Operation}", Tokens.TextTitle, weight: FontWeight.SemiBold);
        title.Children.Add(called);
        var label = Ui.Text(Tree.Label(S.Graph, node.Id), Tokens.TextSmall, Tokens.Muted);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Name = "NodeLabel";
        title.Children.Add(label);
        if (op is not null && OpenGuide is { } open)
        {
            // The operation's page in the user guide: everything about it, with a picture (F1 does the same).
            var help = Ui.IconButton(Icons.CircleHelp, $"{op.DisplayName} in the guide", () => open(Guide.OperationPage(op)), "OperationHelp", keys: "F1");
            help.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(help);
        }

        var heading = new DockPanel();
        if (LookMenu is { } menu)
        {
            Button? look = null;
            look = Ui.IconButton(Icons.SlidersHorizontal, "How the inspector looks", () => menu(look!), "InspectorLook", help: "explanations and spacing");
            look.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(look, Dock.Right);
            heading.Children.Add(look);
        }

        heading.Children.Add(title);
        _parameters.Children.Add(heading);
        // Inside a loop or a function, or a loop or a call itself: which instance is shown, the others a click away, and
        // remembering every one under a loop or a call (C14, the code review's MUST 1).
        if (!S.Selection.Several && Instances(node) is { } instances)
        {
            _parameters.Children.Add(instances);
        }

        // With several selected, the values they all share are shown once, written to all (Sharing).
        var shared = S.Selection.Several ? Sharing.Of(S, Registry).ToDictionary(v => v.Parameter.Name, StringComparer.Ordinal) : [];
        if (S.Selection.Several)
        {
            _parameters.Children.Add(SeveralSelected(node, shared.Values));
        }

        if (op is null)
        {
            _parameters.Children.Add(Ui.Text($"Swarf doesn't know the operation \"{node.Operation}\".", colour: Tokens.Error));
            return;
        }

        if (op.Documentation.Length > 0)
        {
            var doc = Ui.Text(op.Documentation, Tokens.TextSmall, Tokens.Muted);
            doc.TextWrapping = TextWrapping.Wrap;
            doc.Name = "OperationMeaning";
            FieldPanel.Explain(called, doc);
            _parameters.Children.Add(doc);
        }

        if (node.ByAssistant)
        {
            // The assistant's node, not yet looked over (C21): say so, with a way to accept it as it is.
            var note = Ui.Text("Added or changed by an assistant. Editing it accepts it too.", Tokens.TextSmall, Tokens.Accent);
            note.TextWrapping = TextWrapping.Wrap;
            note.VerticalAlignment = VerticalAlignment.Center;
            var accept = Ui.Button("Accept", () => _store.Dispatch(s => Commands.Accept(s, node.Id)));
            accept.Name = "Accept";
            DockPanel.SetDock(accept, Dock.Right);
            _parameters.Children.Add(new DockPanel { Children = { accept, note } });
        }

        // Suppressed (D2, "Suppress"): the switch for a whole step of the model, and what it is now, said beside it. Its
        // values below are still shown and edited, so it comes back as it was, or as they were changed to.
        if (HandingOn.CanSuppress(S.Graph, node.Id))
        {
            var suppressed = new CheckBox { IsChecked = node.Suppressed, Content = Ui.Text("Suppressed"), Name = "Edit.suppressed" };
            ToolTip.SetTip(suppressed, SuppressedTip(Keys));
            _suppressedBox = suppressed;
            suppressed.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.Suppress(s, node.Id, suppressed.IsChecked == true));
            _parameters.Children.Add(suppressed);
            if (S.ResultOf(node.Id) is OffValue off)
            {
                var said = Suppressing.Words(S.Graph, node.Id, off) + (off.Passed is null
                    ? ": it hands nothing on, so what needs it is off with it."
                    : ": what uses it is handed what it worked on, and the view shows the model without it.");
                var note = Ui.Text(said, Tokens.TextSmall, Tokens.Muted);
                note.TextWrapping = TextWrapping.Wrap;
                note.Name = "OffNote";
                _parameters.Children.Add(note);
            }
        }

        if (op.Id is "value.number" or BuiltIn.ChoiceNode && S.Graph.Find(node.Id) is { Owners.Count: 0, Function: null })
        {
            // Only a top-level number or choice can be a parameter: it becomes an argument of the exported method (C8, D15).
            var parameter = new CheckBox { IsChecked = node.IsParameter, Content = Ui.Text("A parameter of the graph"), Name = "Edit.parameter" };
            ToolTip.SetTip(parameter, "Exported as an argument of the C# method, with this value as its default.");
            parameter.IsCheckedChanged += (_, _) => _store.Dispatch(s => Commands.SetParameter(s, node.Id, parameter.IsChecked == true));
            _parameters.Children.Add(parameter);
        }

        if (op.Id == Flow.Switch)
        {
            _parameters.Children.Add(Field("Cases", CasesEditor(node), "The nodes of the case whose name matches the value run; else the default's."));
        }

        if (op.Id.StartsWith(Function.Prefix, StringComparison.Ordinal))
        {
            var edit = Ui.Button("Edit the function", () => _store.Dispatch(s => Commands.EditFunction(s, op.Id)));
            edit.Name = "EditFunction";
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            _parameters.Children.Add(edit);
        }
        if (Commands.Swappable(op) is var (tool, target))
        {
            // A new Cut takes the node before as its tool and the solid before that as its target (D2 of
            // docs/format-4.md, rule 2): where that is the wrong way round, one press puts it right.
            var swap = Ui.Button($"Swap {op.Parameter(target)!.DisplayName.ToLowerInvariant()} and {op.Parameter(tool)!.DisplayName.ToLowerInvariant()}",
                                 () => _store.Dispatch(s => Commands.Swap(s, _store.Registry, node.Id)));
            swap.Name = "Swap";
            swap.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(swap, "Each takes what the other had. Only this node changes: what uses it still uses it.");
            _parameters.Children.Add(swap);
        }

        var selectorNode = Selectors.SelectedBy(op.Id);
        // Options kept out of the way (an Extrude's Taper): under More options while they hold their default, so a node
        // that doesn't use them looks as simple as it is; in their place once one is changed.
        var tucked = new StackPanel { Spacing = Tokens.SpaceS };
        foreach (var p in op.Parameters)
        {
            if (shared.TryGetValue(p.Name, out var all))
            {
                _parameters.Children.Add(Field(p.DisplayName, SharedEditor(node, all), p.Documentation));
                continue;
            }

            if (p.Tucked && op.Uses(p, node.Arguments) && p.IsDefault(node.Arguments.GetValueOrDefault(p.Name)))
            {
                tucked.Children.Add(Field(p.DisplayName, ParameterEditor(node, p), p.Documentation));
                continue;
            }

            if (node.Arguments.GetValueOrDefault(p.Name) is Missing gone && op.Uses(p, node.Arguments))
            {
                // What this input used was deleted (D2): said here with what it was, beside the place to give it something else.
                var note = Ui.Text(Gone(gone, p.DisplayName), Tokens.TextSmall, Tokens.Error);
                note.TextWrapping = TextWrapping.Wrap;
                note.Name = $"Missing.{p.Name}";
                _parameters.Children.Add(note);
            }


            if (selectorNode is { } of && p.Name == "select")
            {
                // An Edges or a Faces node is a named selector (D4): it holds one, edited here, and never a reference to
                // another node's selection, so there is no list of where it comes from.
                _parameters.Children.Add(Field(p.DisplayName,
                    node.Arguments.GetValueOrDefault(p.Name) is Selector own ? SelectorEditor(node, null, own) : NewSelector(node, of), p.Documentation));
            }
            else if (!op.Uses(p, node.Arguments))
            {
                continue; // not needed for this node's choice: a new solid has no target
            }
            else if (op.Id == "value.number" && p.Name == "kind")
            {
                continue; // beside the value's box, below
            }
            else if (op.Id == "value.number" && p.Name == "value" && op.Parameter("kind") is { } kindParameter)
            {
                // What a Number holds, beside its box (owner's ruling on #158): what a number typed there without a unit is.
                var kind = ChoiceEditor(kindParameter, node.Arguments.GetValueOrDefault("kind"),
                    choice => _store.Dispatch(s => Commands.SetArgument(s, node.Id, "kind", choice, _store.Registry)), "Edit.kind");
                kind.HorizontalAlignment = HorizontalAlignment.Left;
                kind.MinWidth = 96;
                kind.Part(kindParameter.DisplayName.ToLowerInvariant());
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Tokens.SpaceXs };
                var value = ParameterEditor(node, p);
                row.Children.Add(value);
                Grid.SetColumn(kind, 1);
                kind.VerticalAlignment = VerticalAlignment.Top;
                row.Children.Add(kind);
                _parameters.Children.Add(Field(p.DisplayName, row, p.Documentation + " " + kindParameter.Documentation));
            }
            else
            {
                _parameters.Children.Add(Field(p.DisplayName, ParameterEditor(node, p), p.Documentation));
            }
        }

        if (tucked.Children.Count > 0)
        {
            var more = new Expander
            {
                Header = Ui.Text("More options", Tokens.TextSmall, Tokens.Muted), Content = tucked, Name = "MoreOptions",
                HorizontalAlignment = HorizontalAlignment.Stretch, IsExpanded = _moreOpen.Contains(node.Id),
            };
            // Its name for assistive technology (C26), which its header, part of it, is labelled by, so the two read as one.
            Avalonia.Automation.AutomationProperties.SetName(more, "More options");
            more.TemplateApplied += (_, e) =>
            {
                if (e.NameScope.Find<Avalonia.Controls.Primitives.ToggleButton>("ExpanderHeader") is { } header)
                {
                    Avalonia.Automation.AutomationProperties.SetLabeledBy(header, more);
                }
            };
            // Kept open across rebuilds (an edit, a result arriving), as a maker who opened it is still using it.
            more.Expanded += (_, _) => _moreOpen.Add(node.Id);
            more.Collapsed += (_, _) => _moreOpen.Remove(node.Id);
            _parameters.Children.Add(more);
        }

        // What its own rule took, where that has changed (a curve's start, which meeting): said here, with the button that accepts it.
        if (node.Taken is { } taken)
        {
            Remembered(_parameters, node, SelectorPlace.Taken, taken, Selectors.Selection(S, node.Id, SelectorPlace.Taken));
        }

        // Sketch mode (part 3): drawing the sketch in the view, or finishing; from the sketch or any of its nodes. What's in
        // it, and how each part stands, is in the graph (docs/sketch-nodes.md), so the inspector lists none of it.
        if ((op.Id == Flow.Sketch ? node.Id : Tree.SketchOf(S.Graph, node.Id)) is { } sketchId)
        {
            var drawing = S.Sketching?.Node == sketchId;
            var draw = Ui.Button(drawing ? "Finish drawing" : "Draw in the view",
                                 () => _store.Dispatch(st => drawing ? SketchCommands.Exit(st) : SketchCommands.Enter(st, sketchId)), accent: !drawing);
            draw.Name = "SketchMode";
            draw.HorizontalAlignment = HorizontalAlignment.Left;
            _parameters.Children.Add(draw);
        }

        if (focused is not null && this.FindDescendantOfType<Control>(c => c.Name == focused) is { } again)
        {
            again.Focus();
        }

        Opening();
    }

    // A parameter's box asked to have the keyboard's focus (FocusParameter), given it when the inspector is next built.
    private (NodeId Node, string Parameter)? _focusing;

    /// <summary>Gives the keyboard's focus to the selected node's box for <paramref name="parameter"/> (a reference image's
    /// Distance, once its two points are picked), so the next thing typed is that; now where the box is there, else when the
    /// inspector is next built for the node.</summary>
    public void FocusParameter(string parameter)
    {
        if (this.FindDescendantOfType<Control>(c => c.Name == $"Edit.{parameter}") is { } box && box.Focus())
        {
            return;
        }

        _focusing = S.Selected is { } id ? (id, parameter) : null;
    }

    // A choice asked to be opened (OpenChoice), kept open across the rebuilds its node's own evaluation brings, until that
    // is done or another node is selected.
    private (NodeId Node, string Parameter)? _opening;

    /// <summary>Opens the selected node's choice of <paramref name="parameter"/> (a new Hole's size, after Hole here), with
    /// the keyboard's focus in it, so the next thing chosen is that; kept open while the node is first worked out.</summary>
    public void OpenChoice(string parameter)
    {
        _opening = S.Selected is { } id ? (id, parameter) : null;
        Opening();
    }

    private void Opening()
    {
        if (_opening is not { } o)
        {
            return;
        }

        if (S.Selected != o.Node)
        {
            _opening = null;
            return;
        }

        if (this.FindDescendantOfType<ComboBox>(c => c.Name == $"Edit.{o.Parameter}") is { } choice)
        {
            choice.Focus();
            choice.IsDropDownOpen = true;
        }

        if (!S.Evaluating)
        {
            _opening = null;
        }
    }

    /// <summary>Runs <paramref name="commit"/> on Enter and when the box loses the focus.</summary>
    private Control ParameterEditor(Node node, Parameter p)
    {
        var argument = node.Arguments.TryGetValue(p.Name, out var a) ? a : null;
        switch (p.Kind)
        {
            // A Choice node's own options; any other choice offers its options and the Choice nodes that can drive it (D15).
            case ValueKind.Choice when node.Operation == BuiltIn.ChoiceNode:
                return ChoiceNodeEditor(node, p, argument);
            case ValueKind.Choice:
                return DrivenChoiceEditor(node, p, argument);
            case ValueKind.Number:
                return ExpressionEditor(node, p, argument);
            case ValueKind.Plane or ValueKind.Axis:
                return PlaneEditor(node, p, argument); // D10 of docs/format-4.md
            case ValueKind.File:
                return FileEditor(node, p); // D19
            case ValueKind.Boolean when p.Condition:
                return ExpressionEditor(node, p, argument); // a condition: yes, no, or worked out (docs/expressions.md, part 2)
            case ValueKind.Number or ValueKind.Vector or ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.Edges or ValueKind.Faces
                or ValueKind.Boolean or ValueKind.Any or ValueKind.Mesh or ValueKind.Surface
                or ValueKind.List or ValueKind.Group:
                return SourcedEditor(node, p, argument);
            default:
            {
                var text = argument is Literal { Value: TextValue t } ? t.Text : (p.Default as TextValue)?.Text ?? "";
                var box = new TextBox { Text = text, Name = $"Edit.{p.Name}" };
                void Commit() => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(new TextValue(box.Text ?? ""))));
                if (p.Default is TextValue { Text: var usual } && usual.Contains('\n', StringComparison.Ordinal))
                {
                    // Text of many lines (a sketch's drawing): Enter is a new line; leaving the box, or
                    // Ctrl+Enter, keeps it.
                    (box.AcceptsReturn, box.TextWrapping, box.MinHeight, box.MaxHeight) = (true, TextWrapping.NoWrap, 120, 320);
                    box.FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace");
                    box.LostFocus += (_, _) => Commit();
                    box.AddHandler(KeyDownEvent, (_, e) =>
                    {
                        if (e.Key == Key.Enter && Ui.Ctrl(e))
                        {
                            Commit();
                            e.Handled = true;
                        }
                    }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                }
                else
                {
                    Ui.OnCommit(box, Commit);
                }

                return box;
            }
        }
    }

    /// <summary>A switch's cases (C8): each with a button to remove it, and a box to add one. The default stays.</summary>
    private Control CasesEditor(Node node)
    {
        // Removing a case changes what the switch gives for its value, and takes away what used its nodes: asked first.
        void Remove(string block)
        {
            Func<AppState, AppState> apply = s => Commands.RemoveBlock(s, node.Id, block, _store.Registry);
            if (AskFirst is { } ask)
            {
                ask(s => Deleting.PlanCase(s.Graph, _store.Registry, node.Id, block), apply);
            }
            else
            {
                _store.Dispatch(apply);
            }
        }

        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        foreach (var block in node.Blocks.Where(b => b.Name.StartsWith(Flow.CasePrefix, StringComparison.Ordinal)))
        {
            var key = block.Name[Flow.CasePrefix.Length..];
            var line = new DockPanel();
            var remove = Ui.IconButton(Icons.X, $"Remove the case {key} and its nodes", () => Remove(block.Name), $"RemoveCase.{key}");
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.Add(remove);
            line.Children.Add(Ui.Text(key).Also(t => t.VerticalAlignment = VerticalAlignment.Center));
            panel.Children.Add(line);
        }

        var box = new TextBox { PlaceholderText = "A new case's value", Name = "Edit.case" }.Named("A new case's value", help: "Enter, or Add, adds it");
        void Add()
        {
            var key = box.Text?.Trim() ?? "";
            if (key.Length > 0)
            {
                _store.Dispatch(s => Commands.AddCase(s, node.Id, key));
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Add();
                e.Handled = true;
            }
        };
        var add = Ui.Button("Add", Add);
        add.Name = "AddCase";
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = Tokens.SpaceXs };
        grid.Children.Add(box);
        Grid.SetColumn(add, 1);
        grid.Children.Add(add);
        panel.Children.Add(grid);
        return panel;
    }

    // A place, in the document's unit; and a direction, which has none.
    private string At(Kerf.Geometry.Point3D p) => S.Graph.Settings.Show(new VectorValue(p.X, p.Y, p.Z));

    private static string Along(Kerf.Geometry.Direction3D d) =>
        $"({NumberValue.Format(Math.Round(d.X, 4) + 0.0)}, {NumberValue.Format(Math.Round(d.Y, 4) + 0.0)}, {NumberValue.Format(Math.Round(d.Z, 4) + 0.0)})";

    private static string Describe(ValueKind kind) => kind switch
    {
        ValueKind.Part => "a solid",
        ValueKind.Sketch => "a sketch",
        ValueKind.Curve => "a curve",
        ValueKind.Surface => "a surface",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Vector => "a vector",
        ValueKind.Boolean => "yes or no",
        ValueKind.List => "a list",
        ValueKind.Group => "a group",
        ValueKind.Assembly => "an assembly",
        ValueKind.Placed => "a part of an assembly",
        ValueKind.JointFrame => "a joint's frame",
        ValueKind.Joint => "a joint",
        ValueKind.Any => "a value",
        _ => "a number",
    };

    /// <summary>
    /// A number parameter's one box (docs/expressions.md, decision 5): a number, a name, or an expression of them, typed as
    /// text; what it comes to shown beneath when it isn't a plain number; a mistake said there, in red, and nothing changed
    /// until it reads. A number keeps the unit it was typed in (D8 of docs/format-4.md); a bare number is given one as it is
    /// typed, by <see cref="Expressions.Parse"/>'s rule: in a length, the document's unit. A number on its own may have a
    /// decimal comma (2,5).
    /// </summary>
    private Control ExpressionEditor(Node node, Parameter p, Argument? argument)
    {
        var current = argument ?? (p.Default is { } d ? new Literal(d) : null);
        var plain = current is Literal { Value: NumberValue } literal ? literal : null;
        // What a bare number typed here is: the parameter's kind, or for a Number node, the kind it says it holds; for
        // a parameter of any kind, a plain number.
        var unit = Typing.FieldKind(node, p);
        // A number shows bare with its unit beside the box only when that unit is the one a bare number typed here would
        // get: of the field's kind, in the document's unit for a length. Anything else shows in full ("30°", "1.5 in"), so
        // typing over it, or leaving the box, can't change what it is unseen. Every figure is shown, so it reads back
        // the same.
        var bareUnit = unit switch { Dimension.Length => S.Graph.Settings.Length, Dimension.Angle => NumberUnit.Degree, _ => null };
        var beside = plain is not null && unit is { } field && ((NumberValue)plain.Value).Dimension == field && plain.Written.Unit == bareUnit;
        var shown = beside ? Expressions.Exact(plain!.Written.Number) : current is null ? "" : Expressions.Write(S.Graph, node.Id, current);
        var box = new TextBox
        {
            Text = shown, Name = $"Edit.{p.Name}", MinWidth = 80, PlaceholderText = "a number, a name, or a sum: width / 2",
        };
        if (beside)
        {
            var suffix = plain!.Written.Unit is { } its ? its.Written.Trim() : "";
            box.InnerRightContent = Ui.Text(suffix, Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Thickness(0, 0, Tokens.SpaceS, 0));
        }

        var message = Ui.Text("", Tokens.TextSmall, Tokens.Error);
        message.TextWrapping = TextWrapping.Wrap;
        message.Name = $"Problem.{p.Name}";
        var comes = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        comes.Name = $"Comes.{p.Name}";
        // What the box can't read is said under it, is its help while it shows, and is heard at once (C26).
        About(message, box);
        void Show(string? problem) => Say(message, problem);
        comes.Note(); // what it comes to is the box's help too

        // What it comes to, when that isn't plain from the box: a name's value, a sum's.
        if (plain is null && current is not null and not Literal)
        {
            var value = Expressions.Value(S, current);
            comes.Text = value switch { null => "= … (worked out as it runs)", ErrorValue e => "", _ => $"= {S.Graph.Settings.Show(value)}" };
            Show(value is ErrorValue failed ? failed.In(S.Graph.Settings.Length).Message : null);
        }
        else
        {
            comes.IsVisible = false;
            Show(plain is not null ? InWords.In(p.Check(plain.Value), S.Graph.Settings) : null);
            // A value whose handle snaps to named positions (a placement's slides): which it is at, and that it is a figure.
            if (plain is not null && p.Grips is not null && Handles.For(S, _store.Registry).FirstOrDefault(h => h.Node == node.Id && h.Parameter.Name == p.Name) is { } handle &&
                Handles.Positions(handle, ((NumberValue)plain.Value).Number) is { } positions)
            {
                comes.Text = positions;
                comes.TextWrapping = TextWrapping.Wrap;
                comes.IsVisible = true;
            }
        }

        Ui.OnCommit(box, () =>
        {
            // A box left as it was shown changes nothing: leaving it mustn't make an undo step, or read what's there anew.
            if ((box.Text ?? "") == shown)
            {
                return;
            }

            // Emptied where left out means driven (a line pattern's spacing, C20): taken out, so the sketch's solve sets it. And
            // where it may be left out (a picture's Distance): not given again.
            if ((p.EmptyIsDriven || p.Optional) && string.IsNullOrWhiteSpace(box.Text))
            {
                if (current is not null)
                {
                    _store.Dispatch(st => Commands.SetArgument(st, node.Id, p.Name, null, _store.Registry));
                }

                return;
            }

            // Read as sketch mode reads a dimension typed in the view (Typing): one path for both.
            var parsed = Typing.Read(S.Graph, node, p, box.Text ?? "");
            if (parsed.Argument is not { } typed)
            {
                var hint = node.Operation == "value.number" ? " Or change the Number's kind." : "";
                Show($"\"{box.Text}\" can't be read: {parsed.Problem} {p.DisplayName} is still {(current is null ? "unset" : Expressions.Write(S.Graph, node.Id, current))}.{hint}");
                return;
            }

            // Compared as a value, with its typed unit, never as text, which rounds: 0.0313 in isn't 0.03125 in.
            if (current is null || argument is null || !Literals.Same(typed, current))
            {
                _store.Dispatch(st => Commands.SetArgument(st, node.Id, p.Name, typed, _store.Registry));
            }
        });
        var editor = new StackPanel { Spacing = 2, Children = { box, comes, message } };
        // A value whose handle is shown only when asked for (a Hole's Depth, down inside the part): asked for here, as from
        // the palette and the node's menu, so it is reached by its parameter too.
        if (p.Grips is not null && Handles.Unavailable(S) is null &&
            Handles.For(S, _store.Registry, asked: p.Name).FirstOrDefault(h => h.Node == node.Id && h.Parameter.Name == p.Name && h.Grip.Asked && h.Unavailable is null) is { } asked)
        {
            var show = new Button
            {
                Name = $"InTheView.{p.Name}", Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS), HorizontalAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs,
                    Children = { Icons.Create(Icons.Move, 14), Ui.Text($"Change {asked.Name} in the view") },
                },
            };
            ToolTip.SetTip(show, $"Shows {asked.Name}'s handle in the view, to drag or type; Esc puts it away");
            Named(show, $"{Label(node, p.Name)}: change it in the view");
            show.Click += (_, _) => Ui.Run(() => AskHandle?.Invoke(node.Id, p.Name));
            editor.Children.Add(show);
        }

        return editor;
    }

    // ----- Properties of the result

    /// <summary>
    /// Which instance of a loop's or a function's body is shown, and the others reached (C14, the code review's MUST 1):
    /// "Showing pass 3 of 5 of again", with Show pass buttons; "As c2 calls it"; and, on a loop's or a call's own node,
    /// Remember every pass (or this call's selections), which says first what changed and asks before accepting it.
    /// </summary>
    private Control? Instances(Node node)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Name = "Instances" };
        var isLoop = Core.Graphs.Ways.IsLoop(node.Operation);
        var loop = isLoop ? node.Id
            : Core.Graphs.Ways.Container(S.Graph, node.Id) is { } c && S.Graph.Find(new NodeId(c)) is { Node: var l } && Core.Graphs.Ways.IsLoop(l.Operation) ? l.Id
            : (NodeId?)null;
        if (loop is { } id && S.Passes.TryGetValue(id, out var count) && count > 0)
        {
            var shown = Commands.ShownPass(S, id) ?? count - 1;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS };
            var words = Ui.Text($"Showing pass {shown + 1} of {count} of {Telling.Name(S.Graph, id)}", Tokens.TextSmall, Tokens.Muted);
            words.Name = "Instances.pass";
            words.VerticalAlignment = VerticalAlignment.Center;
            var before = Ui.Button("Show pass before", () => _store.Dispatch(st => Commands.ShowPass(st, id, -1)));
            before.Name = "Instances.previous";
            before.IsEnabled = shown > 0;
            var after = Ui.Button("Show pass after", () => _store.Dispatch(st => Commands.ShowPass(st, id, +1)));
            after.Name = "Instances.next";
            after.IsEnabled = shown < count - 1;
            row.Children.Add(words);
            row.Children.Add(before);
            row.Children.Add(after);
            panel.Children.Add(row);
        }
        else if (Core.Graphs.Ways.Container(S.Graph, node.Id) is { } f && S.Graph.Function(f) is { } function && S.ShownInstances.TryGetValue(function.Id, out var way))
        {
            var words = Ui.Text($"Showing {function.Name} {Core.Graphs.Ways.Named(S.Graph, way)}", Tokens.TextSmall, Tokens.Muted);
            words.Name = "Instances.call";
            panel.Children.Add(words);
        }

        var call = S.Graph.Function(node.Operation) is not null;
        if (isLoop || call)
        {
            var title = isLoop ? "Remember every pass" : "Remember this call's selections";
            var summary = Commands.RememberingUnder(S, node.Id);
            if (summary.Instances > 0)
            {
                var said = Ui.Text(summary.Words(S.Graph), Tokens.TextSmall, summary.Changed.Count > 0 ? Tokens.Warning : Tokens.Muted);
                said.TextWrapping = TextWrapping.Wrap;
                said.Name = "Instances.summary";
                var remember = Ui.Button(summary.Changed.Count == 0 ? title : $"{title}, the {summary.Changed.Count} changed too",
                    () => _store.Dispatch(st => Commands.RememberUnder(st, node.Id).State));
                remember.Name = "Instances.remember";
                remember.HorizontalAlignment = HorizontalAlignment.Left;
                panel.Children.Add(said);
                panel.Children.Add(remember);
            }
        }

        return panel.Children.Count == 0 ? null : panel;
    }

    private void BuildProperties()
    {
        _properties.Children.Clear();
        _placeRows.Clear();
        _placed.Clear();
        _places = Problems.PlacesOf(S.SelectedNode is { } selected ? S.ResultOf(selected.Id) : null);
        if (S.SelectedNode is not { } node)
        {
            return;
        }

        _properties.Children.Add(Ui.Rule());
        _properties.Children.Add(Ui.Text("Result", Tokens.TextBody, weight: FontWeight.SemiBold));
        switch (S.ResultOf(node.Id))
        {
            case null:
                _properties.Children.Add(Ui.Text("Working it out…", colour: Tokens.Muted));
                break;
            case ErrorValue e:
            {
                // The message first, then what to try, the places, Kerf's own words, and what it waits on (D17).
                var quiet = e.IsNotRun || e.Code == "swarf.not-taken";
                var cause = ProblemText.WaitingOn(S, node.Id);
                var root = Problems.RootOf(S, node.Id);
                // A node not run says what it waits on, by name: its input may only have not run either.
                var message = cause is not null ? $"Not run: waits on {cause}." : e.Message;
                Problem(message, quiet ? Tokens.Muted : Tokens.Error, "Result.error", e.Try, e.Where, e.Detail, e.DetailCountsGiven, ProblemKind.Error,
                        () => ProblemText.Of(S, node.Id, e), fault: FaultCodes.Of(e), waiting: cause is null || root is not { } goTo ? null : () =>
                        {
                            var waiting = Selectable($"{cause} failed, and nothing after a failure runs until it's fixed.", Tokens.TextSmall, Tokens.Text);
                            waiting.Name = "Result.waiting";
                            var go = Ui.Button($"Go to {cause}", () => _store.Dispatch(st => ProblemsPanel.Go(st, goTo)));
                            go.Name = "GoToCause";
                            go.HorizontalAlignment = HorizontalAlignment.Left;
                            ToolTip.SetTip(go, "Select the node that failed, and show its places in the view");
                            _properties.Children.Add(waiting);
                            _properties.Children.Add(go);
                        });

                // A size the document has no row for: the error's own remedy, a button away (D18).
                if (e.Code == BuiltIn.NoRow)
                {
                    AddMissingRows(node);
                }

                // Refused for want of time, not for anything in the model: the same again may work (C12).
                if (e.RanOutOfTime)
                {
                    var again = Ui.Button("Try again", () => _store.TryAgain());
                    again.Name = "TryAgain";
                    again.HorizontalAlignment = HorizontalAlignment.Left;
                    ToolTip.SetTip(again, "Work it out again as it is: with the computer quieter, it may finish in time");
                    _properties.Children.Add(again);
                }

                _properties.Children.Add(Property("Code", e.Code));
                Warnings(node, e); // what Kerf warned before it failed
                break;
            }

            case PartValue part:
                PartProperties(node, part);
                FiguresOf(part.Loft, () => part.Figures);
                Warnings(node, part);
                break;
            case SketchValue sketch:
            {
                var k = sketch.Sketch;
                _properties.Children.Add(Property("Area", $"{S.Graph.Settings.Area(k.Area)}"));
                AddHowSure(node, sketch);
                // An empty sketch (D11) has no size to give: nothing is drawn in it yet.
                // Its faces are flat, which Kerf always bounds; were one not (C32), the size is said unknown.
                _properties.Children.Add(Property("Size", Boxes.Of(k) is var boxed && boxed.Known is not { } b ? $"unknown: {InWords.In(boxed.Said, S.Graph.Settings)}"
                                                      : b.IsEmpty ? "nothing drawn yet" : S.Graph.Settings.Size(b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z) + Measured(boxed, S.Graph.Settings)));
                _properties.Children.Add(Property("Faces, edges", $"{k.Faces().Count}, {k.Edges().Count}"));
                Warnings(node, sketch);
                break;
            }

            case SurfaceValue surface:
            {
                // No volume: said, as a missing one would read as not worked out yet.
                var all = surface.Shown;
                _properties.Children.Add(Property("Area", $"{S.Graph.Settings.Area(surface.Area)}, of one side"));
                _properties.Children.Add(Property("Size", Boxes.Of(all) is var around && around.Known is not { } b ? $"unknown: {around.Said}"
                                                      : S.Graph.Settings.Size(b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z) + Measured(around, S.Graph.Settings)));
                _properties.Children.Add(Property("Faces, edges", $"{all.Faces().Count}, {all.Edges().Count}"));
                _properties.Children.Add(Property("Open boundary", S.Graph.Settings.Show(new NumberValue(surface.Boundary.Sum(e => e.Length), Dimension.Length))));
                _properties.Children.Add(Property("Volume", "none: a surface encloses nothing"));
                AddHowSure(node, surface);
                FiguresOf(surface.Loft, () => surface.Figures);
                Warnings(node, surface);
                break;
            }

            case CurveValue curve:
            {
                _properties.Children.Add(Property("Segments", curve.Segments.Count.ToString(CultureInfo.InvariantCulture)));
                _properties.Children.Add(Property("Length", S.Graph.Settings.Show(new NumberValue(curve.Length, Dimension.Length))));
                AddHowSure(node, curve);
                _properties.Children.Add(Property("Starts at", At(curve.Start)));
                _properties.Children.Add(Property("Ends at", At(curve.End)));
                _properties.Children.Add(Property("Closed", curve.Closed ? "yes" : "no"));
                FiguresOf(null, () => curve.Figures);
                Warnings(node, curve);
                break;
            }

            case AssemblyValue assembly:
                AssemblyProperties(node, assembly);
                Warnings(node, assembly);
                break;
            case BillValue bill:
                BillProperties(bill);
                Warnings(node, bill);
                break;
            case PlacedValue placed:
                _properties.Children.Add(Property("Shape", placed.From ?? S.Graph.Settings.Summary(placed.Shape)));
                if (placed.ByJoints)
                {
                    _properties.Children.Add(Property("Placed by", placed.By ?? "joints"));
                }

                if (placed.Placed is PartValue there)
                {
                    PartProperties(node, there); // as it stands, so its size is along the assembly's axes
                }
                else if (placed.Placed is AssemblyValue whole)
                {
                    PartsOf(whole);
                    HeldOf(whole);
                }

                Warnings(node, placed);
                break;
            case JointFrameValue frame:
                // Where the part is, as the view marks it.
                _properties.Children.Add(Property("On", frame.PartName ?? "no part"));
                _properties.Children.Add(Property("At", At(frame.Shown.Origin)));
                _properties.Children.Add(Property("Points along", Along(frame.Shown.ZDirection)));
                _properties.Children.Add(Property("Its X along", Along(frame.Shown.XDirection)));
                Warnings(node, frame);
                break;
            case JointValue joint:
                _properties.Children.Add(Property("Between", $"{joint.Move.PartName} and {joint.Against.PartName}"));
                if (joint.Places is { } places)
                {
                    _properties.Children.Add(Property("Places", places));
                }

                foreach (var figure in joint.Figures)
                {
                    _properties.Children.Add(Property(figure.Name, $"{(figure.Free ? "free, shown at " : "")}{S.Graph.Settings.Show(figure.Value)}"));
                }

                Warnings(node, joint);
                break;
            case GroupValue o:
                // A group's shape (Flow.ShapeOf), then its named nodes (C8), one level: a nested one shows its summary.
                _properties.Children.Add(Property("Shape", o.Shape switch
                {
                    null => "none: nothing in it makes one",
                    PartValue op => NodeText.Output(op),
                    var shape => S.Graph.Settings.Summary(shape),
                }));
                foreach (var (name, v) in o.Named.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    _properties.Children.Add(Property($".{name}", S.Graph.Settings.Show(v)));
                }

                Warnings(node, o);
                break;
            case ListValue l:
                _properties.Children.Add(Property("Items", S.Graph.Settings.Summary(l)));
                for (var i = 0; i < l.Items.Count && i < 50; i++)
                {
                    _properties.Children.Add(Property($"[{i}]", l.Items[i] is PartValue lp ? NodeText.Output(lp) : S.Graph.Settings.Summary(l.Items[i])));
                }

                Warnings(node, l);
                break;
            case var value:
                _properties.Children.Add(Property(value.Kind.ToString(), S.Graph.Settings.Show(value)));
                Warnings(node, value);
                break;
        }
    }

    /// <summary>Text that wraps and can be selected and copied: people paste errors into bug reports.</summary>
    private static SelectableTextBlock Selectable(string text, double size, string colour)
    {
        var block = new SelectableTextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        return block.Token(TextBlock.ForegroundProperty, colour);
    }

    /// <summary>
    /// One problem (D17): its message, beside its mark; what to try; the places it concerns, Kerf's named apart from what
    /// was only given, each hovered with its mark in the view, and a button to frame them; Kerf's own words, quietly,
    /// under a "Kerf" label that folds them away; and a button to copy the whole of it.
    /// </summary>
    private void Problem(string message, string colour, string name, string? tryThis, IReadOnlyList<Place> where, string? detail, bool countsGiven,
                         ProblemKind kind, Func<string> copy, bool fault, Action? waiting = null)
    {
        var text = Selectable(message, Tokens.TextBody, colour);
        text.Name = name;
        var icon = Icons.Create(Icons.CircleAlert, 16, colour);
        icon.Margin = new Thickness(0, 1, Tokens.SpaceS, 0);
        icon.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(icon, Dock.Left);
        _properties.Children.Add(new DockPanel { Children = { icon, text } });

        if (tryThis is not null)
        {
            var line = Selectable($"Try: {tryThis}", Tokens.TextSmall, Tokens.Text);
            line.Name = $"{name}.try";
            _properties.Children.Add(line);
        }

        var first = true;
        foreach (var group in Problems.Ordered(where).GroupBy(p => p.Source))
        {
            var places = group.ToList();
            var heading = Ui.Text($"{ProblemText.Heading(group.Key, kind)}:", Tokens.TextSmall, Tokens.Muted, FontWeight.SemiBold);
            heading.TextTrimming = TextTrimming.None;
            heading.TextWrapping = TextWrapping.Wrap;
            heading.Name = first ? $"{name}.where" : $"{name}.where.{group.Key}";
            heading.Margin = new Thickness(0, Tokens.SpaceXs, 0, 0);
            _properties.Children.Add(heading);
            first = false;
            foreach (var place in places)
            {
                _properties.Children.Add(PlaceRow(place, kind, $"{name}.place"));
            }
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            // Kerf's own words: quiet, and folded away on request (remembered while Swarf runs), never in the message's place.
            var words = Selectable(detail, Tokens.TextSmall, Tokens.Muted);
            words.Name = $"{name}.detail";
            words.Margin = new Thickness(Tokens.SpaceL, 0, 0, 0);
            words.IsVisible = !s_kerfFolded;
            var label = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 2,
                Children = { Icons.Create(s_kerfFolded ? Icons.ChevronRight : Icons.ChevronDown, 12, Tokens.Muted), Ui.Label(NodeText.DetailLabel(countsGiven)) },
            };
            // A fold: whether Kerf's words are open is its expand state.
            var toggle = new FoldButton
            {
                Content = label, Padding = new Thickness(0, 2), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Name = $"{name}.kerf",
                Classes = { "flat" }, IsExpanded = !s_kerfFolded,
            };
            ToolTip.SetTip(toggle, "Kerf's own words (the geometry library's): they can say more, such as the largest size that fits. Click to fold them away.");
            toggle.Click += (_, _) =>
            {
                s_kerfFolded = !s_kerfFolded;
                words.IsVisible = !s_kerfFolded;
                toggle.IsExpanded = !s_kerfFolded;
                label.Children[0] = Icons.Create(s_kerfFolded ? Icons.ChevronRight : Icons.ChevronDown, 12, Tokens.Muted);
            };
            _properties.Children.Add(toggle);
            _properties.Children.Add(words);
        }

        waiting?.Invoke(); // a "not run": what it waits on, last before the buttons
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, Tokens.SpaceXs, 0, 0) };
        if (where.Any(p => p.Shape is not null || p.At is not null) && FrameProblem is { } frame)
        {
            var show = SmallButton(Icons.Maximize, "Show on the model", frame, $"{name}.frame");
            ToolTip.SetTip(show, "Frame the view on these places");
            buttons.Children.Add(show);
        }

        var copyButton = SmallButton(Icons.FileText, "Copy", () => Ui.Observe(CopyAsync(copy())), $"{name}.copy");
        copyButton.TipBeyond("Copy all of it, Kerf's words and the code too, for a bug report", "Copy"); // help: what the name doesn't say
        buttons.Children.Add(copyButton);
        if (fault && ReportProblem is { } report)
        {
            // A fault, Swarf's or a bug in Kerf, is reported; a refusal is the model's, fixed in the model, so never here.
            var reportButton = SmallButton(Icons.CircleAlert, "Report a problem…", report, $"{name}.report");
            reportButton.TipBeyond("Gather the document, Swarf's log and the versions into a zip, shown to you first, and write the mail", "Report a problem…");
            buttons.Children.Add(reportButton);
        }

        _properties.Children.Add(buttons);
    }

    /// <summary>A place's row: a swatch drawn as its mark is (solid where Kerf named it, dashed where only given), its
    /// words, selectable; hovering it shows its mark in the view.</summary>
    private Border PlaceRow(Place place, ProblemKind kind, string name)
    {
        // Its number in the one list the view numbers its marks by: this very place, the first time it's given a row.
        var index = Enumerable.Range(0, _places.Count).FirstOrDefault(i => ReferenceEquals(_places[i].Place, place) && _places[i].Kind == kind && !_placed.Contains(i), -1);
        _placed.Add(index);
        var colour = kind == ProblemKind.Error ? Tokens.Error : kind == ProblemKind.Note ? Tokens.Muted : Tokens.Warning;
        Control swatch = place.Source is PlaceSource.Given or PlaceSource.WasSelected
            ? new StackPanel // dashed, as the view draws it, and quieter
            {
                Orientation = Orientation.Horizontal, Spacing = 3, Opacity = 0.7,
                Children = { new Border { Width = 5, Height = 3 }.Token(Border.BackgroundProperty, colour), new Border { Width = 5, Height = 3 }.Token(Border.BackgroundProperty, colour) },
            }
            : new Border { Width = 13, Height = 3 }.Token(Border.BackgroundProperty, colour);
        swatch.VerticalAlignment = VerticalAlignment.Top;
        swatch.Margin = new Thickness(0, 6, Tokens.SpaceS, 0);
        DockPanel.SetDock(swatch, Dock.Left);
        var words = Selectable(place.Description, Tokens.TextSmall, Tokens.Text);
        words.Name = $"{name}.{index}";
        var row = new Border
        {
            Child = new DockPanel { Children = { swatch, words } }, Padding = new Thickness(Tokens.SpaceXs, 1), CornerRadius = new CornerRadius(Tokens.RadiusS),
            Background = Brushes.Transparent, Name = $"Place.{index}", Tag = index,
        };
        ToolTip.SetTip(row, place.Source switch
        {
            PlaceSource.Given => "Given to the node: Kerf didn't say this one is at fault. Drawn dashed in the view.",
            PlaceSource.WasSelected => "Where the selection was when its selector was made. Drawn dashed in the view, at that point.",
            PlaceSource.NowSelected => "What the selector selects now in its place. Drawn solid in the view.",
            PlaceSource.Candidate => "One of the elements the change fits as well, so which was meant can't be told. Drawn solid in the view.",
            _ => "Named by Kerf. Drawn solid in the view.",
        });
        row.PointerEntered += (_, _) =>
        {
            HighlightPlace(index);
            HoverPlace?.Invoke(index >= 0 ? index : null);
        };
        row.PointerExited += (_, _) =>
        {
            HighlightPlace(null);
            HoverPlace?.Invoke(null);
        };
        _placeRows.Add(row);
        return row;
    }

    private static Button SmallButton(string icon, string text, Action click, string name)
    {
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { Icons.Create(icon, 12), Ui.Text(text, Tokens.TextSmall) } },
            Padding = new Thickness(8, 3), Margin = new Thickness(0, 0, Tokens.SpaceS, 0), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = name,
        };
        button.Click += (_, _) => click();
        return button;
    }

    private async Task CopyAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(InWords.Shown(text));
        }
    }

    /// <summary>The result's warnings (loud, not wrong).</summary>
    private void Warnings(Node node, Value value)
    {
        foreach (var warning in value.Warnings)
        {
            // A grave warning (a check that met a bug in Kerf) is shown as an error is, its node's result kept.
            Problem(NodeText.Counted(warning.Message, warning.Count), warning.Grave ? Tokens.Error : Tokens.Warning, warning.Grave ? "Result.graveWarning" : "Result.warning",
                    warning.Try, warning.Where, warning.Detail, false, warning.Note ? ProblemKind.Note : ProblemKind.Warning, () => ProblemText.Of(warning),
                    fault: FaultCodes.Of(warning));
            // The answers act on a List's item; a call says where its body's List is, and is answered there (its warning's
            // Try), as an answer in a body changes every call of the function.
            if (warning.Code == PartAgain.Code && PartAgain.RunOf(S.Graph, _store.Registry, node.Id) is not null)
            {
                _properties.Children.Add(PartAgainAnswers(node));
            }

            // A pattern's copies that overlap: the answer where they are meant to is one switch, a button away (the
            // owner's ruling, 24 November 2026), as a missing row's is under its error.
            if (warning.Code == BuiltIn.CopiesOverlap && warning.RaisedAt is null && Commands.OperationOf(S.Graph, _store.Registry, node.Operation) is { } op &&
                op.Parameters.Any(p => p.Name == BuiltIn.MeantToOverlapName))
            {
                var meant = Ui.Button("They're meant to overlap", () => _store.Dispatch(s =>
                    Commands.SetArgument(s, node.Id, BuiltIn.MeantToOverlapName, new Literal(new BooleanValue(true)), _store.Registry)));
                meant.Name = "WarningMeantToOverlap";
                meant.HorizontalAlignment = HorizontalAlignment.Left;
                ToolTip.SetTip(meant, "Switches on Meant to overlap: the copies stay joined where they meet, and nothing more is said of it");
                _properties.Children.Add(meant);
            }
        }

        // An item kept as a copy says so, with the way back, since that it's no longer warned of is otherwise unseen.
        if (node.Copy && PartAgain.MarkHolds(S.Graph, _store.Registry, node.Id))
        {
            var kept = Selectable("Kept as a copy: it stands beside the part it works on in its List, so that isn't warned of.", Tokens.TextSmall, Tokens.Muted);
            kept.Name = "Result.copy";
            var undo = Ui.Button("Not a copy", () => _store.Dispatch(s => Commands.KeepAsCopy(s, _store.Registry, node.Id, copy: false)));
            undo.Name = "NotACopy";
            undo.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTip.SetTip(undo, "Stop keeping it as a copy: it's warned of again as the same part twice in its List");
            _properties.Children.Add(kept);
            _properties.Children.Add(undo);
        }

        // A selection unlike what its selector selected when made is accepted beside the selector it is about, in its
        // editor above ("Remember this selection"): one button, where the maker can see which selector it means.
    }

    // The two answers to a List's item that is an earlier item's part again (C8, the owner's ruling): each one edit, one
    // undo step, refused in words where it can't be done.
    private WrapPanel PartAgainAnswers(Node node)
    {
        var inPlace = Ui.Button(Commands.EditInPlaceTitle, () => _store.Dispatch(s => Commands.EditInPlace(s, _store.Registry, node.Id)), accent: true);
        inPlace.Name = "EditInPlace";
        inPlace.Margin = new Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
        ToolTip.SetTip(inPlace, "The part appears once, as this changes it: the part as first given moves out just before the List");
        var keep = Ui.Button(Commands.KeepBothTitle, () => _store.Dispatch(s => Commands.KeepAsCopy(s, _store.Registry, node.Id, copy: true)));
        keep.Name = "KeepBoth";
        keep.Margin = new Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
        ToolTip.SetTip(keep, "This is meant to be another one: it's kept as a copy, and not warned of");
        return new WrapPanel { Orientation = Orientation.Horizontal, Name = "PartAgainAnswers", Children = { inPlace, keep } };
    }

    // Every shape of an assembly, those of the assemblies in it by their whole names (C36), each with the shape it places.
    private void PartsOf(AssemblyValue assembly)
    {
        var inside = assembly.Inners.Count;
        _properties.Children.Add(Property("Parts", $"{assembly.Every.Count.ToString(CultureInfo.InvariantCulture)}{(inside == 0 ? "" : $", in {(inside == 1 ? "1 assembly" : $"{inside} assemblies")} and beside {(inside == 1 ? "it" : "them")}")}"));
        foreach (var (_, part, _) in assembly.Every.Take(50))
        {
            _properties.Children.Add(Property(part.Name, part.ShapeName ?? S.Graph.Settings.Summary(part.Placed.Shape)));
        }

        if (assembly.Every.Count > 50)
        {
            _properties.Children.Add(Property("…", $"and {assembly.Every.Count - 50} more"));
        }
    }

    // What the assemblies in one leave free, which nothing moves here: each is one rigid thing.
    private void HeldOf(AssemblyValue assembly)
    {
        if (assembly.HeldInside.Count > 0)
        {
            _properties.Children.Add(Property("Free inside", $"held where shown: {assembly.HeldWords(S.Graph.Settings.Show)}"));
        }
    }

    // An assembly: its parts by name with the shape each places, what stays still, what was left out, and its size; and which
    // of its parts overlap, those meant to as well, with what they share.
    private void AssemblyProperties(Node node, AssemblyValue assembly)
    {
        PartsOf(assembly);
        if (assembly.Parts.FirstOrDefault(p => p.Node == assembly.Grounded) is { } grounded)
        {
            _properties.Children.Add(Property("Grounded", grounded.Name));
        }
        else if (assembly.WhyNotGrounded is { } why)
        {
            _properties.Children.Add(Property("Grounded", $"nothing: {why}"));
        }

        if (assembly.Joints.Count > 0)
        {
            _properties.Children.Add(Property("Joints", assembly.Joints.Count.ToString(CultureInfo.InvariantCulture)));
            _properties.Children.Add(Property("Free to move", assembly.Freedom == 0 ? "nothing: every joint's values are given" : $"{AssemblyValue.Degrees(assembly.Freedom)}: {assembly.FreeWords(S.Graph.Settings.Show)}"));
        }

        HeldOf(assembly);

        if (assembly.LeftOut.Count > 0)
        {
            _properties.Children.Add(Property("Left out", AssemblyValue.Listed(assembly.LeftOut)));
        }

        foreach (var (name, value) in assembly.Named.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            _properties.Children.Add(Property($".{name}", S.Graph.Settings.Show(value)));
        }

        if (assembly.Parts.Count == 0)
        {
            return;
        }

        var volume = assembly.AddedUp(Core.Operations.Volumes.Shown, out var without);
        _properties.Children.Add(Property("Volume", without is not null ? $"not given: {without}"
                                                    : volume is not { } figure ? "working…" : $"{figure.Said(S.Graph.Settings.Volume(figure.Value))}, its parts added up"));
        AddHowSure(node, assembly, addedUp: without is null && volume is { IsPlain: true });
        var box = assembly.Box;
        _properties.Children.Add(Property("Size", box.Known is { } b ? S.Graph.Settings.Size(b.Maximum.X - b.Minimum.X, b.Maximum.Y - b.Minimum.Y, b.Maximum.Z - b.Minimum.Z) + Measured(box, S.Graph.Settings)
                                                  : $"unknown: {box.Said}"));
        _properties.Children.Add(OverlapsLine(assembly));
        foreach (var pair in assembly.Overlaps.Take(20))
        {
            _properties.Children.Add(Property("", assembly.Said(pair, S.Graph.Settings.Length)));
        }

        if (assembly.Overlaps.Count > 20)
        {
            _properties.Children.Add(Property("…", $"and {assembly.Overlaps.Count - 20} more"));
        }
    }

    // Which parts overlap is worked out after the assembly is there: said to be looked for only once that has taken a moment, as most take a few milliseconds and
    // the words would only flash. Blank until then, never "none".
    private Control OverlapsLine(AssemblyValue assembly)
    {
        if (!assembly.Checking)
        {
            _lookingSince = null;
            return Property("Overlaps", assembly.ClashesSaid);
        }

        _lookingSince ??= Environment.TickCount64;
        var left = 250 - (Environment.TickCount64 - _lookingSince.Value);
        var line = Property("Overlaps", left <= 0 ? assembly.ClashesSaid : "");
        if (left > 0 && ((Grid)line).Children[^1] is TextBlock words)
        {
            Avalonia.Threading.DispatcherTimer.RunOnce(() => words.Text = assembly.ClashesSaid, TimeSpan.FromMilliseconds(left));
        }

        return line;
    }

    private long? _lookingSince;

    // A bill of materials: a line for each kind, as its CSV has them.
    private void BillProperties(BillValue bill)
    {
        var settings = S.Graph.Settings;
        _properties.Children.Add(Property("Parts", $"{bill.Rows.Sum(r => r.Parts.Count).ToString(CultureInfo.InvariantCulture)}, of {bill.Rows.Count} {(bill.Rows.Count == 1 ? "kind" : "kinds")}"));
        foreach (var row in bill.Rows.Take(50))
        {
            var (volume, size) = (row.Measured.Volume, row.Measured.Size);
            _properties.Children.Add(Property($"{row.Parts.Count} × {row.Name}",
                $"{(volume is { } v ? settings.Volume(v) + (row.Measured.Confirmed ? "" : " (not confirmed)") : "volume not known")}, {(size is { } s ? settings.Size(s.X, s.Y, s.Z) : "size not known")}, {row.Colour}"));
        }

        if (bill.Rows.Count > 50)
        {
            _properties.Children.Add(Property("…", $"and {bill.Rows.Count - 50} more"));
        }
    }

    // What the node found of what it made (a sweep's turn, a loft's bulge), a line each.
    // A loft's are never worked out here, on the app's thread: "working…" until they land.
    private void FiguresOf(LoftFound? loft, Func<IReadOnlyList<Core.Values.Figure>> figures)
    {
        if (loft is not null && _store.Read(loft) is not LoftReading.Ready and var reading)
        {
            _properties.Children.Add(Property(LoftFound.WhatItDid, reading == LoftReading.Working ? "working…"
                : "this loft is too big to work out in the browser: the desktop app says it"));
            return;
        }

        foreach (var figure in figures())
        {
            _properties.Children.Add(Property(figure.Name, figure.Text(S.Graph.Settings)));
        }
    }

    // How sure the figures just shown are, asked under them.
    private void AddHowSure(Node node, Value value, bool addedUp = false)
    {
        _howSure.Of(node.Id, Figured.Of(value), addedUp ? [HowSure.AddedUp] : null);
        _properties.Children.Add(_howSure);
    }

    private void PartProperties(Node node, PartValue value)
    {
        var part = value.Part;
        // Measured here, outside any node: taken, so what Kerf warned of in measuring (the volume's own, kept with its figure,
        // and the area's or the box's) is said under the figures, never dropped.
        var taken = KerfWarnings.Taken(() => (Volume: Core.Operations.Volumes.Shown(part), Area: Core.Operations.Volumes.ShownArea(part), Box: Boxes.Of(part)));
        var (shownVolume, area, b) = taken.Value;
        // Never measured finely on the app's thread: "working…" until the evaluator has (Volumes).
        _properties.Children.Add(Property("Volume", shownVolume is { } volume ? volume.Said(S.Graph.Settings.Volume(volume.Value)) : "working…"));
        // As the volume is: never measured on the app's thread ("working…" until it is, off it), and marked unconfirmed where
        // Kerf couldn't confirm it, its words among the warnings below.
        _properties.Children.Add(Property("Surface area", area is { } shownArea ? shownArea.Said(S.Graph.Settings.Area(shownArea.Value)) : "working…"));
        if ((shownVolume is { Faulted: true } || area is { Faulted: true }) && ReportProblem is { } report)
        {
            // Not measured for a bug in Kerf or a fault in Swarf: reported, as any fault is (C23).
            var reportButton = SmallButton(Icons.CircleAlert, "Report a problem…", report, "Property.report");
            reportButton.HorizontalAlignment = HorizontalAlignment.Left;
            _properties.Children.Add(reportButton);
        }

        var ofVolume = KerfWarnings.Said(shownVolume?.Warnings ?? [], "measure", "volume");
        IReadOnlyList<Notice> said = [.. ofVolume, .. KerfWarnings.Said(taken.Warnings, "measure", already: ofVolume)];
        for (var i = 0; i < said.Count; i++)
        {
            var warned = Ui.Text(said[i].In(S.Graph.Settings.Length).Line, Tokens.TextSmall, Tokens.Warning);
            warned.TextWrapping = TextWrapping.Wrap;
            warned.Name = $"Property.warning.{i}"; // for tests
            _properties.Children.Add(warned);
        }

        // Of a figure that isn't confirmed, or that Kerf warned of, how closely it is added up isn't so.
        AddHowSure(node, value, addedUp: said.Count == 0 && shownVolume is { IsPlain: true } && area is { IsPlain: true });

        // A box Kerf can't bound (the whole space, or a tight box that fell back to a coarser one) is no size: said, with
        // Kerf's reason where it gave one, never shown as a figure. The node's warning reads the loose box alone, so a part
        // whose tight box alone fell back is said here. One Kerf measured from a fine mesh (from Kerf 0.10.0-offline.24) is a
        // size, said with how closely.
        _properties.Children.Add(Property("Size", b.Known is { } size ? S.Graph.Settings.Size(size.Maximum.X - size.Minimum.X, size.Maximum.Y - size.Minimum.Y, size.Maximum.Z - size.Minimum.Z) + Measured(b, S.Graph.Settings)
                                                  : $"unknown: {b.Said}"));
        // How many separate solids (release-0.1.0.md, B8): a join of parts that don't touch is several pieces, which
        // looks like one part on screen but prints, and exports, as loose pieces.
        var solids = part.Solids().Count;
        _properties.Children.Add(Property("Solids", solids switch
        {
            1 => "1",
            0 => "0: no closed solid, only faces",
            _ => $"{solids}, separate pieces that don't touch",
        }));
        _properties.Children.Add(Property("Faces, edges, vertices", $"{part.Faces().Count}, {part.Edges().Count}, {part.Vertices().Count}"));
    }

    // After a size Kerf measured from a fine mesh (C32): how closely, in Swarf's words; nothing after one known exactly.
    private static string Measured(Boxed boxed, Settings settings) => boxed.IsMeasured ? $" ({InWords.In(boxed.NotedAs(InWords.Of), settings)})" : "";

    private static Control Property(string name, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
        grid.Children.Add(Ui.Label(name));
        var v = Ui.Text(value, Tokens.TextBody);
        v.TextWrapping = TextWrapping.Wrap;
        v.Name = $"Property.{name}"; // for tests
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return grid;
    }
}
