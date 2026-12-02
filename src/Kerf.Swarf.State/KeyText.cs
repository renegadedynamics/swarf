using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Kerf.Swarf.State;

/// <summary>
/// A command's key in words the state makes (C15's keys step 1, *proposed*): the state can't read the window's key table,
/// which the maker changes, so a text that wants to name a key carries a placeholder naming the command, and whatever
/// shows the text fills it (<see cref="Fill"/>): the app from its key table as it is now, with the label the maker's
/// layout gives; a head with no key table (the command line, the assistants, the guide, the tests) with the command's
/// words. Three forms, so a sentence reads right either way:
/// <list type="bullet">
/// <item><c>{hint:sketch.line}</c>: " (L)" after a word, or nothing where there is no key;</item>
/// <item><c>{press:view.focus}</c>: "press Q", or "choose Focus on the selected shape" where there is no key;</item>
/// <item><c>{key:sketch.select}</c>: "S", or the command's words.</item>
/// </list>
/// </summary>
public static partial class KeyText
{
    /// <summary>" (key)" after a word, or nothing.</summary>
    public static string Hint(string command) => $"{{hint:{command}}}";

    /// <summary>"press key", or "choose" and the command's words.</summary>
    public static string Press(string command) => $"{{press:{command}}}";

    /// <summary>The key, or the command's words.</summary>
    public static string Key(string command) => $"{{key:{command}}}";

    /// <summary>The words of each command a placeholder names, for a head with no keys, as the palette calls it.</summary>
    public static IReadOnlyDictionary<string, string> Titles { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["node.suppress-toggle"] = "Suppress or switch back on",
        ["view.focus"] = "Focus on the selected shape",
        ["sketch.select"] = "Sketch: Select",
        ["sketch.line"] = "Sketch: Line",
        ["sketch.rectangle"] = "Sketch: Rectangle",
        ["sketch.circle"] = "Sketch: Circle",
        ["sketch.arc"] = "Sketch: Arc",
        ["sketch.point"] = "Sketch: Point",
        ["view.roll-left"] = "Roll the view left by 15°",
        ["view.roll-right"] = "Roll the view right by 15°",
        ["view.level"] = "Level the view",
    };

    [GeneratedRegex(@"\{(?<form>hint|press|key):(?<command>[a-z0-9]+(?:[.-][a-z0-9]+)*)\}")]
    private static partial Regex Placeholder();

    /// <summary>Every command a text's placeholders name.</summary>
    public static IEnumerable<string> Commands(string text) => Placeholder().Matches(text).Select(m => m.Groups["command"].Value);

    /// <summary>Whether a text still holds a placeholder: never true of a text shown to the maker.</summary>
    public static bool Unfilled(string? text) => text is not null && Placeholder().IsMatch(text);

    /// <summary>
    /// The text with each placeholder filled: by <paramref name="keys"/> (a command's keys as the maker reads them, or null
    /// for none), or, with no key table at all (null), by the command's words. A command with neither keys nor words is a
    /// fault in Swarf, said in its place rather than shown as a placeholder.
    /// </summary>
    public static string Fill(string text, Func<string, string?>? keys) => Placeholder().Replace(text, m =>
    {
        var command = m.Groups["command"].Value;
        var key = keys?.Invoke(command);
        var words = Titles.GetValueOrDefault(command) ?? "(a command Swarf doesn't name: a fault in Swarf)";
        return m.Groups["form"].Value switch
        {
            "hint" => key is null ? "" : $" ({key})",
            "press" => key is null ? $"choose {words}" : $"press {key}",
            _ => key ?? words,
        };
    });
}

/// <summary>
/// Words the state makes that may name a key by a placeholder (<see cref="KeyText"/>): a type of its own, never a string,
/// so that whatever shows them has to fill them (<see cref="Fill"/>), and the compiler finds every place that does. Made
/// from a string where it is written (an implicit conversion that way only); there is none back to a string. Shown by a
/// place that forgets to fill it, it reads as a head with no key table writes it (<see cref="ToString"/>): the command's
/// words, never a placeholder.
/// </summary>
public sealed record Words(string Template)
{
    /// <summary>Words written as a string, placeholders and all.</summary>
    [return: NotNullIfNotNull(nameof(template))]
    public static implicit operator Words?(string? template) => template is null ? null : new Words(template);

    /// <summary>The words with each key named by <paramref name="keys"/> (a command's keys as the maker reads them, or
    /// null for none), or, with no key table (null), by the command's words.</summary>
    public string Fill(Func<string, string?>? keys) => KeyText.Fill(Template, keys);

    /// <summary>As a head with no key table writes them: never a placeholder.</summary>
    public override string ToString() => Fill(null);
}

