using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;

namespace Kerf.Swarf.Theme;

// What a control is called for assistive technology (a screen reader, voice control, a switch): the words a maker who
// can't see the screen hears in place of the picture or the label beside it. Every name comes through here or from the
// control's own visible words (a button's text, a field's label tied to it), so the rule is in one place (conventions,
// "Names for assistive technology").
public static partial class Ui
{
    /// <summary>
    /// Gives <paramref name="control"/> its name for assistive technology, with the keys that do the same as its
    /// accelerator key (read by the platform after the name, never as part of it) and, where there is more to say than
    /// the name, help. For a control whose own face shows no words of its own: one shown only as a picture, or whose
    /// face shows its value (a combo box with no label beside it).
    /// </summary>
    public static T Named<T>(this T control, string name, string? keys = null, string? help = null) where T : Control
    {
        AutomationProperties.SetName(control, name);
        if (keys is not null)
        {
            AutomationProperties.SetAcceleratorKey(control, keys);
        }

        if (help is not null)
        {
            AutomationProperties.SetHelpText(control, help);
        }

        return control;
    }

    /// <summary>
    /// A control's tooltip and its name for assistive technology from one source, so the two can't drift apart: the
    /// tooltip is the name, then its keys in brackets, then the help after a colon ("Undo (Ctrl+Z)", "Attach a picture or
    /// a PDF: a photo of the object…"); the name is the name alone, the keys its accelerator key, the help its help. For
    /// a control shown only as a picture (an icon button, an eye), or whose tooltip is all that says what it is.
    /// </summary>
    public static T Tip<T>(this T control, string name, string? keys = null, string? help = null) where T : Control
    {
        ToolTip.SetTip(control, Tipped(name, keys, help));
        return control.Named(name, keys, help);
    }

    /// <summary>A tooltip's words as <see cref="Tip{T}"/> writes them, for a test or a control that shows them elsewhere.</summary>
    public static string Tipped(string name, string? keys = null, string? help = null) =>
        name + (keys is null ? "" : $" ({keys})") + (help is null ? "" : $": {help}");

    /// <summary>What a control is of a field with a label of its own, where it is one of several (a vector's x, where an
    /// input is taken from): it is called by the label and this (<see cref="Labelled"/>).</summary>
    public static readonly AttachedProperty<string?> PartProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Part", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as the part <paramref name="part"/> of its field (<see cref="PartProperty"/>).</summary>
    public static T Part<T>(this T control, string part) where T : Control
    {
        control.SetValue(PartProperty, part);
        return control;
    }

    /// <summary>
    /// Ties the controls of a field to its visible label, so assistive technology calls them by the words a sighted
    /// maker reads beside them, never a second, different name: the one control a maker types in or chooses with is
    /// labelled by it (LabeledBy, so the label is the one source); where there are several, each marked as a part
    /// (<see cref="Part{T}"/>) is called by the label and its part ("By: x", "Length: taken from"), and the one not marked
    /// is labelled by it. A control named already (a selector's own fields) is left as it is.
    /// </summary>
    public static void Labelled(TextBlock label, Control editor)
    {
        var fields = new[] { editor }.Concat(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(editor).OfType<Control>())
            .Where(c => c is TextBox or ComboBox or NumericUpDown or CheckBox or Slider or ToggleSwitch &&
                        string.IsNullOrEmpty(AutomationProperties.GetName(c)) && AutomationProperties.GetLabeledBy(c) is null)
            .ToList();
        var tied = false;
        foreach (var c in fields)
        {
            if (c.GetValue(PartProperty) is { } part && fields.Count > 1)
            {
                AutomationProperties.SetName(c, $"{label.Text}: {part}");
            }
            else if (!tied)
            {
                AutomationProperties.SetLabeledBy(c, label);
                tied = true;
            }
        }
    }

    /// <summary>
    /// Marks a part of a list that isn't a control of its own kind (a node of the graph, a result of the palette, a
    /// problem) as an item of a list to assistive technology, with the words it is known by: without it a drawn row is
    /// nothing to a screen reader, its texts read one by one with nothing to say they belong together.
    /// </summary>
    public static T Item<T>(this T control, string name, string? keys = null) where T : Control
    {
        AutomationProperties.SetIsControlElementOverride(control, true);
        AutomationProperties.SetControlTypeOverride(control, AutomationControlType.ListItem);
        return control.Named(name, keys);
    }

