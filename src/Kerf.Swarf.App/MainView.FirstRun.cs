using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

/// <summary>One answer to the first-run question: what the maker reads, and the navigation and key set it chooses.</summary>
public sealed record FirstRunAnswer(string Label, string Navigation, string Keys);

/// <summary>
/// The first-run question (C15's keys and navigation, D10): "Which CAD program are you used to?", setting both Navigation
/// as in… and Keys as in…; on a Mac, then "Trackpad or mouse?" (point 5 of the keys batch). The answers and where they're
/// kept, apart from the window, so the guide and the tests read the same list.
/// </summary>
public static class FirstRun
{
    /// <summary>The preference the program question's answer is kept in: <c>answered</c>, or <c>later</c> (asked again at
    /// the next start).</summary>
    public const string ProgramPreference = "first-run.program";

    /// <summary>The preference the Mac's trackpad question's answer is kept in: <c>answered</c>, or <c>later</c>.</summary>
    public const string PointerPreference = "first-run.pointer";

    public const string Question = "Which CAD program are you used to?";

    public const string PointerQuestion = "Trackpad or mouse?";

    /// <summary>The answers, in the order offered: a program with no key set gets its preset and Swarf's own keys (D10).
    /// "None, or I'm new" is the default: Swarf's own.</summary>
    public static IReadOnlyList<FirstRunAnswer> Answers { get; } =
    [
        new("Fusion", "fusion", "fusion"),
        new("Onshape", "onshape", "onshape"),
        new("SOLIDWORKS", "solidworks", "solidworks"),
        new("FreeCAD", "freecad", "freecad"),
        new("Tinkercad or Shapr3D", "onshape", KeyTable.SwarfsOwn),
        new("Blender, Creo, NX or SketchUp", "blender", KeyTable.SwarfsOwn),
        new("Plasticity", "plasticity", KeyTable.SwarfsOwn),
        new("None, or I'm new", "swarf", KeyTable.SwarfsOwn),
    ];
}

public sealed partial class MainView
{
    // ----- The first-run question (D10): asked by the desktop and the browser heads, never by the window by itself

    // The question in the banner while it waits, so a change made on the keys page meanwhile can withdraw it.
    private string? _firstRunAsked;

    /// <summary>Whether the first-run question is waiting in the banner (for tests).</summary>
    internal bool FirstRunWaiting => _firstRunAsked is not null;

    /// <summary>
    /// Asks the first-run question (D10) where it hasn't been answered: called by the desktop and the browser heads, once
    /// the window is up, never by the window itself, so the VS Code viewer, the command line and the tests never ask. It
    /// waits its turn in the banner and holds up nothing: whatever the maker does meanwhile is done. A maker who already
    /// chose a way of moving the view, a key set or keys of their own isn't asked; one who answered Ask me later is asked
    /// again at the next start.
    /// </summary>
    public void AskFirstRun()
    {
        if (Preferences is not { } kept)
        {
            return;
        }

        // Whether the maker chose already is asked only of one from before the question (nothing kept of it): once it has
        // been shown, a checkbox ticked on the keys page (which keeps the navigation and the keys whole) never silences it.
        var program = kept.Get(FirstRun.ProgramPreference);
        if (program is null ? !ChoseAlready(kept) : program != Answered)
        {
            AskProgram();
        }
        else
        {
            AskPointer();
        }
    }

    // What a maker kept before the question existed, or set on the keys page: then they've chosen already.
    private static bool ChoseAlready(State.IPreferences kept) =>
        !string.IsNullOrEmpty(kept.Get(NavigationKey)) || !string.IsNullOrEmpty(kept.Get(KeyTable.SetPreference)) ||
        !string.IsNullOrEmpty(kept.Get(KeyTable.Preference));

    private void AskProgram()
    {
        // Shown, and so put off until answered: a run that ends with it unanswered asks again next time. Unless another
        // Swarf running at once (a second window, a second tab) has had it answered since this one read the preferences:
        // then it isn't asked here, and that answer isn't put back to later.
        if (Preferences?.SetUnless(FirstRun.ProgramPreference, Later, Answered) == false)
        {
            TakeUpKeys(); // the answer's keys and mouse, kept there
            AskPointer();
            return;
        }

        BannerMessage? asked = null;
        var text = Ui.Text(FirstRun.Question + " Swarf's keys and mouse can work as theirs do. Keys and navigation… in the palette changes it later.");
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var answers = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = Tokens.SpaceS };
        foreach (var answer in FirstRun.Answers)
        {
            var button = Ui.Button(answer.Label, () =>
            {
                Dealt(asked);
                _firstRunAsked = null;
                AnswerFirstRun(answer);
            }, accent: answer.Keys == KeyTable.SwarfsOwn && answer.Navigation == "swarf");
            button.Name = $"FirstRun.{answer.Navigation}.{answer.Keys}";
            Avalonia.Automation.AutomationProperties.SetName(button, answer.Label);
            answers.Children.Add(button);
        }

        void PutOff()
        {
            Dealt(asked);
            _firstRunAsked = null;
            if (PutOffAgain(FirstRun.ProgramPreference))
            {
                Model.ShowNote("Keys and navigation… in the palette chooses a CAD program's keys and mouse at any time; Swarf asks again next time.");
            }
            else
            {
                TakeUpKeys(); // the answer's keys and mouse, kept there
                Model.ShowNote(AnsweredInAnother);
            }
        }

