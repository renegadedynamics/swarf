using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// "How sure?", under the figures of the inspector, Measure and Check fit (step 28 of docs/kerf-features.md): a few quiet words that ask nothing of
/// a maker who doesn't wonder. Opened, it says how sure Kerf is of the shapes the figures are of and why, and offers the close check that may
/// prove more, off the app's thread and stoppable. Something a close check found wrong is said whether it is open or not.
/// </summary>
public sealed class HowSureView : UserControl
{
    private readonly AppStore _store;
    private readonly string _name;
    private readonly StackPanel _panel = new() { Spacing = Tokens.SpaceXs };
    private readonly StackPanel _said = new() { Spacing = Tokens.SpaceXs };
    private readonly Button _ask;
    private bool _open;
    private Figured _of = Figured.Nothing;
    private Func<Sureness, IReadOnlyList<string>> _because = _ => [];
    private IReadOnlyList<string> _warned = [];
    private IReadOnlyList<string> _more = [];

    /// <param name="store">The app's state: a check that lands is posted to it, and drawn again.</param>
    /// <param name="name">What its controls are named after, for tests and assistive technology: whose figures they are.</param>
    /// <param name="figures">Whose figures it is of, in words ("the inspector's figures").</param>
    public HowSureView(AppStore store, string name, string figures)
    {
        (_store, _name) = (store, name);
        _ask = new Button
        {
            Content = Ui.Text(Sure.Question, Tokens.TextSmall, Tokens.Muted), Padding = new Thickness(0, 1), MinHeight = 0, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Classes = { "flat" }, HorizontalAlignment = HorizontalAlignment.Left, Name = $"{name}.howSure",
        }.Named($"{Sure.Question} {figures}");
        ToolTip.SetTip(_ask, "Whether these figures are exact, proved or measured, and why");
        _ask.Click += (_, _) =>
        {
            _open = !_open;
            Build();
        };
        _panel.Children.Add(_ask);
        _panel.Children.Add(_said);
        Content = _panel;
        IsVisible = false;
        store.Changed += (before, after) =>
        {
            if (before.ChecksLanded != after.ChecksLanded || (_open && before.Graph.Settings.Length != after.Graph.Settings.Length))
            {
                Build();
            }
        };
    }

    /// <summary>Says how sure a node's figures are; none hides it. It stays open or closed as the maker left it.</summary>
    /// <param name="node">The node.</param>
    /// <param name="of">What the figures are read from.</param>
    /// <param name="more">What else there is to say of the figures, a sentence each.</param>
    public void Of(NodeId node, Figured of, IReadOnlyList<string>? more = null)
    {
        var s = _store.State;
        Of(of, least => Sure.Because(s, node, least), more, Sure.Warned(s, node));
    }

    /// <summary>The same, given what is said of the steps.</summary>
    /// <param name="of">What the figures are read from.</param>
    /// <param name="because">The names of the steps that leave them no surer than a class.</param>
    /// <param name="more">What else there is to say of the figures, a sentence each.</param>
    /// <param name="warned">The names of the steps with a warning.</param>
    public void Of(Figured of, Func<Sureness, IReadOnlyList<string>> because, IReadOnlyList<string>? more = null, IReadOnlyList<string>? warned = null)
    {
        (_of, _because, _more, _warned) = (of, because, more ?? [], warned ?? []);
        Build();
    }

    private void Build()
    {
        _said.Children.Clear();
        var sure = HowSure.Of(_of);
        IsVisible = sure is not null;
        if (sure is null)
        {
            return;
        }

        var settings = _store.State.Graph.Settings;
        foreach (var wrong in sure.Wrong)
        {
            _said.Children.Add(Words($"Checked closely, and wrong: {InWords.In(wrong, settings)}.", Tokens.Warning, "wrong"));
        }

        if (!_open)
        {
            return;
        }

        _said.Children.Add(Words(InWords.In(sure.Said(_because((sure.Rest ?? sure).Class), _warned), settings), Tokens.Text, "said"));
        foreach (var more in _more)
        {
            _said.Children.Add(Words(more, Tokens.Muted, "more"));
        }

        // An exact shape has nothing a check could add; nor has one already checked.
        if (!sure.CanCheck)
        {
            return;
        }

        if (_of.Shapes.Any(CloseChecks.Running))
        {
            _said.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS,
                Children = { Words("Checking closely…", Tokens.Muted, "checking"), Small("Stop", "stop", () => CloseChecks.Stop(_of.Shapes)) },
            });
        }
        else if (!_store.ChecksClosely)
        {
            _said.Children.Add(Words("Swarf on the desktop can check it closely: here everything would stand still while it did.", Tokens.Muted, "elsewhere"));
        }
        else
        {
            var check = Small("Check closely", "check", () =>
            {
                CloseChecks.Ask(_of.Shapes);
                Build();
            });
            ToolTip.SetTip(check, "Kerf looks at every edge again, and proves it where it can. It can take as long as the shape took to make; you can go on working, or stop it.");
            _said.Children.Add(check);
        }
    }

    private TextBlock Words(string text, string colour, string which)
    {
        var words = Ui.Text(text, Tokens.TextSmall, colour);
        (words.TextWrapping, words.TextTrimming, words.Name) = (TextWrapping.Wrap, TextTrimming.None, $"{_name}.howSure.{which}");
        return words;
    }

    private Button Small(string text, string which, Action click)
    {
        var button = new Button
        {
            Content = Ui.Text(text, Tokens.TextSmall), Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = $"{_name}.howSure.{which}",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.Click += (_, _) => click();
        return button;
    }
}
