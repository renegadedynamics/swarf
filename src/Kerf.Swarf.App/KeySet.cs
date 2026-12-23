using System.Reflection;
using System.Text.Json;

namespace Kerf.Swarf.App;

// A key set names keys to read them, and handles none itself (MainView asks the key table), so the keys page's check of
// what the handlers act on passes over this file by its mark. keys-page: sorts keys, handles none.

/// <summary>
/// A key set, **Keys as in…** a program (C15's keys and navigation, D1, D3 and D8): only the keys where that program
/// differs from Swarf's own, each in Swarf's own words. A set's row adds its key to its command, and a key of Swarf's own
/// in the same context that the row gives to another command is that command's no longer (point 2 of the keys batch: a
/// command keeps Swarf's own key as well, unless the set gives that key away). Read from a data file kept with Swarf
/// (<c>KeySets/*.json</c>, embedded), so a fix to a set reaches every maker who chose it: the preferences keep only the
/// set's name, never a copy of it.
/// </summary>
/// <param name="Name">Its name in the preferences (<c>keys.set</c>): <c>swarf</c>, <c>fusion</c>…</param>
/// <param name="Program">The program it follows, as a maker reads it ("Fusion"), or "Swarf's own".</param>
/// <param name="Rows">Its rows, each <see cref="KeySource.Set"/>.</param>
/// <param name="Problems">The rows of its file that couldn't be used, each said (wrong must be loud); none in a release,
/// as a test reads every set.</param>
public sealed record KeySet(string Name, string Program, IReadOnlyList<KeyRow> Rows, IReadOnlyList<string> Problems)
{
    /// <summary>Swarf's own keys: no set over them.</summary>
    public static KeySet Swarf { get; } = new(KeyTable.SwarfsOwn, "Swarf's own", [], []);

    /// <summary>Whether this is Swarf's own, no set at all.</summary>
    public bool IsSwarfsOwn => Name == KeyTable.SwarfsOwn;

    /// <summary>How a key from it is said beside the key: "as in Fusion", or "Swarf's own".</summary>
    public string Said => IsSwarfsOwn ? "Swarf's own" : $"as in {Program}";

    /// <summary>Its name in the choice: "Swarf's own", "Fusion".</summary>
    public string Choice => Program;
}

/// <summary>
/// The key sets Swarf has before 1.0 (D3): Fusion, Onshape, SOLIDWORKS and FreeCAD (single keys only, D4), each read from
/// its data file, which has the shape of the maker's own keys in the preferences (<see cref="KeyTable.Preference"/>) with
/// a reason beside each key: <c>{"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"op.fillet",
/// "context":"view","keys":[["F"]],"why":"…"}]}</c>, a key a list of chords so a two-key entry can be written later.
/// </summary>
public static class KeySets
{
    /// <summary>The form a set's file is written in.</summary>
    public const int Format = 1;

    /// <summary>The sets' names, in the order the keys page offers them, Swarf's own first.</summary>
    public static IReadOnlyList<string> Names { get; } = [KeyTable.SwarfsOwn, "fusion", "onshape", "solidworks", "freecad"];

    private static readonly Lazy<IReadOnlyList<KeySet>> Loaded = new(() => [.. Names.Select(Load)]);

    /// <summary>Every set, Swarf's own first, each read from its file once.</summary>
    public static IReadOnlyList<KeySet> All => Loaded.Value;

    /// <summary>The set of that name, or null where Swarf hasn't got one.</summary>
    public static KeySet? Find(string? name) => All.FirstOrDefault(s => s.Name == name);

    /// <summary>Whether a command id is one this Swarf has: a command of its own, or an operation.</summary>
    public static bool Known(string command) => SwarfKeys.Commands.Contains(command) || Core.Operations.Registry.Default.Find(command) is not null;

