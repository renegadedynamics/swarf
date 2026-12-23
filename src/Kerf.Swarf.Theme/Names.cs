using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Kerf.Swarf.Theme;

// What a control is called for assistive technology (a screen reader, voice control, a switch): the words a maker who
// can't see the screen hears in place of the picture or the label beside it. Every name comes through here or from the
// control's own visible words (a button's text, a field's label tied to it), so the rule is in one place (C26).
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
    /// Sets the words a sighted maker reads on hovering: never given to assistive technology by themselves. Avalonia
    /// gives a tooltip of text as a control's help, so a name was read twice ("Undo", help "Undo (Ctrl+Z)") and the
    /// shortcut came back; the tooltip is set as a block of text instead, and the help is said on purpose
    /// (<see cref="Tip{T}"/>, <see cref="Explained{T}"/>).
    /// </summary>
    public static T Tooltip<T>(this T control, string? words) where T : Control
    {
        ToolTip.SetTip(control, words is null ? null : new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
        return control;
    }

    /// <summary>The words of a tooltip set by <see cref="Tooltip{T}"/> or <see cref="Tip{T}"/>, or of one set as text.</summary>
    public static string? TooltipWords(Control control) => ToolTip.GetTip(control) switch
    {
        TextBlock t => t.Text,
        var tip => tip?.ToString(),
    };

    /// <summary>
    /// A control's tooltip and its name for assistive technology from one source, so the two can't drift apart: the
    /// tooltip is the name, then its keys in brackets, then the help after a colon ("Undo (Ctrl+Z)", "Attach a picture or
    /// a PDF: a photo of the object…"); the name is the name alone, the keys its accelerator key, and the help only what
    /// the tooltip says beyond the name, or nothing. For a control shown only as a picture (an icon button, an eye), or
    /// whose tooltip is all that says what it is.
    /// </summary>
    public static T Tip<T>(this T control, string name, string? keys = null, string? help = null) where T : Control
    {
        control.Tooltip(Tipped(name, keys, help));
        AutomationProperties.SetHelpText(control, help);
        return control.Named(name, keys);
    }

    /// <summary>
    /// Words shown with signs that read well by eye and badly aloud, as a screen reader says them: a step's arrow
    /// ("edges › parallel to Z") becomes ", then", and a dot between parts ("Top edges · 4") a comma.
    /// </summary>
    public static string Spoken(string shown) =>
        shown.Replace(" › ", ", then ", StringComparison.Ordinal).Replace(" · ", ", ", StringComparison.Ordinal);

    /// <summary>A tooltip's words as <see cref="Tip{T}"/> writes them, for a test or a control that shows them elsewhere.</summary>
    public static string Tipped(string name, string? keys = null, string? help = null) =>
        name + (keys is null ? "" : $" ({keys})") + (help is null ? "" : $": {help}");

    /// <summary>
    /// A control with words of its own, and a tooltip that says more (<paramref name="help"/>, then its keys in
    /// brackets): the help is its help, without the keys, which are its accelerator key; nothing is said twice.
    /// </summary>
    public static T Explained<T>(this T control, string? help, string? keys = null) where T : Control
    {
        control.Tooltip(help is null ? keys is null ? null : $"({keys})" : keys is null ? help : $"{help} ({keys})");
        AutomationProperties.SetHelpText(control, help);
        if (keys is not null)
        {
            AutomationProperties.SetAcceleratorKey(control, keys);
        }

        return control;
    }

    /// <summary>What a control is of a field with a label of its own, where it is one of several (a vector's x, where an
    /// input is taken from): it is called by the label and this (<see cref="Labelled"/>).</summary>
    public static readonly AttachedProperty<string?> PartProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Part", typeof(Ui));

    /// <summary>Marks <paramref name="control"/> as the part <paramref name="part"/> of its field (<see cref="PartProperty"/>).</summary>
    public static T Part<T>(this T control, string part) where T : Control
    {
        control.SetValue(PartProperty, part);
        return control;
    }

    /// <summary>Marks a line of text that says something about a field's control ("Selects 1 edge.", "Needs a solid.",
    /// "Not given: its default … is used."): <see cref="Labelled"/> makes it that control's help.</summary>
    public static readonly AttachedProperty<bool> NoteProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Note", typeof(Ui));

    /// <summary>Marks <paramref name="text"/> as a note about its field's control (<see cref="NoteProperty"/>).</summary>
    public static T Note<T>(this T text) where T : TextBlock
    {
        text.SetValue(NoteProperty, true);
        return text;
    }

    /// <summary>
    /// Ties the controls of a field to its visible label, so assistive technology calls them by the words a sighted
    /// maker reads beside them, never a second, different name: the one control a maker types in or chooses with is
    /// labelled by it (LabeledBy, so the label is the one source); where there are several, each marked as a part
    /// (<see cref="Part{T}"/>) is called by the label and its part ("By: x", "Length: taken from"), and the one not marked
    /// is labelled by it. A control named already (a selector's own fields) is left as it is. The field's notes
    /// (<see cref="Note{T}"/>) are the help of the control labelled, so coming to it says them.
    /// </summary>
    public static void Labelled(TextBlock label, Control editor)
    {
        var all = new[] { editor }.Concat(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(editor).OfType<Control>()).ToList();
        var fields = all
            .Where(c => c is TextBox or ComboBox or NumericUpDown or CheckBox or Slider or ToggleSwitch &&
                        string.IsNullOrEmpty(AutomationProperties.GetName(c)) && AutomationProperties.GetLabeledBy(c) is null)
            .ToList();
        Control? tied = null;
        foreach (var c in fields)
        {
            if (c.GetValue(PartProperty) is { } part && fields.Count > 1)
            {
                AutomationProperties.SetName(c, $"{label.Text}: {part}");
            }
            else if (tied is null)
            {
                AutomationProperties.SetLabeledBy(c, label);
                tied = c;
            }
        }

        var notes = string.Join(" ", all.OfType<TextBlock>().Where(t => t.GetValue(NoteProperty) && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text));
        // About the control labelled, or where every control is named already (a selector's own), the first of them.
        if ((tied ?? fields.FirstOrDefault() ?? all.FirstOrDefault(c => c is TextBox or ComboBox or NumericUpDown or CheckBox or Slider or ToggleSwitch or Avalonia.Controls.Button)) is { } about &&
            notes.Length > 0)
        {
            AutomationProperties.SetHelpText(about, notes);
        }
    }

    /// <summary>
    /// Says a line under a control that refuses what was typed ("\"abc mm\" can't be read: …"), or that something about
    /// it changed: the line is the control's help for as long as it shows, so coming back to the control says it again,
    /// and it is announced at once as it appears (<see cref="Announcer"/>). Null takes it away.
    /// </summary>
    public static void Refuse(Control about, string? words)
    {
        AutomationProperties.SetHelpText(about, words);
        if (words is not null)
        {
            Announcer.Say(about, words, urgent: true);
        }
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
    /// Names a pane a maker moves by (the sidebar, the graph's pane, the inspector, the view's bar): a group, or a landmark
    /// where it is one, so a screen reader's list of landmarks or its headings move from pane to pane.
    /// </summary>
    public static T Pane<T>(this T control, string name, AutomationLandmarkType? landmark = null) where T : Control
    {
        AutomationProperties.SetIsControlElementOverride(control, true);
        AutomationProperties.SetControlTypeOverride(control, AutomationControlType.Group);
        AutomationProperties.SetLandmarkType(control, landmark);
        return control.Named(name);
    }

    /// <summary>
    /// A tooltip that begins with the control's name ("Hide pair: …", "Fully constrained: …"): shown as it is, with only
    /// what it says beyond the name as the control's help, so the name isn't read twice.
    /// </summary>
    public static T TipBeyond<T>(this T control, string? tooltip, string name) where T : Control
    {
        control.Tooltip(tooltip);
        var beyond = tooltip is not null && tooltip.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            ? tooltip[name.Length..].TrimStart(' ', ':', ',', '.', ';')
            : tooltip;
        AutomationProperties.SetHelpText(control, string.IsNullOrWhiteSpace(beyond) ? null : beyond);
        return control;
    }

    /// <summary>Marks a panel of drawn rows (<see cref="ListRow"/>) as a list named for what it is, so its rows sit in
    /// a list a screen reader can name and count, not in a scroller.</summary>
    public static T ListOf<T>(this T control, string name) where T : Control
    {
        AutomationProperties.SetIsControlElementOverride(control, true);
        AutomationProperties.SetControlTypeOverride(control, AutomationControlType.List);
        return control.Named(name);
    }

    private static bool s_partsNamed;

    /// <summary>
    /// The names of the toolkit's own parts, which Swarf doesn't build: a scroll bar and its arrows are hidden from
    /// assistive technology, as the scroller offers scrolling to it and the focus scrolls what it lands on into view; a
    /// number box's text is called by the box's own name (it is where the focus goes), and its step buttons by that name
    /// and which way they step, however the box is named (its own name or a label), and again if that changes.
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
                var up = e.NameScope.Find<RepeatButton>("PART_IncreaseButton");
                var down = e.NameScope.Find<RepeatButton>("PART_DecreaseButton");
                AutomationProperties.SetIsControlElementOverride(spinner, true); // it can take the focus, so it must be seen
                if (spinner.TemplatedParent is not Control owner)
                {
                    return;
                }

                void Name()
                {
                    var of = ControlAutomationPeer.CreatePeerForElement(owner).GetName();
                    if (string.IsNullOrWhiteSpace(of))
                    {
                        return; // a box of no name: the test of every control's name says so
                    }

                    AutomationProperties.SetName(spinner, $"{of}: step up or down");
                    if (up is not null)
                    {
                        AutomationProperties.SetName(up, $"{of}: one more");
                    }

                    if (down is not null)
                    {
                        AutomationProperties.SetName(down, $"{of}: one fewer");
                    }
                }

                Name();
                owner.PropertyChanged += (_, change) =>
                {
                    if (change.Property == AutomationProperties.NameProperty || change.Property == AutomationProperties.LabeledByProperty)
                    {
                        Name();
                    }
                };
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

/// <summary>
/// A push button that folds something open or shut (what waits on a problem, Kerf's words): to assistive technology a
/// button with an expand state, so whether it is open is its state, never a word in its name. Drawn and keyed as a
/// plain button (<see cref="Ui.Kinds"/>).
/// </summary>
public sealed class FoldButton : Button
{
    private bool _expanded;

    /// <summary>Whether what it folds is open now; a change is told to the platform.</summary>
    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (value == _expanded)
            {
                return;
            }

            _expanded = value;
            (ControlAutomationPeer.FromElement(this) as FoldPeer)?.Told(!value, value);
        }
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override AutomationPeer OnCreateAutomationPeer() => new FoldPeer(this);

    private sealed class FoldPeer(FoldButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public void Told(bool was, bool now) => RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            was ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed, now ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);

        public ExpandCollapseState ExpandCollapseState => owner.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => false;

        public void Expand()
        {
            if (!owner.IsExpanded)
            {
                Invoke();
            }
        }

        public void Collapse()
        {
            if (owner.IsExpanded)
            {
                Invoke();
            }
        }
    }
}