        var later = Ui.Button("Ask me later", PutOff);
        later.Name = "FirstRunLater";
        answers.Children.Add(later);
        asked = Say(new BannerMessage(FirstRun.Question, new StackPanel { Spacing = Tokens.SpaceS, Children = { text, answers } }, Waits: true, Question: true)
        {
            Escape = PutOff,
        });
        _firstRunAsked = FirstRun.Question;
    }

    private const string Later = "later", Answered = "answered";

    private const string AnsweredInAnother = "It was answered in another Swarf window meanwhile, so it isn't asked again; the keys and mouse chosen there " +
                                             "are used here too. Keys and navigation… in the palette changes them.";

    // Ask me later: kept as put off unless another Swarf running at once had it answered meanwhile, read afresh now, never
    // as this run read it at the start, so Later here can't undo an answer there. Returns whether it is put off.
    private bool PutOffAgain(string preference) => Preferences?.SetUnless(preference, Later, Answered) != false;

    /// <summary>The first-run question answered (as its button does): the navigation and the key set chosen, each as the
    /// keys page chooses it, the maker's own keys kept where the set clashes with them (D8's default) and how many said;
    /// then, on a Mac, the trackpad question.</summary>
    internal void AnswerFirstRun(FirstRunAnswer answer)
    {
        Preferences?.Set(FirstRun.ProgramPreference, Answered);
        var preset = Navigation.Find(answer.Navigation) ?? Navigation.Swarf;
        Steer(Model.Session.Navigation with { Preset = preset });
        var said = new List<string>();
        if (KeySets.Find(answer.Keys) is { } set)
        {
            var leaving = _keys.KeepingWhatIsKeptOut();
            var clashes = leaving.Clashes(set);
            KeepKeys(leaving.WithSet(set).KeptOver(set, clashes));
            if (clashes.Count > 0)
            {
                said.Add($"{clashes.Count} of {(set.IsSwarfsOwn ? "Swarf's own keys" : $"the keys as in {set.Program}")} clash with keys of your own, so yours are kept: " +
                         "Keys and navigation… in the palette marks each.");
            }
        }

        // Said once, where it's changed (D10), on the status line; a clash in the banner too, as it mustn't pass unseen.
        var keys = KeySets.Find(answer.Keys) is { IsSwarfsOwn: false } chosen ? $"keys as in {chosen.Program}" : "Swarf's own keys";
        var mouse = preset.Key == Navigation.Swarf.Key ? "Swarf's own mouse" : $"the mouse as in {preset.Program}";
        Model.ShowNote($"{Capital(keys)} and {mouse}: Keys and navigation… in the palette changes them.");
        foreach (var clash in said)
        {
            ShowMessage(clash, error: false, warning: true);
        }

        AskPointer();
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    // On a Mac only, as Avalonia can't tell a trackpad from a wheel (point 5 of the keys batch): never guessed.
    private void AskPointer()
    {
        // Asked once the program question is answered (here or on the keys page), never of a maker who chose before the
        // question existed, nor while the program question is put off; put off at once, as the program question is, unless
        // another Swarf answered it meanwhile.
        if (Platform != KeyPlatform.Mac || Preferences is not { } kept || kept.Get(FirstRun.PointerPreference) == Answered ||
            kept.Get(FirstRun.ProgramPreference) != Answered || !kept.SetUnless(FirstRun.PointerPreference, Later, Answered))
        {
            return;
        }

        BannerMessage? asked = null;
        void Answer(bool? trackpad)
        {
            Dealt(asked);
            _firstRunAsked = null;
            if (trackpad is not { } yes)
            {
                if (!PutOffAgain(FirstRun.PointerPreference))
                {
                    TakeUpKeys(); // the answer's trackpad setting, kept there
                    Model.ShowNote(AnsweredInAnother);
                }

                return;
            }

            kept.Set(FirstRun.PointerPreference, Answered);
            Steer(Model.Session.Navigation with { Trackpad = yes });
            Model.ShowNote(yes ? "A trackpad: two fingers orbit, with Shift they pan, a pinch zooms. Keys and navigation… in the palette changes it."
                               : "A mouse: the wheel zooms. Keys and navigation… in the palette changes it.");
        }

        var text = Ui.Text(FirstRun.PointerQuestion + " Swarf can't tell them apart: with a trackpad two fingers orbit the view and a pinch zooms; with a mouse the wheel zooms.");
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = "BannerText";
        var trackpad = Ui.Button("Trackpad", () => Answer(true), accent: true);
        trackpad.Name = "FirstRunTrackpad";
        var mouse = Ui.Button("Mouse", () => Answer(false));
        mouse.Name = "FirstRunMouse";
        var later = Ui.Button("Ask me later", () => Answer(null));
        later.Name = "FirstRunPointerLater";
        asked = Say(new BannerMessage(FirstRun.PointerQuestion, new StackPanel
        {
            Spacing = Tokens.SpaceS,
            Children = { text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { trackpad, mouse, later } } },
        }, Waits: true, Question: true)
        {
            Escape = () => Answer(null),
        });
        _firstRunAsked = FirstRun.PointerQuestion;
    }

    // A way of moving the view or a key set chosen on the keys page while the question waits answers it: withdrawn, quietly,
    // as the maker has found where it's changed.
    private void FirstRunAnsweredElsewhere(string question)
    {
        if (_firstRunAsked is not { } asked || asked != question)
        {
            return;
        }

        _firstRunAsked = null;
        Preferences?.Set(asked == FirstRun.Question ? FirstRun.ProgramPreference : FirstRun.PointerPreference, Answered);
        WithdrawMessage(asked);
    }
}
