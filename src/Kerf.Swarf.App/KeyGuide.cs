using System.Text;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

// Writes the guide's pages of keys from the tables, and handles no key. keys-page: sorts keys, handles none.

/// <summary>
/// The guide's pages of the key sets and the navigation presets (the roadmap's keys step 5), made from the same data the
/// app uses (<see cref="KeySets"/>, <see cref="KeyTable"/>, <see cref="Navigation"/>, <see cref="MouseByKeys"/>,
/// <see cref="FirstRun"/>), so a page can't say other than the app does: a page for each set, with what each key does and
/// why, what then has no key, what a narrower key hides and where a key can't act; and the presets' table, every mouse
/// action by keys, and the first run's answers. The docs tool writes them (tools/Kerf.Swarf.Docs); the tests read them back.
/// Each carries the trademark line. No other program's documentation is copied: the words are Swarf's.
/// </summary>
public static class KeyGuide
{
    /// <summary>The trademark line (C15, point 13 of the keys batch), on the keys page and the guide's pages.</summary>
    public const string Trademarks = "Fusion, Onshape, SOLIDWORKS, FreeCAD and the other programs named here are trademarks of their owners; Swarf isn't connected with them.";

    /// <summary>A key set's page's name in the guide (reference/key-sets/&lt;name&gt;).</summary>
    public static string Slug(KeySet set) => set.Name;

    // The places a page says a set's refused keys for: each head on the platforms whose refusals differ.
    private static readonly (KeyPlace Place, string Said)[] Places =
    [
        (new KeyPlace(KeyHead.Desktop, KeyPlatform.Windows), "On the desktop on Windows"),
        (new KeyPlace(KeyHead.Desktop, KeyPlatform.Linux), "On the desktop on Linux"),
        (new KeyPlace(KeyHead.Desktop, KeyPlatform.Mac), "On the desktop on a Mac"),
        (new KeyPlace(KeyHead.Browser, KeyPlatform.Windows), "In a browser on Windows or Linux"),
        (new KeyPlace(KeyHead.Browser, KeyPlatform.Mac), "In a browser on a Mac"),
    ];

    private static string Bold(string keys) => string.Join(" or ", keys.Split(" or ").Select(k => $"**{k.Replace("|", "\\|", StringComparison.Ordinal)}**"));

    private static string Mac(string keys) => string.Join(" or ", keys.Split(" or ").Select(k => Ui.Keys(k, cmd: true)));