    /// <summary>
    /// Marks what is only drawn (an icon beside words that say the same, a swatch, a rule) as nothing to assistive
    /// technology, so a screen reader doesn't stop on it. Never for a control a maker acts on.
    /// </summary>
    public static T Decorative<T>(this T control) where T : Control
    {
        AutomationProperties.SetAccessibilityView(control, AccessibilityView.Raw);
        return control;
    }

    /// <summary>
    /// Marks text whose changes a maker must hear without moving to it (the view's status line, a banner's message, a
    /// question asked): assistive technology says it again each time it changes, politely (after what it is saying), or
    /// at once where it can't wait (a question, a fault).
    /// </summary>
    public static T Live<T>(this T control, bool assertive = false) where T : Control
    {
        // A live region is heard only if it is in the tree assistive technology is given: a panel of the toolkit's isn't.
        AutomationProperties.SetIsControlElementOverride(control, true);
        AutomationProperties.SetLiveSetting(control, assertive ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        return control;
    }

    /// <summary>
    /// What a control Swarf draws itself and that holds the keyboard's focus (the graph) says to assistive technology: its
    /// name, its kind, and as its value, read-only, what is chosen in it now (the selected node, in words). The value
    /// changing is told to the platform (<see cref="SaysPeer.Changed"/>), so a screen reader says the newly selected node
    /// as the arrows move, as it would say a list's new item.
    /// </summary>
    public sealed class SaysPeer(Control owner, AutomationControlType type, Func<string> value) : ControlAutomationPeer(owner), Avalonia.Automation.Provider.IValueProvider
    {
        private string? _said;

        public bool IsReadOnly => true;

        public string Value => value();

        // Read-only: nothing is set through assistive technology that the keys and the pointer don't set.
        public void SetValue(string? value) => throw new InvalidOperationException("This control's value is what is chosen in it, and can't be typed.");

        /// <summary>Tells the platform the value has changed, if it has since it was last told.</summary>
        public void Changed()
        {
            var now = value();
            if (now != _said)
            {
                RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, _said, now);
                _said = now;
            }
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => type;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }

    private static bool s_partsNamed;

    /// <summary>
    /// The names of the toolkit's own parts, which Swarf doesn't build: a scroll bar and its arrows are hidden from
    /// assistive technology, as the scroller offers scrolling to it and the focus scrolls what it lands on into view; a
    /// number box's text is called by the box's own name (it is where the focus goes), and its step buttons by that name
    /// and which way they step.
    /// </summary>
    public static Styles NameStyles()
    {
        if (!s_partsNamed)
        {
            s_partsNamed = true;
            TemplatedControl.TemplateAppliedEvent.AddClassHandler<NumericUpDown>((box, e) =>
            {
                if (e.NameScope.Find<TextBox>("PART_TextBox") is { } text)
                {
                    AutomationProperties.SetLabeledBy(text, box);
                }
            });
            TemplatedControl.TemplateAppliedEvent.AddClassHandler<ButtonSpinner>((spinner, e) =>
            {
                var of = spinner.TemplatedParent is Control owner ? AutomationProperties.GetName(owner) : null;
                if (string.IsNullOrEmpty(of))
                {
                    return; // a spinner of no named box: the test of every control's name says so
                }

                AutomationProperties.SetIsControlElementOverride(spinner, true); // it can take the focus, so it must be seen
                AutomationProperties.SetName(spinner, $"{of}: step up or down");
                if (e.NameScope.Find<RepeatButton>("PART_IncreaseButton") is { } up)
                {
                    AutomationProperties.SetName(up, $"{of}: one more");
                }

                if (e.NameScope.Find<RepeatButton>("PART_DecreaseButton") is { } down)
                {
                    AutomationProperties.SetName(down, $"{of}: one fewer");
                }
            });
        }

        return NamedParts();
    }

    private static Styles NamedParts() =>
    [
        new Style(x => x.OfType<ScrollBar>())
        {
            Setters = { new Setter(AutomationProperties.AccessibilityViewProperty, AccessibilityView.Raw) },
        },
        new Style(x => x.OfType<ScrollBar>().Template().OfType<RepeatButton>())
        {
            Setters = { new Setter(AutomationProperties.AccessibilityViewProperty, AccessibilityView.Raw) },
        },
        new Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>())
        {
            Setters = { new Setter(AutomationProperties.AccessibilityViewProperty, AccessibilityView.Raw) },
        },
    ];
}