/// <summary>
/// A row of a list Swarf draws itself (a node of the graph, a result of the palette, a problem): to assistive
/// technology a list item, with its words as its name, whether it is selected as its selection, whether it is open as
/// its expand state where it folds, and its place among its list's rows. Without it a drawn row is nothing to a screen
/// reader, its texts read one by one with nothing to say they belong together. A list that is built again (the graph's,
/// at every change) keeps each row by what it stands for (<see cref="Key"/>), so the row a screen reader is on, and its
/// peer, survive the rebuild.
/// </summary>
public sealed class ListRow : Border
{
    private string _words = "";
    private bool _settled;
    private string? _toldWords;

    /// <summary>What the row stands for (a node's id), by which a list that is built again keeps it and tells its
    /// selection: the same key is the same row.</summary>
    public object? Key { get; set; }

    /// <summary>Whether it is the row chosen in its list now (the selected node, the highlighted result).</summary>
    public bool IsSelected { get; set; }

    /// <summary>Whether what it holds is shown (true), folded away (false), or it folds nothing (null).</summary>
    public bool? IsExpanded { get; set; }

    /// <summary>Selects it, as assistive technology's "select" asks: the graph's node selected, the palette's result
    /// highlighted. Never runs anything.</summary>
    public Action? Choose { get; set; }