    /// <summary>A key set's page: its keys, each with what it does and why; what of Swarf's own then has no key or another;
    /// what a narrower key hides; the keys each head refuses, with another way in; the trademark line.</summary>
    /// <param name="title">A command's title, as the palette has it.</param>
    public static string SetPage(KeySet set, Func<string, string> title)
    {
        var table = KeyTable.For(KeyPlace.Default, set);
        var text = new StringBuilder();
        text.Append($"Keys as in {set.Program} lays {set.Program}'s keys over [Swarf's own](/swarf/reference/shortcuts/) where the two differ: every key not ")
            .Append("listed here is Swarf's own. Choose it with **Keys as in…** on the keys page (**Keys and navigation…** in the palette), or by answering ")
            .Append($"{set.Program} when Swarf first asks which CAD program you're used to; your own keys stay on top of it, and choosing it when ")
            .Append("they clash with it asks first. Only the keys are as in that program: the mouse is chosen apart, as ")
            .Append("[Navigation as in…](/swarf/reference/navigation/). A figure or a punctuation key is the key in that place on the keyboard, named here ")
            .Append("as a US keyboard names it. The VS Code viewer has no key sets: its only keys are the roll's and Level the view's, ")
            .Append("which VS Code's own Keyboard Shortcuts changes.\n\n");

        text.Append("## The keys\n\n| Keys | On a Mac | Where | What it does | Why |\n| --- | --- | --- | --- | --- |\n");
        foreach (var row in set.Rows)
        {
            // D6's keys of a list (the arrows and the rest) act in the view only with the 3D view itself focused.
            var where = KeyTable.OnlyInTheView(row.Chord) && row.Context != KeyContext.Everywhere ? $"{Where(row.Context)}, with the 3D view itself focused" : Where(row.Context);
            text.Append($"| {Bold(row.Chord.Text)} | {Bold(Mac(row.Chord.Text))} | {where} | {title(row.Command)} | {row.Why} |\n");
        }

        // What of Swarf's own the set gives another command, and what that command is left with.
        if (table.GivenAway.Count > 0)
        {
            text.Append("\n## What changes of Swarf's own\n\n");
            foreach (var given in table.GivenAway.Where(g => !g.Lost.Quiet))
            {
                // What it keeps, each key with where it acts, as a key kept in sketch mode only isn't the view's.
                var left = string.Join(" or ", table.Of(given.Lost.Command).Where(r => !r.Quiet && !r.WhereBackspaceDeletes)
                                                   .Select(r => $"**{r.Chord.Text}** ({KeyTable.Said(r.Context)})"));
                text.Append($"- **{given.Lost.Chord.Text}** ({KeyTable.Said(given.Lost.Context)}) is {title(given.Taker.Command)}, not {title(given.Lost.Command)}. ")
                    .Append(left.Length == 0 ? $"{title(given.Lost.Command)} then has no key: it's in the palette.\n" : $"{title(given.Lost.Command)} keeps {left}.\n");
            }
        }

        if (table.Hidden.Count > 0)
        {
            text.Append("\n## Keys a narrower one hides\n\n");
            foreach (var hidden in table.Hidden.Where(h => !h.Hidden.Quiet))
            {
                text.Append($"- **{hidden.By.Chord.Text}** is {title(hidden.By.Command)} in {KeyTable.Said(hidden.By.Context)}, so there it isn't ")
                    .Append($"{title(hidden.Hidden.Command)}, which it stays {(hidden.Hidden.Context == KeyContext.Everywhere ? "everywhere else" : $"in {KeyTable.Said(hidden.Hidden.Context)} outside it")}.\n");
            }
        }

        var refused = Places.Select(p => (p.Said, Table: KeyTable.For(p.Place, set))).Where(p => p.Table.SetAside.Count > 0).ToList();
        if (refused.Count > 0)
        {
            text.Append("\n## Where a key can't act\n\nThe set still loads; the keys page says each of these, with another way in.\n\n");
            foreach (var (said, here) in refused)
            {
                foreach (var aside in here.SetAside)
                {
                    // Another way in: the command's other keys (bold, as keys are), else the mouse's way, else the palette.
                    var other = here.OtherWay(aside.Command, aside.Chord) is not { } way ? $"{title(aside.Command)} in the palette"
                        : way.Split(" or ").All(k => KeyChord.Parse(k) is not null) ? Bold(way)
                        : way;
                    text.Append($"- {said}, **{aside.Chord.Text}** ({title(aside.Command)}): {aside.Why}. Instead: {other}.\n");
                }
            }
        }

        text.Append($"\n{Trademarks}\n");
        return text.ToString();
    }

    private static string Where(KeyContext context) => context switch
    {
        KeyContext.View => "The view",
        KeyContext.Sketching => "Sketch mode",
        KeyContext.Pointer => "The keyboard pointer",
        _ => "Everywhere",
    };

    private static readonly DragAction[] Columns = [DragAction.Orbit, DragAction.Pan, DragAction.Zoom, DragAction.Roll];

