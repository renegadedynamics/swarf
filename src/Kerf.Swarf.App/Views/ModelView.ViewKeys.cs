using System.Numerics;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The view's commands the key sets need (the roadmap's keys step 2; C15's common core, Views): the standard views, looking
/// square at the picked face, fitting the selection, the section by a key, and the status line's word for a repeat. Each
/// is a palette command first; these are what they do, and why each can't be done now.
/// </summary>
public sealed partial class ModelView
{
    // A passing note on the status line ("Repeated: Fillet", which dimension D chose), and the timer that takes it away.
    private string? _note;
    private Avalonia.Threading.DispatcherTimer? _noteTimer;

    /// <summary>How long a passing note stays on the status line: long enough to read once the node it names has landed.</summary>
    public static readonly TimeSpan NoteTime = TimeSpan.FromSeconds(6);

    /// <summary>The passing note on the status line now, if any.</summary>
    public string? Note => _note;

    /// <summary>How many notes have been shown, so a caller can tell whether a command it ran said one.</summary>
    public int NoteCount { get; private set; }

    /// <summary>A command made or edited something by a choice of its own: hooked to by the window, so Repeat counts every
    /// way in (the sketch bar's constraints, which act on the store directly), by the command's id.</summary>
    public event Action<string>? Made;

    /// <summary>Says something passing on the status line, and to assistive technology: "Repeated: Fillet" (D7), or which
    /// dimension D chose. It stays for <see cref="NoteTime"/>, whatever lands meanwhile, then goes; a new one replaces it.</summary>
    public void ShowNote(string text)
    {
        _note = text;
        NoteCount++;
        _noteTimer?.Stop();
        _noteTimer = new Avalonia.Threading.DispatcherTimer { Interval = NoteTime };
        _noteTimer.Tick += (_, _) =>
        {
            _noteTimer?.Stop();
            _note = null;
            ShowStatus();
        };
        _noteTimer.Start();
        ShowStatus();
        Kerf.Swarf.Theme.Announcer.Say(this, text);
    }

    /// <summary>Rolls the view by degrees, clockwise positive (the roll ruling in C15), the status line saying it at once,
    /// though a quarter turn is still moving there.</summary>
    public void Roll(float degrees)
    {
        Session.Roll(degrees);
        ShowStatus();
    }

    /// <summary>What the arrows do in the view, said on the status line where an arrow chord has nothing here (Alt+Down,
    /// Alt+Shift with Up and Down, Ctrl+Alt+Shift with any, and any other the view has no row for): the view owns every
    /// arrow chord with its focus, so none moves the node from it (Keys 5: one rule).</summary>
    public static readonly Kerf.Swarf.State.Words AltArrowsWords = new(
        $"The view has nothing on that key: the arrows turn it, {Kerf.Swarf.State.KeyText.Key("view.pan-left")} and the like pan it, " +
        $"{Kerf.Swarf.State.KeyText.Key("view.roll-left")} and {Kerf.Swarf.State.KeyText.Key("view.roll-right")} roll it and " +
        $"{Kerf.Swarf.State.KeyText.Key("view.level")} levels it. In the graph, Alt or Ctrl+Shift with the arrows moves the node.");

    /// <summary>Says <see cref="AltArrowsWords"/> on the status line, filled with the keys as they are now.</summary>
    public void SayAltArrows() => ShowNote(Keys.Fill(AltArrowsWords) ?? "");

    /// <summary>Levels the view, the status line saying so at once.</summary>
    public void Level()
    {
        Session.Level();
        ShowStatus();
    }

    /// <summary>Looks at the whole model from a standard view.</summary>
    public void Look(StandardView view)
    {
        Session.Look(view);
        ShowStatus(); // upright: the roll said no more
    }

    /// <summary>Why the picked face can't be looked square at now, or null where it can: one face, picked alone.</summary>
    public static string? FaceOnUnavailable(AppState s) => s.Picked.Count switch
    {
        0 => "Pick a face first: this turns the view to look square at it.",
        1 when s.Picked.Single().Kind == ElementKind.Face => null,
        1 => "Pick a face: the view looks square at a face, not at an edge or a vertex.",
        _ => "Pick one face alone: the view looks square at one face at a time.",
    };