    private static KeySet Load(string name)
    {
        if (name == KeyTable.SwarfsOwn)
        {
            return KeySet.Swarf;
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Swarf.KeySets.{name}.json");
        if (stream is null)
        {
            return new KeySet(name, name, [], [$"Keys as in “{name}” aren't with this Swarf: its file is missing"]);
        }

        using var reader = new StreamReader(stream);
        return Read(name, reader.ReadToEnd(), Known);
    }

    // Every place Swarf runs: a key fixed in all of them can never be a set's.
    private static readonly KeyPlace[] Places =
        [.. Enum.GetValues<KeyHead>().SelectMany(h => Enum.GetValues<KeyPlatform>().Select(p => new KeyPlace(h, p)))];

    /// <summary>
    /// A set read from its file's text, every row it can't use set aside and said, the rest kept (wrong must be loud): a
    /// command Swarf hasn't got (<paramref name="known"/>), a key it can't read, a context it doesn't know, a key fixed
    /// wherever Swarf runs, a one-character key given everywhere, a key given to two commands in one context, a key Swarf
    /// gives that command already (a set holds only the keys that differ), and a two-key entry (D4). A key refused on only
    /// some heads is kept: the table sets it aside there (<see cref="KeyTable.SetAside"/>).
    /// </summary>
    public static KeySet Read(string name, string json, Func<string, bool> known)
    {
        var problems = new List<string>();
        var rows = new List<KeyRow>();
        string program = name;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // Each value's kind is checked before it's read, as reading a number as text (or text as a number) throws.
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number ||
                !format.TryGetInt32(out var number) || number != Format || !root.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array ||
                Text(root, "program") is not { Length: > 0 } written || Text(root, "set") != name)
            {
                return new KeySet(name, name, [], [$"Keys as in “{name}” couldn't be read: its file isn't in the form Swarf keeps a set in"]);
            }

            program = written;
            foreach (var entry in keys.EnumerateArray())
            {
                if (Entry(entry) is { } why)
                {
                    problems.Add($"A key of the set as in {program} isn't used ({why})");
                }
            }
        }
        catch (JsonException)
        {
            return new KeySet(name, name, [], [$"Keys as in “{name}” couldn't be read: its file isn't JSON"]);
        }

        return new KeySet(name, program, rows, problems);

        // A property's text, or null where it's missing or isn't text.
        static string? Text(JsonElement element, string property) =>
            element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        string? Entry(JsonElement entry)
        {
            if (entry.ValueKind != JsonValueKind.Object || Text(entry, "command") is not { Length: > 0 } command || Text(entry, "context") is not { } where ||
                !entry.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array || Text(entry, "why") is not { Length: > 0 } why)
            {
                return "not a command, a context, its keys and why, each written as text but the keys";
            }

            if (!known(command))
            {
                return $"it names “{command}”, a command Swarf hasn't got";
            }

            if (KeyTable.ContextOf(where) is not { } context || context == KeyContext.TextBox)
            {
                return $"“{where}” isn't a place a set's keys act in";
            }

            // The entry's keys are taken whole or not at all, so a key said to be unused is never half in force.
            var adding = new List<KeyRow>();
            foreach (var key in keys.EnumerateArray())
            {
                if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() != 1 || key[0].ValueKind != JsonValueKind.String || key[0].GetString() is not { } text)
                {
                    return $"a key of {command}'s isn't one key (a key after a key is for later)";
                }

                if (KeyChord.Parse(text) is not { } chord)
                {
                    return $"“{text}” isn't a key Swarf knows";
                }

                if (chord.SingleCharacter && context == KeyContext.Everywhere)
                {
                    return $"{chord.Text} is one character, given everywhere";
                }

                if (Places.All(p => KeyTable.Fixed(chord, context, p.Head, p.Platform) is not null))
                {
                    return $"{chord.Text} is fixed wherever Swarf runs";
                }

                if (SwarfKeys.Rows.Any(r => r.Chord == chord && r.Context == context && r.Command == command))
                {
                    return $"{chord.Text} is {command}'s in Swarf's own keys already";
                }

                if (rows.Concat(adding).FirstOrDefault(r => r.Chord == chord && r.Context == context) is { } first)
                {
                    return $"{chord.Text} is given to {first.Command} and {command}";
                }

                adding.Add(new KeyRow(chord, context, command, KeySource.Set, why));
            }

            rows.AddRange(adding);
            return null;
        }
    }
}