    /// <summary>Acts on it, as a click or Enter does (the palette's result run); null where a row is only selected.</summary>
    public Action? Invoke { get; set; }

    /// <summary>Folds or opens it, as its arrow does.</summary>
    public Action? Fold { get; set; }

    protected override Type StyleKeyOverride => typeof(Border);

    protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);

    // A shell round a row drawn anew each build (the graph's) is drawn above its siblings exactly as that row asks (a
    // card lifted in a drag): its order among them follows its child's, never a value of its own left from before.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChildProperty)
        {
            if (change.OldValue is Control was)
            {
                was.PropertyChanged -= ChildChanged;
            }

            if (change.NewValue is Control now)
            {
                now.PropertyChanged += ChildChanged;
                SetCurrentValue(ZIndexProperty, now.ZIndex);
            }
        }
    }

    private void ChildChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == ZIndexProperty && sender is Control child && ReferenceEquals(child, Child))
        {
            SetCurrentValue(ZIndexProperty, child.ZIndex);
        }
    }

    /// <summary>Gives the row its words. Their change is told to the platform only for the row selected, only once its
    /// words are settled (<paramref name="settled"/>: never "still being worked out"), and never twice for the same words,
    /// so a list built again at every step of an edit says the selected row's new words once, when its result is in.</summary>
    public void Words(string words, bool settled = true)
    {
        (_words, _settled) = (words, settled);
        AutomationProperties.SetName(this, words);
        if (!settled || !IsSelected || words == _toldWords)
        {
            return;
        }

        var was = _toldWords ?? "";
        _toldWords = words;
        (ControlAutomationPeer.FromElement(this) as RowPeer)?.Raise(AutomationElementIdentifiers.NameProperty, was, words);
    }

    /// <summary>Sets whether the row is selected, telling the platform only if that changes; called after
    /// <see cref="Words"/>. A row newly selected is heard by its selection, with its words as they are: they are told as a
    /// change only once they change again, or, if it was selected while still worked out, once they are settled.</summary>
    /// <param name="selected">Whether it is selected.</param>
    /// <param name="quietly">Whether the change is part of a selection of several made at once (Ctrl+A, Shift+click), which
    /// the list tells once (<see cref="ListPeer.Changed"/>) and the app says once, in words ("3 nodes selected: …"): the
    /// row's state is set true, but not told for each row, which would be heard once per row.</param>
    public void Selected(bool selected, bool quietly = false)
    {
        if (selected == IsSelected)
        {
            return;
        }

        IsSelected = selected;
        _toldWords = selected && _settled ? _words : null;
        if (!quietly)
        {
            (ControlAutomationPeer.FromElement(this) as RowPeer)?.Raise(SelectionItemPatternIdentifiers.IsSelectedProperty, !selected, selected);
        }
    }

    /// <summary>Adds the row to its list's selection, as assistive technology's "add to selection" asks (Ctrl+click's
    /// own); null where the list takes one choice, and adding selects it alone.</summary>
    public Action? Add { get; set; }

    /// <summary>Takes the row out of its list's selection; null where a row is unselected only by choosing another.</summary>
    public Action? Remove { get; set; }

    private sealed class RowPeer(ListRow owner) : ControlAutomationPeer(owner), ISelectionItemProvider, IExpandCollapseProvider, IInvokeProvider
    {
        public void Raise(AutomationProperty property, object? was, object? now) => RaisePropertyChangedEvent(property, was, now);

        public bool IsSelected => owner.IsSelected;

        public ISelectionProvider? SelectionContainer =>
            owner.GetVisualAncestors().OfType<Control>().Select(a => FromElement(a)?.GetProvider<ISelectionProvider>()).FirstOrDefault(p => p is not null);

        public void AddToSelection() => (owner.Add ?? owner.Choose)?.Invoke();

        // In a list of one choice a row is unselected only by choosing another; in one of several (the graph), taken out.
        public void RemoveFromSelection() => owner.Remove?.Invoke();

        public void Select() => owner.Choose?.Invoke();

        void IInvokeProvider.Invoke() => owner.Invoke?.Invoke();

        public ExpandCollapseState ExpandCollapseState => owner.IsExpanded == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => false;

        public void Expand()
        {
            if (owner.IsExpanded == false)
            {
                owner.Fold?.Invoke();
            }
        }

        public void Collapse()
        {
            if (owner.IsExpanded == true)
            {
                owner.Fold?.Invoke();
            }
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        // A row that folds nothing has no expand state to give, and one only selected nothing to invoke.
        protected override object? GetProviderCore(Type providerType) =>
            providerType == typeof(IExpandCollapseProvider) && owner.IsExpanded is null || providerType == typeof(IInvokeProvider) && owner.Invoke is null
                ? null : base.GetProviderCore(providerType);
    }
}

