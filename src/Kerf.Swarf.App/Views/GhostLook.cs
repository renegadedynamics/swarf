using System.Globalization;
using System.Numerics;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.App.Views;

/// <summary>A ghost's tint (E3, C17): a colour by its name, which the panel and the status say, never the colour alone.</summary>
public sealed record GhostTint(string Key, string Name, Vector3 Colour)
{
    /// <summary>The tints offered, by the key the preferences keep (which lasts) and the name a maker reads.</summary>
    public static IReadOnlyList<GhostTint> All { get; } =
    [
        new("blue", "Blue", new(0.25f, 0.5f, 0.95f)),
        new("green", "Green", new(0.2f, 0.68f, 0.35f)),
        new("amber", "Amber", new(0.95f, 0.65f, 0.1f)),
        new("red", "Red", new(0.9f, 0.25f, 0.25f)),
        new("purple", "Purple", new(0.6f, 0.35f, 0.85f)),
    ];
}

/// <summary>
/// How a ghost looks (E3 as the owner amended it, 1 December 2026; C17): the rest of the model behind the selected nodes
/// and the model behind a sketch. Preferences of the machine, never in the file, kept through
/// <see cref="IPreferences.Edit(Action{IPreferences})"/> so a second window's change is merged with, never written over.
/// <see cref="Opacity"/> is 5 to 90% (28%, as every ghost was, by default); drawn towards grey unless
/// <see cref="KeepColours"/>; <see cref="Tint"/> off by default. No contrast control of its own: the opacity and the grey
/// lower it.
/// </summary>
public sealed record GhostLook
{
    /// <summary>The least and most opacity a maker can choose, in percent: below 5 a ghost can't be seen, above 90 it can't
    /// be told from the part.</summary>
    public const int Least = 5, Most = 90;

    /// <summary>The opacity by default: the 28% every ghost had before the maker could choose.</summary>
    public static readonly int Usual = (int)MathF.Round(Ghost.Usual * 100);

    /// <summary>How see-through, in percent, <see cref="Least"/> to <see cref="Most"/>.</summary>
    public int Opacity { get; init; } = Usual;

    /// <summary>Each body's own colour, faded, rather than towards grey.</summary>
    public bool KeepColours { get; init; }

    /// <summary>A tint over the ghost, or null for none.</summary>
    public GhostTint? Tint { get; init; }

    /// <summary>What couldn't be read from the preferences, said plainly with what's used instead; null where all could.</summary>
    public string? Problem { get; init; }

    /// <summary>The preferences' keys whose values couldn't be read: written at the next change, with what's drawn, so the
    /// problem isn't said again next time.</summary>
    internal IReadOnlySet<string> Unread { get; init; } = NoneUnread;

    // One empty set, so two looks alike are equal.
    internal static readonly IReadOnlySet<string> NoneUnread = new HashSet<string>();

    // The preferences' keys.
    internal const string OpacityKey = "view.ghost-opacity", ColoursKey = "view.ghost-colours", TintKey = "view.ghost-tint";

    /// <summary>
    /// How ghosts look as the preferences have it, anything they haven't got as at first. A value that doesn't read (an
    /// opacity out of range, a tint this version hasn't got) is left at the default, and <see cref="Problem"/> says so:
    /// never swapped quietly.
    /// </summary>
    public static GhostLook Load(IPreferences preferences)
    {
        var problems = new List<string>();
        var unread = new HashSet<string>(StringComparer.Ordinal);
        var opacity = Usual;
        if (preferences.Get(OpacityKey) is { } o)
        {
            if (int.TryParse(o, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent) && percent is >= Least and <= Most)
            {
                opacity = percent;
            }
            else
            {
                problems.Add($"the ghost opacity kept, “{o}”, isn't from {Least} to {Most}%, so ghosts are drawn at {Usual}%");
                unread.Add(OpacityKey);
            }
        }

        var keep = false;
        switch (preferences.Get(ColoursKey))
        {
            case null or "grey":
                break;
            case "keep":
                keep = true;
                break;
            case { } other:
                problems.Add($"how ghosts are coloured, “{other}”, isn't one Swarf knows, so they're drawn towards grey");
                unread.Add(ColoursKey);
                break;
        }

        GhostTint? tint = null;
        switch (preferences.Get(TintKey))
        {
            case null or "none":
                break;
            case { } key when GhostTint.All.FirstOrDefault(t => t.Key == key) is { } known:
                tint = known;
                break;
            case { } other:
                problems.Add($"the ghost tint kept, “{other}”, isn't one Swarf has, so ghosts have no tint");
                unread.Add(TintKey);
                break;
        }

        return new GhostLook
        {
            Opacity = opacity, KeepColours = keep, Tint = tint, Unread = unread.Count == 0 ? NoneUnread : unread,
            Problem = problems.Count == 0 ? null : $"Ghosts: {string.Join("; ", problems)}.",
        };
    }

    /// <summary>
    /// Keeps how ghosts look in the preferences, as one change merged with what's kept now: only what differs from
    /// <paramref name="was"/> (the look this window read or last wrote) is written, so another window's change of
    /// another setting stands. The tint by its key, which lasts, not its name.
    /// </summary>
    public void Save(IPreferences preferences, GhostLook was) => preferences.Edit(p =>
    {
        if (Opacity != was.Opacity || was.Unread.Contains(OpacityKey))
        {
            p.Set(OpacityKey, Opacity.ToString(CultureInfo.InvariantCulture));
        }

        if (KeepColours != was.KeepColours || was.Unread.Contains(ColoursKey))
        {
            p.Set(ColoursKey, KeepColours ? "keep" : "grey");
        }

        if (Tint != was.Tint || was.Unread.Contains(TintKey))
        {
            p.Set(TintKey, Tint?.Key ?? "none");
        }
    });

    /// <summary>A ghost drawn as this look says, over <paramref name="grey"/> (the theme's grey for it): towards grey, or its
    /// own colours kept; a tint mixed in half way, so either still shows through it.</summary>
    public Ghost Over(Vector3 grey)
    {
        var opacity = Math.Clamp(Opacity, Least, Most) / 100f;
        return (KeepColours, Tint) switch
        {
            (false, null) => new Ghost(grey, opacity),
            (false, { } t) => new Ghost(Vector3.Lerp(grey, t.Colour, 0.5f), opacity),
            (true, null) => new Ghost(grey, opacity, Mix: 0),
            (true, { } t) => new Ghost(t.Colour, opacity, Mix: 0.5f),
        };
    }

    /// <summary>The look in words: "28%, towards grey, no tint".</summary>
    public string Said => $"{Opacity}%, {(KeepColours ? "colours kept" : "towards grey")}, {(Tint is { } t ? $"tinted {t.Name.ToLowerInvariant()}" : "no tint")}";
}
