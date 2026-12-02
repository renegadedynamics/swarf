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
    // What the status line says after a repeat ("Repeated: Fillet"), and the graph it was said for: said until the graph
    // changes again, so it never outlives the edit it names.
    private (string Title, object Graph)? _repeated;

    /// <summary>What the last repeat repeated, while it is the last edit: the status line's "Repeated: …".</summary>
    public string? Repeated => _repeated is { } r && ReferenceEquals(r.Graph, _store.State.Graph) ? r.Title : null;

    /// <summary>Says on the status line that a command was repeated (D7), until the graph changes again.</summary>
    public void SayRepeated(string title)
    {
        _repeated = (title, _store.State.Graph);
        ShowStatus();
    }

    /// <summary>Looks at the whole model from a standard view.</summary>
    public void Look(StandardView view) => Session.Look(view);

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