/// <summary>
/// A list Swarf draws itself that holds the keyboard's focus while the arrows move its selection (the graph): to
/// assistive technology a list whose selection is its selected row (each a <see cref="ListRow"/>). The change is told to
/// the platform only when the row selected is another (by its <see cref="ListRow.Key"/>), never because the list was
/// built again. Avalonia 12.1.6 can't move the platform's focus to a row that doesn't hold the keyboard's own (its
/// embedded roots, which would, can't be implemented outside it), so the focus stays on the list itself.
/// </summary>
public sealed class ListPeer : ControlAutomationPeer, ISelectionProvider
{
    private readonly Func<IReadOnlyList<ListRow>> _selected;

    // What the platform was last told is selected: as it is when the peer is made, which the platform reads then.
    private string _told;

    /// <summary>A list of one choice.</summary>
    public ListPeer(Control owner, Func<ListRow?> selected) : this(owner, () => selected() is { } row ? [row] : [], multiple: false)
    {
    }

    /// <summary>A list whose selection may be of several rows (the graph, several nodes selected at once: C26), told as
    /// one change however many rows it adds or takes away.</summary>
    public ListPeer(Control owner, Func<IReadOnlyList<ListRow>> selected, bool multiple) : base(owner)
    {
        _selected = selected;
        CanSelectMultiple = multiple;
        _told = Keys();
    }

