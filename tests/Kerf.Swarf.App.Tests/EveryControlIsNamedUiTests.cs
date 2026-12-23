using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every control a maker can reach or act on, and every item of a list, has a true name of its own for assistive
/// technology (a screen reader, voice control, a switch), in every view the app can show (<see cref="EveryView"/>, the
/// walk the keys' test takes): a maker who can't see the screen hears what it is, never "button", "button", "edit". A
/// name is what the control's peer gives the platform, so the test asks the peer, as VoiceOver, Narrator and Orca do.
/// Wrong is loud: each control that fails is named with its view; and the test is shown to catch each kind of fault on
/// views made to have it, so it can't pass by reaching too little.
/// </summary>
public sealed partial class EveryControlIsNamedUiTests(ITestOutputHelper output)
{
    // A name that is a type's, a role's or a placeholder's: what a peer falls back to, or a hurried builder writes. A
    // role's word ("Edit", "Image", "List item") is what a screen reader says after the name anyway, so as the name it says
    // nothing.
    private static readonly HashSet<string> Untrue = new(
        Enum.GetNames<AutomationControlType>().SelectMany(n => new[] { n, Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ") })
            .Concat(["Button", "TextBox", "ComboBox", "CheckBox", "Slider", "ToggleButton", "ToggleSwitch", "NumericUpDown", "ListBox", "ListBoxItem",
                "ComboBoxItem", "Expander", "RadioButton", "RepeatButton", "GridSplitter", "Border", "Panel", "Control", "Item", "Row", "Icon",
                "TODO", "Placeholder", "Untitled"]),
        StringComparer.OrdinalIgnoreCase);

    // A type's full name, as an object's ToString gives it (capitalised namespaces, so a path such as outline.width isn't
    // taken for one), or a record's ("Source { Label = … }").
    [GeneratedRegex(@"^[A-Z]\w*(\.[A-Z]\w*){2,}(\s*\{.*)?$|^\w+\s*\{.*\}$")]
    private static partial Regex TypeName();

    // A shortcut's hint, as a tooltip or a button writes it ("Undo (Ctrl+Z)", "Pin (M)", "Polygon (G)"): read aloud as
    // part of the name it is noise, so it is the control's accelerator key, which the platform says in its own way.
    [GeneratedRegex(@"\((?:[A-Z0-9]|[^()]*\b(?:Ctrl|Cmd|Shift|Alt|Option|Esc|Enter|F\d{1,2})\b[^()]*)\)|\b(?:Ctrl|Cmd)\+")]
    private static partial Regex ShortcutHint();

    // A state said as a word in a name ("Grid, on", "pair, shown", "…, folded", "…, selected,"): for a control with a
    // toggle, an expand or a selection state, the platform says that state itself, so in the name it is said twice, and is
    // wrong the moment the state changes.
    [GeneratedRegex(@"[,;:(]\s*(on|off|shown|hidden|expanded|collapsed|folded|unfolded|open|opened|closed|checked|unchecked|ticked|selected|unselected)\s*\)?\s*([,;]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex StateWord();

    /// <summary>Whether a control is one a maker reaches or acts on, or meets as an item of a list: it can take the focus,
    /// or its peer can be pressed, ticked, typed in, moved, opened or chosen, or it is a list's item.</summary>
    private static bool Reachable(Control c, AutomationPeer peer) =>
        c is InputElement { Focusable: true } ||
        peer.GetAutomationControlType() is AutomationControlType.ListItem or AutomationControlType.TreeItem or AutomationControlType.DataItem ||
        peer.GetProvider<IInvokeProvider>() is not null || peer.GetProvider<IToggleProvider>() is not null || peer.GetProvider<IValueProvider>() is not null ||
        peer.GetProvider<IRangeValueProvider>() is not null || peer.GetProvider<IExpandCollapseProvider>() is not null || peer.GetProvider<ISelectionItemProvider>() is not null;

    /// <summary>Whether <paramref name="name"/> is the words of a visible label the control is tied to.</summary>
    private static bool ShownLabel(Control c, string name) =>
        AutomationProperties.GetLabeledBy(c) is TextBlock { IsEffectivelyVisible: true } label && label.Text?.Trim() == name;

    /// <summary>Whether the platform says a state of the control's own (a toggle's, an expander's, a list item's selection).</summary>
    private static bool HasState(AutomationPeer peer) =>
        peer.GetProvider<IToggleProvider>() is not null || peer.GetProvider<IExpandCollapseProvider>() is not null || peer.GetProvider<ISelectionItemProvider>() is not null;

    /// <summary>A control in words, for a failure: its type, its own name in the code, and the nearest named place it is in.</summary>
    private static string Describe(Control c)
    {
        var place = c.GetVisualAncestors().OfType<Control>().FirstOrDefault(a => !string.IsNullOrEmpty(a.Name) && !a.Name.StartsWith("PART_", StringComparison.Ordinal))?.Name;
        return $"{c.GetType().Name}{(string.IsNullOrEmpty(c.Name) ? "" : $" {c.Name}")}{(place is null ? "" : $" in {place}")}";
    }

    /// <summary>The controls of one view a maker reaches, acts on or meets as a list's item, with their peers. A control
    /// that can take the focus is one, whatever its peer says: one hidden from assistive technology, or not in its tree,
    /// is a fault of its own (the focus lands on nothing a screen reader can say).</summary>
    internal static List<(Control Control, AutomationPeer Peer)> Reached(TopLevel window) =>
        window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible)
            .Select(c => (Control: c, Peer: ControlAutomationPeer.CreatePeerForElement(c)))
            .Where(p => p.Control is InputElement { Focusable: true } ||
                        AutomationProperties.GetAccessibilityView(p.Control) != AccessibilityView.Raw && p.Peer.IsControlElement() && Reachable(p.Control, p.Peer))
            .ToList();

    /// <summary>What is wrong with the names of one view's controls, each said with the control and the view.</summary>
    internal static IEnumerable<string> Faults(List<(Control Control, AutomationPeer Peer)> reached, string where)
    {
        foreach (var (c, peer) in reached)
        {
            var name = peer.GetName().Trim();
            if (!peer.IsControlElement() || AutomationProperties.GetAccessibilityView(c) == AccessibilityView.Raw)
            {
                yield return $"{Describe(c)} can take the focus but is hidden from assistive technology ({where})";
            }
            else if (name.Length == 0)
            {
                yield return $"{Describe(c)} has no name ({where})";
            }
            // A field labelled by the words shown above it (an input called X, Text or List) is called by them, as C26 asks,
            // however short: the screen's own word, never a second name. Any other name must say something.
            else if (!ShownLabel(c, name) && (Untrue.Contains(name) || name.Count(char.IsLetter) < 2) || TypeName().IsMatch(name))
            {
                yield return $"{Describe(c)} is named \"{name}\": a type's or a role's word, a placeholder, or no word at all ({where})";
            }
            else if (ShortcutHint().IsMatch(name))
            {
                yield return $"{Describe(c)} is named \"{name}\", with a shortcut's hint read aloud as noise: give the keys as its accelerator key ({where})";
            }
            else if (HasState(peer) && StateWord().IsMatch(name))
            {
                yield return $"{Describe(c)} is named \"{name}\", its state said as a word: the platform says its state ({where})";
            }
            else if (peer.GetHelpText().Trim() is { Length: > 0 } help && help.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                // Help is read after the name: what it says beyond the name, never the name again (nor a placeholder that
                // repeats it, nor the shortcut, which is the accelerator key).
                yield return $"{Describe(c)} is named \"{name}\" and its help \"{help}\" says it again ({where})";
            }

            // A combo box's choices are named by what each shows: never a type's name, which a record without words of its
            // own would show and say.
            if (c is ComboBox { ItemTemplate: null } combo)
            {
                foreach (var item in combo.Items)
                {
                    if (item?.ToString() is not { Length: > 0 } said || TypeName().IsMatch(said))
                    {
                        yield return $"{Describe(c)} offers a choice named \"{item}\" ({where})";
                    }
                }
            }
        }

        // Two controls of one view with one name can't be told apart by ear: the rows of one list too differ by their own
        // words. A part labelled by the control it is part of (a number box's text, where its focus goes) is that control.
        var controls = reached.Select(p => p.Control).ToHashSet();
        foreach (var same in reached.Where(p => !string.IsNullOrWhiteSpace(p.Peer.GetName()) && !(AutomationProperties.GetLabeledBy(p.Control) is { } by && controls.Contains(by)))
                     .GroupBy(p => p.Peer.GetName().Trim(), StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            yield return $"{same.Count()} controls are named \"{same.Key}\": {string.Join(", ", same.Select(p => Describe(p.Control)))} ({where})";
        }
    }

    [AvaloniaFact]
    public async Task Every_control_a_maker_reaches_has_a_true_name_of_its_own()
    {
        var faults = new SortedSet<string>(StringComparer.Ordinal);
        var (views, controls, items, notByTab) = (0, 0, 0, new SortedSet<string>(StringComparer.Ordinal));
        await EveryView.Walk((window, view, where) =>
        {
            // A menu open is a place of its own (a popup, named for what it is about): its items are named distinctly among
            // themselves, as an entry may say what the panel's button that does the same says.
            static bool InMenu(Control c) => c is MenuItem || c.GetVisualAncestors().Any(a => a is MenuItem or ContextMenu or Avalonia.Controls.Primitives.PopupRoot);
            var all = Reached(window);
            if (view.OpenMenu is { } menu && TopLevel.GetTopLevel(menu) is { } root && !ReferenceEquals(root, window))
            {
                all.AddRange(Reached(root));
            }

            var reached = all.Where(r => !InMenu(r.Control)).ToList();
            var menuItems = all.Where(r => InMenu(r.Control)).ToList();
            controls += menuItems.Count;
            faults.UnionWith(Faults(menuItems, $"{where}, its menu"));

            views++;
            controls += reached.Count;
            items += reached.Count(r => r.Peer.GetAutomationControlType() == AutomationControlType.ListItem);
            faults.UnionWith(Faults(reached, where));
            // What a maker acts on that Tab passes over, for the report on keys (Tab reaches it, or a key does: C26); not a
            // failure here, as several are reached by a key of their own or by the arrows.
            foreach (var (c, _) in reached.Where(r => r.Control is InputElement { IsEffectivelyEnabled: true } i && (!i.Focusable || !KeyboardNavigation.GetIsTabStop(i))))
            {
                notByTab.Add(Describe(c));
            }
        });
        output.WriteLine($"{views} views walked, {controls} controls reached in all, {items} of them list items.");
        foreach (var c in notByTab)
        {
            output.WriteLine($"Not a tab stop: {c}");
        }

        Assert.True(faults.Count == 0, $"{faults.Count} controls without a true name of their own for assistive technology:\n  " + string.Join("\n  ", faults));
    }

    // A view made to hold one fault, as the review fed the test: what the test says of it.
    private static List<string> FaultsOf(params Control[] controls)
    {
        var panel = new StackPanel();
        foreach (var c in controls)
        {
            panel.Children.Add(c);
        }

        var window = new Window { Width = 600, Height = 600, Content = panel };
        window.Show();
        window.UpdateLayout();
        var said = Faults(Reached(window), "made").ToList();
        window.Close();
        return said;
    }

    private static ListRow Row(string? name)
    {
        var row = new ListRow { Child = new TextBlock { Text = "a row" } };
        if (name is not null)
        {
            AutomationProperties.SetName(row, name);
        }

        return row;
    }

    private static Button Tipped(Button button, string tip)
    {
        ToolTip.SetTip(button, tip);
        return button;
    }

    private static Button Called(string name) => new Button { Content = Icons.Create(Icons.X) }.Named(name);

    public static TheoryData<string> Cases => new(
        "icon button, no tip", "icon button, tip only", "named Edit", "named Image", "named List item", "named 3", "named x", "named whitespace",
        "two buttons alike", "two rows alike", "row with no name", "focusable decorative", "toggle with state in name", "fold with state in name",
        "row with its selection in its name", "shortcut in a name");

    private static Control[] Case(string name) => name switch
    {
        "icon button, no tip" => [new Button { Content = Icons.Create(Icons.X) }],
        "icon button, tip only" => [Tipped(new Button { Content = Icons.Create(Icons.X) }, "Add a thing")],
        "named Edit" => [Called("Edit")],
        "named Image" => [Called("Image")],
        "named List item" => [Called("List item")],
        "named 3" => [Called("3")],
        "named x" => [Called("x")],
        "named whitespace" => [Called("  ")],
        "two buttons alike" => [Called("Remove"), Called("Remove")],
        "two rows alike" => [Row("1. box"), Row("1. box")],
        "row with no name" => [Row(null)],
        "focusable decorative" => [Called("Hidden but focusable").Decorative()],
        "toggle with state in name" => [new ToggleButton { Content = "Grid" }.Named("Grid, on")],
        "fold with state in name" => [new FoldButton { Content = "Kerf" }.Named("Kerf's words, folded")],
        "row with its selection in its name" => [Row("1. box, selected")],
        "shortcut in a name" => [Called("Undo (Ctrl+Z)")],
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <summary>Each fault the review fed the test is caught: none passes.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public void Each_kind_of_untrue_name_is_caught(string kind) =>
        Assert.True(FaultsOf(Case(kind)).Count > 0, $"Not caught: {kind}");

    /// <summary>A node suppressed, and one off with it, have rows with true names: the row says "suppressed" or "off with
    /// …" once, as its words, and what it hands on, never "off" as a word of its own, which reads as a state the platform
    /// would say. No walk of <see cref="EveryView"/> reaches a node that is off, so this opens one of its own.</summary>
    [AvaloniaFact]
    public async Task A_suppressed_row_and_one_off_with_it_have_true_names()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "example.swarf"));
        view.Store.Dispatch(Commands.ExpandAll);
        await FocusKeysUiTests.Settle(window, view);
        var faults = new List<string>();
        var rows = new List<string>();
        // The bracket's last Cut, suppressed, hands on a solid; then its plate, a Box, hands on nothing, so every step
        // that needs only it is off with it (the Cut among them, its root now the plate).
        foreach (var name in new[] { "bracket", "plate" })
        {
            var id = Tree.AllNodes(view.Store.State.Graph).First(n => n.Name == name).Id;
            view.Store.Dispatch(s => Commands.Suppress(s, id, true));
            await FocusKeysUiTests.Settle(window, view);
            window.UpdateLayout();
            var reached = Reached(window);
            var off = reached.Select(r => r.Peer.GetName()).Where(n => n.Contains("suppressed", StringComparison.Ordinal) || n.Contains("off with", StringComparison.Ordinal)).ToList();
            off.ForEach(output.WriteLine);
            rows.AddRange(off);
            faults.AddRange(Faults(reached, $"the bracket with {name} suppressed"));
        }

        window.Close();
        // The view had the rows it is about, so the check below can't pass by reaching none of them.
        Assert.Contains(rows, n => n.StartsWith("10. bracket:", StringComparison.Ordinal) && n.Contains("suppressed", StringComparison.Ordinal) && n.Contains("handing on solid", StringComparison.Ordinal));
        Assert.Contains(rows, n => n.StartsWith("1. plate:", StringComparison.Ordinal) && n.Contains("suppressed", StringComparison.Ordinal) && n.Contains("handing on nothing", StringComparison.Ordinal));
        Assert.Contains(rows, n => n.StartsWith("10. bracket:", StringComparison.Ordinal) && n.Contains("off with plate", StringComparison.Ordinal));
        Assert.True(faults.Count == 0, $"{faults.Count} faults:\n  " + string.Join("\n  ", faults));
    }

    /// <summary>And a true name passes, so the test catches faults, not everything.</summary>
    [AvaloniaFact]
    public void A_true_name_passes() =>
        Assert.Empty(FaultsOf(Called("Remove the input holes"), new ToggleButton { Content = "Grid" }, Row("1. plate: Box"), Row("2. lost: Move")));
}
