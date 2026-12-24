using System.Globalization;

namespace Kerf.Swarf.App.Views;

/// <summary>How well an item matched a search, best first: the order the palette lists them in.</summary>
public enum PaletteTier
{
    /// <summary>The title is what was typed ("sketch" finds Sketch).</summary>
    ExactTitle,

    /// <summary>Every word typed starts a word of the title, the first word typed its first word ("pat" finds Pattern in a line).</summary>
    TitleStart,

    /// <summary>What was typed is a whole synonym, or every word typed is a whole word of one synonym ("round" finds
    /// Fillet): someone who types a complete synonym almost always means that operation.</summary>
    ExactSynonym,

    /// <summary>Every word typed is in the title or the category, anywhere in a word and in any order ("sketch extrude").</summary>
    Title,

    /// <summary>As <see cref="Title"/>, with a small typing error ("filet", "chamfre", "extude").</summary>
    TitleTypo,

    /// <summary>A word typed needed a synonym, as the start of one of its words or with a typing error ("roun" finds
    /// Fillet).</summary>
    Synonym,

    /// <summary>A word typed was found only in the item's description ("screw" finds Hole).</summary>
    Description,
}

/// <summary>An item found, how well, and why when it isn't by its title: the synonym that matched ("round"), or the
/// description's word ("screws").</summary>
public sealed record PaletteFound(PaletteItem Item, PaletteTier Tier, string? Because)
{
    /// <summary>What the row says beside the title, so the maker learns Swarf's word; null when the title matched.</summary>
    public string? Hint => Tier switch
    {
        PaletteTier.ExactSynonym or PaletteTier.Synonym => $"matches ‘{Because}’",
        PaletteTier.Description => $"mentions ‘{Because}’",
        _ => null,
    };
}

/// <summary>What a search found; <see cref="Absent"/> when it asked for something Swarf hasn't got (the found items
/// are then only the ways round it that the absence names).</summary>
public sealed record PaletteResult(IReadOnlyList<PaletteFound> Found, PaletteAbsence? Absent);

/// <summary>
/// The palette's search (vision.md: the palette is the only catalogue of operations and commands, so it must find what
/// a newcomer types). No external dependency: words, synonyms and a small edit distance.
/// </summary>
/// <remarks>
/// <para><b>The ranking rule.</b> The search and every item's title, category, synonyms and description are split into
/// lower-case words. Each word typed must be found in the item, in any order, and is scored by the best place it is
/// found: starting a title word (0), inside a title word or starting a category word (1), a title word with a small
/// typing error (2), starting a synonym's word (3), a synonym with a typing error (4), starting a description word
/// (5), unless it's a little word such as "round" or "with" that descriptions use for everything. Inside a synonym's
/// word doesn't count ("move" is inside Cut's "remove"). The item's tier is set by its weakest word
/// (<see cref="PaletteTier"/>): the exact title first, then titles that start with what was typed (the first word typed
/// starting the title's first word), then an exact whole-word synonym (the search is a whole synonym, or its two or more
/// words are each a whole word of one: "round" puts Fillet before Pattern round a circle), other title matches, title
/// matches with a typing error, synonyms by the start of a word or with a typing error, and descriptions last. Within a tier the item whose words scored lower in total comes first; a tie keeps the
/// catalogue's order (operations, then sketches, functions and commands, as the main view lists them).</para>
/// <para><b>Typing errors</b> are an insertion, deletion, substitution or swap of neighbours (optimal string alignment
/// distance). Against a title word: none for a word of up to four letters, one up to eight, two from nine; a word of
/// five or more letters may also be a mistyped start of a longer one. Against a synonym, one, and only from seven
/// letters: short words are too near too many others ("hollow" is one from "follow").</para>
/// <para><b>What isn't there</b> (<see cref="PaletteAbsent"/>): if a word typed is one Swarf knows it lacks, and no
/// title or synonym matches the search without a typing error, the palette says so plainly and lists only the ways
/// round it, never a near-match ("spline" is two typing errors from Split) as if it were the answer. A word that finds something and is for something
/// Swarf lacks too ("mate" finds Assembly) lists what it finds and says what is lacking.</para>
/// </remarks>
public static class PaletteSearch
{
    // A word's score, as in the remarks: lower is better.
    private const int TitleStart = 0, TitleInside = 1, TitleTypo = 2, SynonymStart = 3, SynonymTypo = 4, InDescription = 5;