    public bool CanSelectMultiple { get; }

    public bool IsSelectionRequired => false;

    public IReadOnlyList<AutomationPeer> GetSelection() => [.. _selected().Select(CreatePeerForElement)];

    // The rows selected, by what they stand for, in order.
    private string Keys() => string.Join("\n", _selected().Select(r => r.Key?.ToString() ?? ""));

    /// <summary>Tells the platform the selection has changed (moved to another row, or several), if it has: once.</summary>
    public void Changed()
    {
        var now = Keys();
        if (now == _told)
        {
            return;
        }

        _told = now;
        RaisePropertyChangedEvent(SelectionPatternIdentifiers.SelectionProperty, null, GetSelection());
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

    protected override bool IsControlElementCore() => true;

    protected override bool IsContentElementCore() => true;
}

/// <summary>
/// The one place the app says what a maker must hear without moving to it (C26): a live region, out of sight and of
/// no size, whose name is the last thing said. Polite by default, at once where it can't wait (a failure, a refusal, a
/// question). An urgent message is always said, even the same words again (a refusal repeated must be heard to have
/// been); a polite one is dropped only if it repeats the one just before it with nothing else said, and nothing done
/// by the maker (a key, a press), between. What is said, and when, is decided by its callers' rules (the app's
/// <c>Announcements</c>); this only says it.
/// </summary>
public sealed class Announcer : Control
{
    private bool _actedSince;

    public Announcer()
    {
        Width = 0;
        Height = 0;
        IsHitTestVisible = false;
        Focusable = false;
    }

    /// <summary>The last thing said.</summary>
    public string Said { get; private set; } = "";

    /// <summary>Raised with each thing said and whether it was urgent, for the tests and the log of what was heard.</summary>
    public event Action<string, bool>? Announced;

    /// <summary>What reads words last before they are said (the app's: a length in them no one wrote in a unit), or null.</summary>
    public static Func<string, string>? Reads { get; set; }

    /// <summary>Says <paramref name="words"/>, unless they are polite and repeat what was just said.</summary>
    public void Say(string words, bool urgent = false)
    {
        words = (Reads?.Invoke(words) ?? words).Trim();
        if (words.Length == 0 || !urgent && words == Said && !_actedSince)
        {
            return;
        }

        var was = Said;
        Said = words;
        _actedSince = false;
        AutomationProperties.SetLiveSetting(this, urgent ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        (ControlAutomationPeer.FromElement(this) as SaidPeer)?.Told(was, words);
        Announced?.Invoke(words, urgent);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // What the maker does between two of the same polite words makes the second news again.
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.AddHandler(KeyDownEvent, (_, _) => _actedSince = true, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
            top.AddHandler(PointerPressedEvent, (_, _) => _actedSince = true, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    /// <summary>The announcer of the window <paramref name="from"/> is in, if it has one.</summary>
    public static Announcer? Of(Visual from) =>
        TopLevel.GetTopLevel(from) is { } top ? top.GetVisualDescendants().OfType<Announcer>().FirstOrDefault() : null;

    /// <summary>Says <paramref name="words"/> through the announcer of the window <paramref name="from"/> is in.</summary>
    public static void Say(Visual from, string words, bool urgent = false) => Of(from)?.Say(words, urgent);

    protected override AutomationPeer OnCreateAutomationPeer() => new SaidPeer(this);

    private sealed class SaidPeer(Announcer owner) : ControlAutomationPeer(owner)
    {
        public void Told(string was, string now) => RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, was, now);

        protected override string? GetNameCore() => owner.Said;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }
}
