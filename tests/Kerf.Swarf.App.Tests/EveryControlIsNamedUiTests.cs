using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every control a maker can reach or act on has a true name of its own for assistive technology (a screen reader,
/// voice control, a switch), in every view the app can show (<see cref="EveryView"/>, the walk the keys' test takes): a
/// maker who can't see the screen hears what it is, never "button", "button", "edit". A name is what the control's peer
/// gives the platform, so the test asks the peer, as VoiceOver, Narrator and Orca do. Wrong is loud: each control that
/// fails is named with its view.
/// </summary>
public sealed partial class EveryControlIsNamedUiTests(ITestOutputHelper output)
{
    // A name that is a type's or a placeholder's: what a peer falls back to, or what a hurried builder writes.
    private static readonly HashSet<string> Untrue = new(StringComparer.OrdinalIgnoreCase)
    {
        "Button", "TextBox", "ComboBox", "CheckBox", "Slider", "ToggleButton", "ToggleSwitch", "NumericUpDown", "ListBox", "ListBoxItem",
        "ComboBoxItem", "Expander", "RadioButton", "RepeatButton", "GridSplitter", "Border", "Panel", "Control",
        "TODO", "Placeholder", "Untitled", "…", "...",
    };

    // A type's full name, as an object's ToString gives it (capitalised namespaces, so a path such as outline.width isn't
    // taken for one), or a record's ("Source { Label = … }").
    [GeneratedRegex(@"^[A-Z]\w*(\.[A-Z]\w*){2,}(\s*\{.*)?$|^\w+\s*\{.*\}$")]
    private static partial Regex TypeName();

    // A shortcut's hint, as a tooltip or a button writes it ("Undo (Ctrl+Z)", "Pin (M)", "Polygon (G)"): read aloud as
    // part of the name it is noise, so it is the control's accelerator key, which the platform says in its own way.
    [GeneratedRegex(@"\((?:[A-Z0-9]|[^()]*\b(?:Ctrl|Cmd|Shift|Alt|Option|Esc|Enter|F\d{1,2})\b[^()]*)\)|\b(?:Ctrl|Cmd)\+")]
    private static partial Regex ShortcutHint();

    /// <summary>Whether a control is one a maker reaches or acts on: it can take the focus, or its peer can be pressed,
    /// ticked, typed in, moved, opened or chosen.</summary>
    private static bool Actionable(Control c, AutomationPeer peer) =>
        c is InputElement { Focusable: true } ||
        peer is IInvokeProvider or IToggleProvider or IValueProvider or IRangeValueProvider or IExpandCollapseProvider or ISelectionItemProvider;

    /// <summary>A control in words, for a failure: its type, its own name in the code, and the nearest named place it is in.</summary>
    private static string Describe(Control c)
    {
        var place = c.GetVisualAncestors().OfType<Control>().FirstOrDefault(a => !string.IsNullOrEmpty(a.Name) && !a.Name.StartsWith("PART_", StringComparison.Ordinal))?.Name;
        return $"{c.GetType().Name}{(string.IsNullOrEmpty(c.Name) ? "" : $" {c.Name}")}{(place is null ? "" : $" in {place}")}";
    }

    /// <summary>The controls of one view a maker reaches or acts on, with their peers. A control that can take the focus
    /// is one, whatever its peer says: one hidden from assistive technology, or not in its tree, is a fault of its own
    /// (the focus lands on nothing a screen reader can say).</summary>
    private static List<(Control Control, AutomationPeer Peer)> Reached(Window window) =>
        window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsEffectivelyVisible)
            .Select(c => (Control: c, Peer: ControlAutomationPeer.CreatePeerForElement(c)))
            .Where(p => p.Control is InputElement { Focusable: true } ||
                        AutomationProperties.GetAccessibilityView(p.Control) != AccessibilityView.Raw && p.Peer.IsControlElement() && Actionable(p.Control, p.Peer))
            .ToList();

    /// <summary>What is wrong with the names of one view's controls, each said with the control and the view.</summary>
    private static IEnumerable<string> Faults(List<(Control Control, AutomationPeer Peer)> reached, string where)
    {
        foreach (var (c, peer) in reached)
        {
            var name = peer.GetName();
            if (!peer.IsControlElement() || AutomationProperties.GetAccessibilityView(c) == AccessibilityView.Raw)
            {
                yield return $"{Describe(c)} can take the focus but is hidden from assistive technology ({where})";
            }
            else if (string.IsNullOrWhiteSpace(name))
            {
                yield return $"{Describe(c)} has no name ({where})";
            }
            else if (Untrue.Contains(name.Trim()) || TypeName().IsMatch(name.Trim()) || !name.Any(char.IsLetterOrDigit))
            {
                yield return $"{Describe(c)} is named \"{name}\", a type's name or a placeholder ({where})";
            }
            else if (ShortcutHint().IsMatch(name))
            {
                yield return $"{Describe(c)} is named \"{name}\", with a shortcut's hint read aloud as noise: give the keys as its accelerator key ({where})";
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

        // Two controls of one view with one name can't be told apart by ear: rows of one list too differ by the row's own name.
        // A part labelled by the control it is part of (a number box's text, where its focus goes) is that control, not another.
        var controls = reached.Select(p => p.Control).ToHashSet();
        foreach (var same in reached.Where(p => !string.IsNullOrWhiteSpace(p.Peer.GetName()) && !(AutomationProperties.GetLabeledBy(p.Control) is { } by && controls.Contains(by)))
                     .GroupBy(p => p.Peer.GetName(), StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            yield return $"{same.Count()} controls are named \"{same.Key}\": {string.Join(", ", same.Select(p => Describe(p.Control)))} ({where})";
        }
    }

    [AvaloniaFact]
    public async Task Every_control_a_maker_reaches_has_a_true_name_of_its_own()
    {
        var faults = new SortedSet<string>(StringComparer.Ordinal);
        var (views, controls, notByTab) = (0, 0, new SortedSet<string>(StringComparer.Ordinal));
        await EveryView.Walk((window, _, where) =>
        {
            var reached = Reached(window);
            views++;
            controls += reached.Count;
            faults.UnionWith(Faults(reached, where));
            // What a maker acts on that Tab passes over, for the report on keys (Tab reaches it, or a key does: see the
            // conventions); not a failure here, as several are reached by a key of their own or by the arrows.
            foreach (var (c, _) in reached.Where(r => r.Control is InputElement { IsEffectivelyEnabled: true } i && (!i.Focusable || !KeyboardNavigation.GetIsTabStop(i))))
            {
                notByTab.Add(Describe(c));
            }
        });
        output.WriteLine($"{views} views walked, {controls} controls reached in all.");
        foreach (var c in notByTab)
        {
            output.WriteLine($"Not a tab stop: {c}");
        }

        Assert.True(faults.Count == 0, $"{faults.Count} controls without a true name of their own for assistive technology:\n  " + string.Join("\n  ", faults));
    }
}