    // Words the descriptions use for everything, not what an item is about: searched for, they would list half the
    // catalogue as "mentions".
    private static readonly HashSet<string> Little = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "with", "from", "into", "onto", "about", "along", "round", "around", "over", "under", "each",
        "every", "its", "their", "them", "then", "than", "that", "this", "these", "those", "what", "when", "where", "which",
        "other", "others", "same", "more", "less", "only", "also", "both", "just", "like", "one", "two", "all", "any",
        "can", "may", "must", "not", "but", "out", "way", "how",
    };

    /// <summary>The work searches on this thread have done: each character split into words and each cell of a typing
    /// error's distance, which is all a search's loops do. Its test bounds a search by this, not by a clock, which a
    /// loaded machine made fail when nothing was wrong.</summary>
    internal static long Work { get => s_work; set => s_work = value; }

    [ThreadStatic]
    private static long s_work;

    /// <summary>Searches the items. <paramref name="catalogue"/> false (a follow-up choice, such as a polygon's sides)
    /// matches titles only: no synonyms, descriptions or absences.</summary>
    public static PaletteResult Find(IReadOnlyList<PaletteItem> items, string? query, bool catalogue = true)
    {
        var words = Words(query ?? "");
        if (words.Length == 0)
        {
            return new([.. items.Select(i => new PaletteFound(i, PaletteTier.Title, null))], null);
        }

        var scored = new List<(PaletteFound Found, int Total, int Order)>();
        var exact = false; // whether something matched by title or synonym without a typing error
        for (var order = 0; order < items.Count; order++)
        {
            if (Score(items[order], words, catalogue) is { } s)
            {
                scored.Add((new PaletteFound(items[order], s.Tier, s.Because), s.Total, order));
                exact |= Exact(s.Worst);
            }
        }

        if (catalogue && !exact && PaletteAbsent.For(words) is { } absent)
        {
            var ways = absent.Ways.Select(k => items.FirstOrDefault(i => i.Key == k)).OfType<PaletteItem>();
            return new([.. ways.Select(i => new PaletteFound(i, PaletteTier.Title, null))], absent);
        }

        return new([.. scored.OrderBy(s => s.Found.Tier).ThenBy(s => s.Total).ThenBy(s => s.Order).Select(s => s.Found)], catalogue ? PaletteAbsent.AlongWith(words) : null);
    }

    /// <summary>Whether every word typed is in the item's title, category or synonyms as typed, not only with a typing
    /// error or in its description: what keeps a search from being one for something Swarf hasn't got.</summary>
    public static bool MatchesExactly(PaletteItem item, string query) =>
        Score(item, Words(query)) is { } s && Exact(s.Worst);

    private static bool Exact(int worst) => worst is TitleStart or TitleInside or SynonymStart;

    /// <summary>How an item matches the words, or null if one of them isn't found in it.</summary>
    internal static (PaletteTier Tier, int Total, int Worst, string? Because)? Score(PaletteItem item, string[] words, bool catalogue = true)
    {
        var title = Words(item.Title);
        var category = Words(item.Detail);
        var synonyms = catalogue ? PaletteSynonyms.For(item.Key) : [];
        string[]? description = null;
        var total = 0;
        var worst = -1;
        string? because = null;
        foreach (var word in words)
        {
            string? why = null;
            var level =
                title.Any(t => t.StartsWith(word, StringComparison.Ordinal)) ? TitleStart
                : (word.Length >= 3 && title.Any(t => t.Contains(word, StringComparison.Ordinal))) || category.Any(c => c.StartsWith(word, StringComparison.Ordinal)) ? TitleInside
                : title.Any(t => Typo(word, t)) ? TitleTypo
                : -1;
            if (level < 0 && catalogue)
            {
                level = SynonymLevel(word, synonyms, out why);
            }

            if (level < 0 && catalogue && item.Description is { } d)
            {
                description ??= Words(d);
                why = word.Length >= 3 && !Little.Contains(word) ? description.FirstOrDefault(w => w.StartsWith(word, StringComparison.Ordinal)) : null;
                level = why is null ? -1 : InDescription;
            }

            if (level < 0)
            {
                return null;
            }

            total += level;
            if (level > worst)
            {
                worst = level;
                because = why;
            }
        }

        var tier = worst switch
        {
            TitleStart when title.SequenceEqual(words) => PaletteTier.ExactTitle,
            TitleStart when title.Length > 0 && title[0].StartsWith(words[0], StringComparison.Ordinal) => PaletteTier.TitleStart,
            TitleStart or TitleInside => PaletteTier.Title,
            TitleTypo => PaletteTier.TitleTypo,
            InDescription => PaletteTier.Description,
            _ => PaletteTier.Synonym,
        };

        // A whole synonym typed outranks a title that only has the word in it ("round": Fillet before Pattern round a
        // circle), though not the exact title or one that starts with it.
        if (tier > PaletteTier.TitleStart && synonyms.FirstOrDefault(s => WholeSynonym(words, Words(s))) is { } whole)
        {
            return (PaletteTier.ExactSynonym, total, worst, whole);
        }

        return (tier, total, worst, because);
    }

    // The whole search is the synonym, or the search's two or more words are each a whole word of it ("pull press"). A
    // single word must be the whole synonym: one word of a longer synonym ("sketch" of Round corners' "sketch fillet",
    // "back" of Undo's "step back") lifted too much above titles that have it.
    private static bool WholeSynonym(string[] typed, string[] synonym) =>
        typed.SequenceEqual(synonym) || (typed.Length > 1 && typed.All(synonym.Contains));

    // The best a word does among the synonyms, and the synonym it matched (the hint names it).
    private static int SynonymLevel(string word, IReadOnlyList<string> synonyms, out string? why)
    {
        // Not inside a synonym's word: "move" is inside "remove", Cut's synonym, and would offer Cut for Move.
        foreach (var (level, test) in new (int, Func<string, bool>)[]
        {
            (SynonymStart, s => s.StartsWith(word, StringComparison.Ordinal)),
            (SynonymTypo, s => Typo(word, s, synonym: true)),
        })
        {
            why = synonyms.FirstOrDefault(s => Words(s).Any(test));
            if (why is not null)
            {
                return level;
            }
        }

        why = null;
        return -1;
    }

    /// <summary>Lower-case words, split at anything that isn't a letter or a digit ("Open…" is "open"; "2D" is "2d").</summary>
    public static string[] Words(string text)
    {
        var words = new List<string>();
        var start = -1;
        s_work += text.Length;
        for (var i = 0; i <= text.Length; i++)
        {
            var inWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (inWord && start < 0)
            {
                start = i;
            }
            else if (!inWord && start >= 0)
            {
                words.Add(text[start..i].ToLower(CultureInfo.InvariantCulture));
                start = -1;
            }
        }

        return [.. words];
    }

    /// <summary>Whether a word typed is the target with a small typing error (see the remarks), or the start of it
    /// mistyped.</summary>
    internal static bool Typo(string typed, string target, bool synonym = false)
    {
        var allowed = synonym ? (typed.Length >= 7 ? 1 : 0) : typed.Length <= 4 ? 0 : typed.Length <= 8 ? 1 : 2;
        if (allowed == 0 || target.Length < 3)
        {
            return false;
        }

        return Distance(typed, target, allowed) <= allowed
            || (typed.Length >= 5 && target.Length > typed.Length && Distance(typed, target[..typed.Length], allowed) <= allowed);
    }

    /// <summary>Optimal string alignment distance, stopping once it's beyond <paramref name="most"/>.</summary>
    internal static int Distance(string a, string b, int most)
    {
        if (Math.Abs(a.Length - b.Length) > most)
        {
            return most + 1;
        }

        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            var best = int.MaxValue;
            s_work += b.Length;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    v = Math.Min(v, d[i - 2, j - 2] + 1);
                }

                d[i, j] = v;
                best = Math.Min(best, v);
            }

            if (best > most)
            {
                return most + 1;
            }
        }

        return d[a.Length, b.Length];
    }
}