    /// <summary>Turns the view to look square at the one face picked, at the point it was clicked where it was; again, from
    /// the other side. Says why where it can't.</summary>
    public void FaceOnPicked(Action<string> say)
    {
        var s = _store.State;
        if (FaceOnUnavailable(s) is { } why)
        {
            say(why);
            return;
        }

        var face = s.Picked.Single();
        Vector3? at = _clicked is { } c && c.Face == face ? c.At + Session.Scene.OffsetOf(face.Item) : null;
        if (!Session.FaceOn(face, at))
        {
            // Wrong must be loud: a face picked that the view hasn't drawn (it's still being worked out) isn't looked at quietly.
            say("The picked face isn't drawn yet, so the view can't turn to it: try again once the model is shown.");
        }

        ShowStatus(); // N's steps roll the view: said at once
    }

    /// <summary>The box of what's selected, as drawn: the picks, else the selected nodes' shapes; empty where there's
    /// nothing of either drawn.</summary>
    public Scene.Bounds SelectionBounds(AppState s)
    {
        if (s.Picked.Count > 0)
        {
            return Session.Scene.BoundsOf(s.Picked);
        }

        var box = Scene.Bounds.Empty;
        foreach (var item in State.Bodies.Drawn(State.Shown.For(s)).Where(i => i.Node is { } node && s.Selection.Nodes.Contains(node)))
        {
            if (Session.Scene.Find(item.Id) is { } drawn)
            {
                box = box.Union(drawn.Bounds.Moved(Session.Scene.OffsetOf(item.Id)));
            }
        }

        return box;
    }

    /// <summary>Why the selection can't be fitted now, or null where it can.</summary>
    public string? FitSelectionUnavailable(AppState s) => SelectionBounds(s).IsEmpty
        ? s.Picked.Count > 0 || s.Selection.Nodes.Count > 0
            ? "What's selected isn't drawn in the view (it is still being worked out, or it has no shape), so there's nothing of it to fit."
            : "Nothing is picked or selected to fit: pick faces or edges, or select a node. Fit the model in the view fits it all."
        : null;

    /// <summary>Looks at what's selected, from where the view looks now: the picks, else the selected nodes' shapes.</summary>
    public void FitSelection(Action<string> say)
    {
        var s = _store.State;
        if (FitSelectionUnavailable(s) is { } why)
        {
            say(why);
            return;
        }

        Session.Fit(SelectionBounds(s));
    }

    /// <summary>
    /// The section by a key (Onshape's Shift+X): with none, a section square to the axis nearest the line of sight,
    /// through the middle of the model, cutting away the half nearer the eye so the cut faces the view; with a section
    /// plane or box, none. A section square to a picked face at any angle is for later (the roadmap).
    /// </summary>
    public void SectionToggle()
    {
        var v = _store.State.View;
        if (v.Section is not null || v.SectionBox is not null)
        {
            _store.Dispatch(st => Commands.View(st, o => o with { Section = null, SectionBox = null, SectionFlipped = false }));
            return;
        }

        var pose = Session.Destination;
        var (axis, along) = Nearest(Camera.ForwardOf(pose.Yaw, pose.Pitch));
        var bounds = Session.Scene.Bounds;
        var middle = bounds.IsEmpty ? 0 : axis switch { SectionAxis.X => bounds.Centre.X, SectionAxis.Y => bounds.Centre.Y, _ => bounds.Centre.Z };
        // Looking along +axis, the near half is below the middle: keep what's above (flipped); looking along −axis, the
        // reverse.
        _store.Dispatch(st => Commands.View(st, o => o with { Section = axis, SectionAt = middle, SectionFlipped = along > 0, SectionBox = null }));
    }

    // The axis a direction is nearest, and its component along it; a tie goes to the first of X, Y and Z.
    internal static (SectionAxis Axis, float Along) Nearest(Vector3 direction)
    {
        var (ax, ay, az) = (MathF.Abs(direction.X), MathF.Abs(direction.Y), MathF.Abs(direction.Z));
        return ax >= ay && ax >= az ? (SectionAxis.X, direction.X) : ay >= az ? (SectionAxis.Y, direction.Y) : (SectionAxis.Z, direction.Z);
    }
}