    /// <summary>The navigation presets' page: each preset's rows by what they do, its wheel, the options over every preset,
    /// every mouse action by keys, and the first run's answers; the trademark line.</summary>
    /// <param name="title">A command's title, as the palette has it.</param>
    public static string NavigationPage(Func<string, string> title)
    {
        var text = new StringBuilder();
        text.Append("**Navigation as in…** on the keys page (**Keys and navigation…** in the palette) chooses how the mouse moves the view, as in a ")
            .Append("program you know; the keys are chosen apart, as [Keys as in…](/swarf/reference/shortcuts/#on-the-keys-page). A drag decides what it ")
            .Append("does as it starts, by the buttons and the keys held then, and keeps doing it until you let go.\n\n");
        text.Append("## The presets\n\n| Navigation as in… | Orbit | Pan | Zoom by dragging | Roll | The wheel rolled forward |\n| --- | --- | --- | --- | --- | --- |\n");
        foreach (var preset in Navigation.All)
        {
            text.Append($"| {preset.Name} |");
            foreach (var action in Columns)
            {
                var ways = preset.Rows.Where(r => r.Action == action).Select(r => Navigation.Said(r)).ToList();
                text.Append($" {(ways.Count == 0 ? "—" : Capital(string.Join("; ", ways)))} |");
            }

            text.Append($" {(preset.WheelForwardZoomsIn ? "Zooms in" : "Zooms out")} |\n");
        }

        text.Append("\nIn every one a left drag draws a box to pick (left to right what's wholly inside, right to left what it crosses; ")
            .Append("**Shift** adds to the picks, **Ctrl** toggles them, **Cmd** on a Mac), a still right click opens the menu, a double click of the middle ")
            .Append("button fits everything, and dragging up zooms in. On a Mac **Ctrl** with a left click is the right button's. A preset with no row for ")
            .Append("a drag does nothing with it. Over the preset you choose whether the wheel zooms the other way, towards the pointer or the middle, ")
            .Append("whether a plain left drag orbits (**Shift** or **Ctrl** with it still draws a box), and whether you have a **trackpad**: then two ")
            .Append("fingers orbit, with **Shift** they pan, and a pinch zooms. Swarf can't tell a trackpad from a mouse's wheel, so it never guesses: on a ")
            .Append("Mac it asks the first time, and the keys page changes it.\n");

        text.Append("\n## Every mouse action by keys\n\nWhat the mouse does, and the keys that do it, Swarf's own (with the 3D view itself clicked, for ")
            .Append("the arrows). Where there's no keyboard way yet, it says so.\n\n| With the mouse | By keys | On a Mac |\n| --- | --- | --- |\n");
        foreach (var action in MouseByKeys.All)
        {
            // The desktop's keys on Windows and Linux: a browser's stand-ins (Ctrl+Alt with the arrows) are that head's.
            var keys = action.Commands.Select(c => KeyTable.Defaults.Shown(c) is { } k ? $"{Bold(k)} ({title(c)})" : null).OfType<string>().ToList();
            var mac = action.Commands.Select(c => KeyTable.For(new KeyPlace(KeyHead.Desktop, KeyPlatform.Mac)).Shown(c) is { } k ? Bold(Mac(k)) : null).OfType<string>().ToList();
            var by = keys.Count > 0 ? string.Join("; ", keys) + (action.Way is { } w ? $", {w}" : "") : action.Way ?? "";
            var gap = action.Gap is { } g ? $" Not yet: {g}." : "";
            text.Append($"| {action.What} | {(by.Length > 0 ? by : "—")}{gap} | {(mac.Count > 0 ? string.Join("; ", mac) : "—")} |\n");
        }

        text.Append("\n## The first run\n\nThe first time Swarf starts (once on a computer, once in each browser), it asks which CAD program ")
            .Append("you're used to, and sets both the navigation and the keys from the answer; **Ask me later** (or **Esc**) asks again next time. ")
            .Append("On a Mac it then asks whether you use a trackpad or a mouse.\n\n| The answer | Navigation as in… | Keys as in… |\n| --- | --- | --- |\n");
        foreach (var answer in FirstRun.Answers)
        {
            var keys = KeySets.Find(answer.Keys) is { IsSwarfsOwn: false } set ? $"[{set.Program}](/swarf/reference/key-sets/{Slug(set)}/)" : "Swarf's own";
            text.Append($"| {answer.Label} | {Navigation.Find(answer.Navigation)!.Name} | {keys} |\n");
        }

        text.Append($"\n{Trademarks}\n");
        return text.ToString();
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
